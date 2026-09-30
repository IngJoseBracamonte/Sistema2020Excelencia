# Remediación Arquitectónica de Maintainability SonarQube en Backend (.NET 9 C#)

## 1. Resumen Ejecutivo
Se ejecutó la auditoría y refactorización integral de issues de **Maintainability (Code Smells)** detectados por SonarQube en el backend .NET 9 de **SistemaSatHospitalario**, eliminando deuda técnica crítica bajo principios **SOLID**, **Clean Code** y normalización relacional **3FN**, sin alterar estructuras del sistema legacy (`sistema2020`).

---

## 2. Principios SOLID y Patrones Aplicados

### A. Parameter Objects Inmutables (`readonly record struct`) vs. Constructor/Method Bloat (`csharpsquid:S107`)
**Problema:** Múltiples entidades de dominio y métodos de servicio superaban ampliamente el umbral de 7 parámetros (hasta 18 parámetros en constructores y entidades de auditoría/admisión), degradando la cohesión y violando el Principio de Responsabilidad Única (SRP).

**Solución SOLID:** Se agruparon cohesivamente los parámetros primitivos dispersos en Value Objects / Parameter Objects inmutables con semántica de dominio:
- `DetalleServicioCuenta` & `CuentaServicios.AgregarServicio`:
  - `ServicioItemPrecios(decimal Precio, decimal Honorario = 0m, decimal Cantidad = 1m)`
  - `DetalleServicioConfig(int? TipoServicioId = null, Guid? AreaClinicaId = null, Guid? DetallePadreId = null, Guid? UsuarioCargaId = null, string? LegacyMappingId = null, string? TipoServicioTexto = null)`
- `IInventoryService` & `InventoryService`:
  - `DeductServiceContext(Guid InsumoId, decimal Cantidad, string Origen, Guid CuentaId, Guid? SedeId = null, Guid? UsuarioCargaId = null)`
  - `RecordMovementParams(Guid InsumoId, Guid SedeId, string TipoMovimiento, decimal CantidadOriginal, UnidadMedidaEnum UnidadMedidaOriginal, Guid? UsuarioId, string Motivo)`
- `MovimientoInsumo`:
  - `MovimientoCantidades(decimal CantidadOriginal, decimal CantidadBase, decimal StockAnterior, decimal StockPosterior)`
- `OrdenCirugia`:
  - `CirugiaConfigParams(...)`
- `TriageEnfermeria` & `ValoracionFisica`:
  - `SignosVitales(...)`, `EscalaGlasgow(...)`, `EvaluacionFisicaPrimaria(...)`, `InformacionClinicaAdicional(...)`
- `HistorialModificacionCuenta`:
  - `HistorialModificacionContexto(...)`, `HistorialModificacionTotales(...)`
- `ReciboFactura`:
  - `ReciboFacturaMontos(...)`
- `CajaDeclaracionMetodo`:
  - `CajaDeclaracionMontos(...)`
- `TransferenciaReposicionStock`:
  - `TransferenciaStockParams(...)`
- `ServicioCargadoNotification`:
  - `ServicioCargadoParams(...)`
- `LogAuditoriaPrecio`:
  - `AuditoriaPreciosValores(...)`
- `LogAsignacionHonorario`:
  - `MedicoCambioAuditInfo(...)`

### B. Erradicación de Ternarios Anidados (`csharpsquid:S3358`)
**Problema:** Expresiones ternarias anidadas `cond ? (cond2 ? x : y) : z` obscurecían la intención del código e incrementaban la complejidad ciclomática innecesariamente.
**Solución Clean Code:** Se refactorizaron las 22 ocurrencias a sentencias `if-else` explícitas o expresiones `switch` de C# 9+ tipadas.

### C. Formateo y Parsing de Fechas y Números Resilientes (`csharpsquid:S6580`, `csharpsquid:S9129`)
- Se garantizó el uso estricto de `CultureInfo.InvariantCulture` en todas las proyecciones `ToString("yyyy-MM-dd")`, `ToString("o")` y deserializaciones de fecha para evitar desfases o fallos por locale del servidor o contenedor Docker.

### D. Concurrencia Optimista y Excepciones Específicas (`csharpsquid:S2486`, `csharpsquid:S108`, `csharpsquid:S2139`)
- Se reemplazaron bloques vacíos `catch (Exception) {}` por manejo tipado de `DbUpdateConcurrencyException` y `DbUpdateException` con registro explícito de telemetría / logging de auditoría.

---

## 3. Matriz de Validación de Calidad

| Etapa de Verificación | Comando Ejecutado | Resultado Obtenido |
| :--- | :--- | :--- |
| **Pruebas Unitarias** | `dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj` | **166 / 166 Superadas (0 errores)** |
| **Backend Release** | `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` | **0 Advertencias, 0 Errores** |
| **Frontend TypeScript** | `node node_modules/typescript/lib/tsc.js --noEmit` | **0 Errores en todo el árbol de TS** |
| **Frontend Production Build** | `npm run build` | **0 Errores (Bundle compilado con éxito)** |

---

## 4. Trazabilidad de Integridad
- **Legacy Database Safe**: 0 alteraciones a la base de datos `sistema2020`.
- **3FN Compliance**: No se duplicaron snapshots textuales ni datos derivados; toda referencia a catálogos, sedes, áreas y tipos se conserva normalizada vía claves foráneas y enums fuertemente tipados.
