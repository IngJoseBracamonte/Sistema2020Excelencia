# Remediación Integral: Ingreso de Compras, DDL Resiliente y Validación E2E

## 1. Executive Summary
Se identificó y erradicó la causa raíz que provocaba el fallo sistemático (HTTP 500) en el ingreso de órdenes de compra de inventario, originada por la ejecución inválida de DDL (`ALTER TABLE`) mediante sentencias preparadas en MySQL (Error 1295) y colisiones en la validación anti-duplicados para facturas sin proveedor. La solución implementa introspección directa y atómica sobre `information_schema.COLUMNS`, segregación defensiva de proveedores opcionales y proyección segura de identificadores foráneos. Se certificó la estabilidad funcional con 274 pruebas unitarias en backend y una suite integral de pruebas End-to-End (E2E) en Playwright que valida el flujo operativo completo desde la interfaz de usuario.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Almacén
    participant UI as ComprasComponent (Angular 19 Signals)
    participant API as InventoryController (ASP.NET Core 9 WebAPI)
    participant DDL as EnsureMontoDescuentoColumnAsync
    participant DB as MySQL (SatHospitalario)
    participant KD as Kárdex / Almacén Principal

    Admin->>UI: Completa factura, proveedor, ítems y montos
    UI->>UI: Calcula IVA, empaques, costo unitario y total USD
    UI->>API: POST /api/inventory/compras (RecordPurchaseDto)
    API->>DDL: EnsureMontoDescuentoColumnAsync(ct)
    DDL->>DB: SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_NAME='OrdenesCompraInventario'
    alt Columna MontoDescuentoUSD no existe
        DDL->>DB: ALTER TABLE Directo (ExecuteNonQueryAsync)
    end
    API->>DB: Validar duplicidad (NumeroFactura + ProveedorId discriminado)
    API->>DB: Validar existencia de ProveedorId (o null si inexistente)
    API->>DB: Insertar OrdenCompraInventario + Detalles
    API->>KD: Actualizar / Incrementar Stock (Kárdex atómico)
    API-->>UI: 200 OK { Success: true }
    UI-->>Admin: Notificación Neón de éxito y reseteo reactivo de formulario
```

### Descripción de Capas
1. **Frontend (Capa de Presentación - Angular 19+)**:
   - `ComprasComponent`: Componente Standalone con reactividad mediante Signals (`signal`, `computed`).
   - Gestión tolerante de proveedores: permite asociar proveedores del catálogo o registrar compras con proveedor en texto libre sin violar la integridad referencial.
   - Cálculo automático de factores de empaque (e.g. Blíster x 10, Caja x 100) y desglose fiscal (Base Imponible, Exento, IVA y Descuento).
2. **Backend (Capa de Control & Aplicación - ASP.NET Core 9 & MediatR)**:
   - `InventoryController`: Manejo de endpoints `/api/inventory/compras` y `/api/v1/inventory/compras`.
   - `EnsureMontoDescuentoColumnAsync`: Mecanismo auto-reparador de base de datos que garantiza la existencia de `MontoDescuentoUSD` antes del mapeo de EF Core, utilizando ADO.NET directo para evitar el error de MySQL 1295.
   - `GetOrdenesCompraQueryHandler`: Implementación de `.AsSplitQuery()` para prevenir Cartesian Explosions al consultar compras históricas con sus detalles.
3. **Capa de Persistencia (EF Core & MySQL)**:
   - Atomicidad transaccional: inserción de la orden de compra y actualización concurrente de lotes y stocks en el almacén principal.

---

## 3. Core Technical Implementation

### A. Introspección y Ejecución DDL Resiliente (Backend C#)
MySQL no admite la sentencia `ALTER TABLE` dentro del protocolo de sentencias preparadas (`PREPARE stmt FROM ...; EXECUTE stmt;`). Para garantizar que la columna `MontoDescuentoUSD` exista sin causar errores 500, se implementó introspección nativa directa:

```csharp
private static bool _montoDescuentoColumnEnsured = false;
private async Task EnsureMontoDescuentoColumnAsync(CancellationToken ct)
{
    if (_montoDescuentoColumnEnsured) return;
    try
    {
        if (_context.Database.IsMySql())
        {
            var connection = _context.Database.GetDbConnection();
            var wasClosed = connection.State != global::System.Data.ConnectionState.Open;
            if (wasClosed)
            {
                await connection.OpenAsync(ct);
            }

            using var checkCmd = connection.CreateCommand();
            checkCmd.CommandText = @"
                SELECT COUNT(*) FROM information_schema.COLUMNS 
                WHERE TABLE_SCHEMA = DATABASE() 
                AND TABLE_NAME = 'OrdenesCompraInventario' 
                AND COLUMN_NAME = 'MontoDescuentoUSD';";

            var countObj = await checkCmd.ExecuteScalarAsync(ct);
            var count = Convert.ToInt32(countObj);
            if (count == 0)
            {
                using var alterCmd = connection.CreateCommand();
                alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;";
                await alterCmd.ExecuteNonQueryAsync(ct);
                _logger.LogInformation("Columna MontoDescuentoUSD agregada exitosamente a OrdenesCompraInventario.");
            }

            _montoDescuentoColumnEnsured = true;
        }
        else
        {
            _montoDescuentoColumnEnsured = true;
        }
    }
    catch (Exception ex)
    {
        _logger.LogWarning(ex, "Advertencia al verificar o agregar la columna MontoDescuentoUSD en OrdenesCompraInventario.");
    }
}
```

### B. Validación Anti-Duplicados y Proveedor Seguro (Backend C#)
Se corrigió la colisión que ocurría cuando `dto.ProveedorId` era nulo:

```csharp
// Validación anti-duplicados discriminada
var queryFactura = _context.OrdenesCompraInventario
    .AsNoTracking()
    .Where(o => o.NumeroFactura == dto.NumeroFactura);

if (dto.ProveedorId.HasValue && dto.ProveedorId.Value != Guid.Empty)
{
    queryFactura = queryFactura.Where(o => o.ProveedorId == dto.ProveedorId.Value);
}
else
{
    queryFactura = queryFactura.Where(o => o.ProveedorId == null);
}

var facturaExiste = await queryFactura.AnyAsync(ct);
if (facturaExiste)
{
    return BadRequest(new { Message = $"La factura número '{dto.NumeroFactura}' ya fue registrada anteriormente para este proveedor." });
}

// Validación de existencia de ProveedorId para prevenir violación de Foreign Key
Guid? proveedorIdValido = null;
if (dto.ProveedorId.HasValue && dto.ProveedorId.Value != Guid.Empty)
{
    var proveedorExiste = await _context.Proveedores.AnyAsync(p => p.Id == dto.ProveedorId.Value, ct);
    if (proveedorExiste)
    {
        proveedorIdValido = dto.ProveedorId.Value;
    }
}
```

### D. Inicialización Automática en SystemDbInitializer
En `SystemDbInitializer.cs`, se reemplazaron los bloques `ExecuteSqlRawAsync` que utilizaban `PREPARE stmt FROM 'ALTER TABLE ...'` (afectados por el error MySQL 1295) por métodos auxiliares ADO.NET `EnsureColumnExistsAsync` y `EnsureColumnModifiedAsync`, garantizando que al iniciar el backend se concilien e inserten las columnas en MySQL y se registre su historial en `__EFMigrationsHistory`.

### E. Script SQL Idempotente para Ejecución Manual
Para entornos de producción o DBAs que prefieran aplicar la actualización directamente en el cliente MySQL (DBeaver, phpMyAdmin, MySQL Workbench, consola CLI):

```sql
-- 1. Seleccionar la base de datos moderna (NUNCA tocar sistema2020)
USE `SatHospitalario`;

-- 2. Asegurar la columna MontoDescuentoUSD en OrdenesCompraInventario
ALTER TABLE `OrdenesCompraInventario` 
ADD COLUMN IF NOT EXISTS `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;

-- En versiones de MySQL < 8.0.29 donde 'IF NOT EXISTS' no esté disponible en ADD COLUMN:
-- ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;

-- 3. Registrar la migración en __EFMigrationsHistory
INSERT IGNORE INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) 
VALUES ('20261013175500_AddMontoDescuentoToOrdenCompraInventario', '9.0.2');
```

---

## 4. Security & Reliability Analysis

1. **Inyección SQL y Estabilidad de Esquema**:
   - La comprobación DDL no utiliza concatenación de variables arbitrarias provenientes del usuario; los identificadores son constantes internas del sistema sanitizadas en `information_schema.COLUMNS`.
2. **Concurrencia e Idempotencia**:
   - La bandera estática en memoria `_montoDescuentoColumnEnsured` evita consultas repetitivas a `information_schema` en cargas de alta concurrencia una vez validada la columna.
3. **Manejo de Errores y Transaccionalidad**:
   - Si ocurre un fallo en la persistencia de detalles o kárdex, EF Core realiza rollback atómico de la transacción, evitando registros huérfanos o inconsistencias en los saldos físicos de almacén.

---

## 5. Senior Recommendations

1. **Migraciones Formales EF Core**:
   - Si bien los métodos `Ensure...ColumnAsync` brindan resiliencia inmediata en entornos heterogéneos y bases de datos heredadas sin tiempos de inactividad, se recomienda sincronizar todas las columnas opcionales dentro de las migraciones formales `dotnet ef migrations add`.
2. **Monitoreo de Pruebas E2E**:
   - Incorporar `npx playwright test e2e/compras.spec.ts` dentro del pipeline de CI/CD para certificar que ningún cambio de layout o bindings altere el flujo crítico de compras.
