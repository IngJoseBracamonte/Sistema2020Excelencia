# Memoria de Arquitectura: Módulo de Compras con Desglose Tributario (IVA 16% / Exento), Retenciones SENIAT y Cuentas por Pagar (CxP)

## 1. Executive Summary & Contexto de Negocio
En el sistema hospitalario venezolano, la adquisición de insumos médicos y farmacéuticos está sujeta a normativas fiscales específicas (SENIAT - Contribuyentes Especiales). Determinados insumos gozan de exención tributaria (material médico-quirúrgico y medicamentos esenciales), mientras que otros están gravados con la alícuota general de IVA (16%).
Como agente de retención (Contribuyente Especial), la institución hospitalaria está obligada por ley a retener un porcentaje del IVA facturado (habitualmente el 75% o 100%), enterándolo directamente a la administración tributaria.

Por consiguiente, el monto líquido o neto adeudado al proveedor en **Cuentas por Pagar (CxP)** no equivale al total de la factura, sino al:
$$\text{Neto a Pagar (CxP)} = \text{Total Factura} - \text{IVA Retenido}$$

Esta memoria técnica documenta la arquitectura de dominio, persistencia EF Core, API REST y experiencia de usuario (Angular Signals) implementada en la versión v4.0.13.

---

## 2. Blueprint Arquitectónico y Modelo de Dominio

### 2.1 Principios Rectores
1. **USD-First**: Toda la persistencia y operaciones contables base se efectúan en Dólares ($ USD).
2. **Normalización 3FN y Desglose Atómico**:
   - Cada renglón de compra especifica explícitamente su tratamiento tributario (`AplicaIva: boolean`, con alícuota por defecto 16%).
   - La orden de compra (`OrdenCompraInventario`) persiste de forma inmutable el desglose:
     - `MontoBaseImponibleUSD`
     - `MontoExentoUSD`
     - `MontoIvaUSD`
     - `PorcentajeRetencionIva` (0%, 75%, 100%)
     - `MontoIvaRetenidoUSD`
     - `MontoTotalFacturaUSD`
     - `MontoTotalUSD` (Neto adeudado al proveedor para CxP)

### 2.2 Diagrama de Flujo y Secuencia

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Compras
    participant UI as ComprasComponent (Angular 19)
    participant Ctrl as InventoryController
    participant DB as MySQL (SatHospitalarioDbContext)
    participant CxP as CuentasPorPagarController / Handler

    Admin->>UI: Ingresa Renglones de Insumos (Marca Exento o Aplica IVA 16%)
    Admin->>UI: Selecciona % de Retención IVA SENIAT (75%, 100%, 0%)
    UI->>UI: Signals computan Base, Exento, IVA, Retención y Saldo Neto CxP
    Admin->>UI: Clic en "Confirmar e Ingresar a Inventario"
    UI->>Ctrl: POST /api/admin/inventory/record-purchase (con flags de IVA y Retención)
    Ctrl->>DB: Actualiza StockSede, Crea MovimientoInsumo por ítem
    Ctrl->>DB: Crea OrdenCompraInventario con Desglose Tributario Atómico
    DB-->>Ctrl: Commit exitoso
    Ctrl-->>UI: 200 OK

    Note over UI,CxP: Flujo de Amortización / Abono en Cuentas por Pagar
    Admin->>CxP: GET /api/CuentasPorPagar/ordenes-compra
    CxP-->>UI: Retorna OrdenCompraDto con desglose completo y SaldoPendienteUSD
    Admin->>UI: Registra Abono (Bs. con tasa o USD)
    UI->>CxP: POST /api/CuentasPorPagar/registrar-pago
    CxP->>DB: Registra PagoProveedor y evalúa tolerancia <= $0.005 para marcar 'Pagado'
```

---

## 3. Implementación Técnica en Código

### 3.1 Agregado de Dominio y Value Object (`OrdenCompraInventario.cs`)
El modelo encapsula los datos impositivos en el Value Object / Record inmutable `DesgloseTributario` (eliminando la sobrecarga de parámetros primitivos según la regla S107):
```csharp
public record DesgloseTributario(
    decimal MontoBaseImponibleUSD,
    decimal MontoExentoUSD,
    decimal MontoIvaUSD,
    decimal PorcentajeRetencionIva
);

public OrdenCompraInventario(
    string numeroFactura, 
    DateTime fechaEmision, 
    DesgloseTributario desglose,
    Guid? proveedorId = null, 
    string? observaciones = null)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura);
    ArgumentNullException.ThrowIfNull(desglose);

    if (desglose.MontoBaseImponibleUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "La base imponible no puede ser negativa.");
    if (desglose.MontoExentoUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto exento no puede ser negativo.");
    if (desglose.MontoIvaUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto de IVA no puede ser negativo.");
    if (desglose.PorcentajeRetencionIva < 0 || desglose.PorcentajeRetencionIva > 100) 
        throw new ArgumentOutOfRangeException(nameof(desglose), "El porcentaje de retención debe estar entre 0 y 100.");

    var totalFactura = Math.Round(desglose.MontoBaseImponibleUSD + desglose.MontoExentoUSD + desglose.MontoIvaUSD, 2);
    if (totalFactura <= 0) 
        throw new ArgumentOutOfRangeException(nameof(desglose), "El monto total de la factura debe ser mayor a cero.");

    Id = Guid.NewGuid();
    NumeroFactura = numeroFactura.Trim();
    ProveedorId = proveedorId;
    FechaEmision = fechaEmision;
    MontoBaseImponibleUSD = Math.Round(desglose.MontoBaseImponibleUSD, 2);
    MontoExentoUSD = Math.Round(desglose.MontoExentoUSD, 2);
    MontoIvaUSD = Math.Round(desglose.MontoIvaUSD, 2);
    PorcentajeRetencionIva = Math.Round(desglose.PorcentajeRetencionIva, 2);
    MontoIvaRetenidoUSD = Math.Round(MontoIvaUSD * (PorcentajeRetencionIva / 100m), 2);
    MontoTotalFacturaUSD = totalFactura;
    
    // El monto neto a pagar al proveedor es el total de la factura menos el IVA retenido
    MontoTotalUSD = Math.Round(MontoTotalFacturaUSD - MontoIvaRetenidoUSD, 2);
    Estado = "PorPagar";
    Observaciones = observaciones?.Trim();
}
```

### 3.2 Migración EF Core
Se incluyó la migración `20260925050343_AddIvaAndRetencionesToOrdenCompraInventario` con precisión `decimal(18,2)` para los nuevos campos tributarios:
- `MontoBaseImponibleUSD`
- `MontoExentoUSD`
- `MontoIvaUSD`
- `PorcentajeRetencionIva`
- `MontoIvaRetenidoUSD`
- `MontoTotalFacturaUSD`

### 3.3 Experiencia de Usuario Reactiva (`compras.component.ts` & `cuentas-por-pagar.component.ts`)
- Configuración de IVA por renglón mediante toggle/checkbox con badge visual (verde para Exento, azul para Gravado 16%).
- Preselección estándar de retención SENIAT (75%) con opción a 100% o 0%.
- Tarjeta de resumen de liquidación fiscal con desglose en tiempo real:
  - Base Imponible ($)
  - Monto Exento ($)
  - IVA Estimado ($)
  - IVA a Retener ($)
  - Total Factura ($)
  - Saldo CxP Proveedor ($)

---

## 4. Matriz de Pruebas y Validación de Calidad

| Capa | Componente / Suite | Casos Validados | Resultado |
| :--- | :--- | :--- | :--- |
| **Backend (Domain)** | `OrdenCompraInventarioIvaRetencionTests` | 5 pruebas (Retención 75% caso DROCAR, Retención 100%, 0%, Facturas Exentas, Abonos parciales y totales) | **PASSED (100%)** |
| **Backend (Application)** | `RegistrarPagoProveedorCommandHandlerTests` | 6 pruebas (Abonos parciales, Abonos totales, Validación de saldo, Validación de argumentos, DTO mapping) | **PASSED (100%)** |
| **Frontend (Testing)** | `compras.component.spec.ts` | Pruebas de cálculo de IVA, retención, modal de abono, inputs numéricos bilingües y sanitización | **PASSED (100%)** |
| **Verificación Terna** | CLI / Pipeline | 136 Unit Tests .NET superados, `tsc --noEmit` 0 errores, `npm run build` exitoso | **PASSED (100%)** |
