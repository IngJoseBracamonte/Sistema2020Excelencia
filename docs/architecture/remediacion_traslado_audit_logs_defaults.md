# Remediación de Auditoría de Traslados y Columnas Legacy sin Valor Predeterminado

## 1. Contexto y Diagnóstico del Incidente
Al intentar trasladar un paciente entre áreas clínicas (ej. de Emergencia a UCI mediante `POST /api/Enfermeria/TrasladoArea`), la solicitud fallaba con error HTTP 500 / `DbUpdateException`.

### Causa Raíz
1. **Entidad `AuditLog` vs. Esquema MySQL:**
   - En la capa de dominio (`AuditLog.cs`), la entidad fue refactorizada a Tercera Forma Normal (3FN), mapeando el usuario a través de `UsuarioIdentityId` (`Guid?`).
   - La tabla física en MySQL `SatHospitalario.AuditLogs` conservaba la columna histórica `UserId longtext NOT NULL` sin valor predeterminado (`DEFAULT NULL`).
   - EF Core, al no mapear `UserId`, excluía dicha columna del comando `INSERT INTO AuditLogs`, provocando la excepción:
     ```
     MySqlConnector.MySqlException (0x80004005): Field 'UserId' doesn't have a default value
     ```
2. **Columnas Históricas y Cláusulas `.HasDefaultValue(...)` en EF Core:**
   - Una auditoría completa de columnas `NOT NULL` sin valor predeterminado en `SatHospitalario` reveló situaciones similares en `DocumentLogs`, `AuditLogsPrecios`, `CajasDiarias`, `StocksSede`, `CirugiaLogs`, `PedidosInterSedeDetalles`, entre otras.
   - Cuando EF Core define `.HasDefaultValue(0.0000m)` para un tipo por valor (ej. `decimal`), si la propiedad tiene el valor predeterminado del CLR (`0m`), EF Core omite la columna en el `INSERT`. Si MySQL no tiene `DEFAULT 0.0000` en la tabla física, la inserción es rechazada.

---

## 2. Solución Implementada

### A. Modificación DDL en MySQL
Se ejecutaron sentencias `ALTER TABLE` para permitir `NULL DEFAULT NULL` en columnas legacy de usuario y establecer `DEFAULT` explícito en columnas numéricas requeridas:

```sql
-- Auditorías y Logs
ALTER TABLE SatHospitalario.AuditLogs 
    MODIFY COLUMN UserId longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.DocumentLogs 
    MODIFY COLUMN UserId varchar(100) NULL DEFAULT NULL,
    MODIFY COLUMN UserName varchar(200) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.AuditLogsPrecios 
    MODIFY COLUMN UsuarioOperador varchar(100) NULL DEFAULT NULL,
    MODIFY COLUMN AutorizadoPor varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.CirugiaLogs 
    MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.HistorialModificacionCuentas 
    MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.HistorialesLimpiezasCamas 
    MODIFY COLUMN UsuarioInicio longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.CirugiasObservacionesHistorial 
    MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.LogsAsignacionHonorario 
    MODIFY COLUMN UsuarioOperador longtext NULL DEFAULT NULL;

-- Cajas y Facturación
ALTER TABLE SatHospitalario.CajasDiarias 
    MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL,
    MODIFY COLUMN NombreUsuario longtext NULL DEFAULT NULL;

-- Inventario y Traslados
ALTER TABLE SatHospitalario.StocksSede 
    MODIFY COLUMN StockActual decimal(18,4) NOT NULL DEFAULT 0.0000;

ALTER TABLE SatHospitalario.PedidosInterSedeDetalles 
    MODIFY COLUMN CantidadDespachada decimal(18,4) NOT NULL DEFAULT 0.0000,
    MODIFY COLUMN CantidadRecibida decimal(18,4) NOT NULL DEFAULT 0.0000;

ALTER TABLE SatHospitalario.CierresInventario 
    MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.TransferenciasReposicionStock 
    MODIFY COLUMN UsuarioId varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.SolicitudesInsumosCirugia 
    MODIFY COLUMN UsuarioSolicitud varchar(100) NULL DEFAULT NULL;

-- Honorarios y Proveedores
ALTER TABLE SatHospitalario.HonorariosConfig 
    MODIFY COLUMN UsuarioConfiguro longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.HonorariosMedicosServicios 
    MODIFY COLUMN UsuarioModifico longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.HonorariumMappingRules 
    MODIFY COLUMN UsuarioCreo longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.PagosProveedores 
    MODIFY COLUMN UsuarioId varchar(100) NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.ReservasTemporales 
    MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;

ALTER TABLE SatHospitalario.DetalleServiciosMedicosResponsables 
    MODIFY COLUMN MontoHonorario decimal(18,2) NOT NULL DEFAULT 0.00;
```

### B. Persistencia Idempotente en `SystemDbInitializer.cs`
Todas estas sentencias se consolidaron en el método `RemediateLegacyColumnsAsync()` de [SystemDbInitializer.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Seeds/SystemDbInitializer.cs), garantizando que cualquier nuevo despliegue o reinicio de contenedor aplique automáticamente la remediación.

---

## 3. Verificación y Resultados
1. **Pruebas Unitarias:**
   - `dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj`
   - **Resultado:** 70/70 pruebas superadas (0 fallas).
2. **Compilación Backend:**
   - `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`
   - **Resultado:** 0 errores, 0 advertencias.
3. **Compilación Frontend:**
   - `npm run build`
   - **Resultado:** 0 errores.
4. **Hot Reload:**
   - Los contenedores de desarrollo detectaron y aplicaron los cambios en caliente sin interrupciones.
