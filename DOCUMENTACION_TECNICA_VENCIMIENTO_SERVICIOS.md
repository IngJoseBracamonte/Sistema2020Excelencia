# Documentación Técnica: Configuración Manual de Fecha de Vencimiento

## 1. Diagnóstico y causa raíz
- En el dominio actual, la fecha de vencimiento pertenece a la entidad `CuentaPorCobrar.FechaVencimiento` (no a `DetalleServicioCuenta` ni a `ServicioClinico`).
- El valor predeterminado de **1 día** provenía de `facturacion.component.ts` (`docMetadata.diasLiquidar: 1`, inicialización y `resetForm()`).
- El formulario `facturacion.component.html` (`Bloque 1: Plazos y Vencimiento`) no disponía de un campo `<input type="date">` para editar `fechaVencimiento`.
- El frontend tampoco enviaba `fechaVencimiento` en `closeAccount`, `updateARMetadata`, ni en los DTO de PDF (`buildCompromisoDto`).
- En backend (`CuentaPorCobrar.RegistrarCondicionesCompromiso`), la condición `if (diasLiquidar.HasValue && diasLiquidar.Value > 0)` tenía precedencia sobre `fechaVencimiento`, sobrescribiendo una fecha manual cuando ambos campos llegaban en la misma petición.

## 2. Cambios implementados

### Backend
- **`src/SistemaSatHospitalario.Core.Domain/Entities/Admision/CuentaPorCobrar.cs`**
  - En `RegistrarCondicionesCompromiso`, se invirtió la precedencia para respetar `fechaVencimiento` cuando es enviada explícitamente (`VenezuelaTimeHelper.ToVenezuelaTime(fechaVencimiento.Value).Date`), calculando `fechaBase.AddDays(diasEfectivos)` únicamente como fallback.
  - `ActualizarMetadataDocumentos` ya respetaba `fechaVencimiento` cuando se proporciona.
- **Migraciones:** No requeridas. La columna `FechaVencimiento` ya existe en `CuentasPorCobrar`.

### Frontend
- **`src/SistemaSatHospitalario.Frontend/src/app/features/admision/facturacion/facturacion.component.ts`**
  - Se agregó `fechaVencimiento: ''` a `docMetadata` (inicialización y `resetForm()`).
  - Se agregaron helpers de fecha de calendario local (`getTodayLocalDate`, `formatDateLocalYYYYMMDD`, `parseLocalDate`) para evitar desfases de un día por conversiones UTC.
  - Se sincronizó bidireccionalmente `setDiasLiquidar` / `onDiasLiquidarChange` con `onFechaVencimientoChange`.
  - Se validó formato y no-anterioridad a la fecha actual en `validarCompromisoForm()`.
  - Se envía `fechaVencimiento` en formato `YYYY-MM-DD` (sin sufijo `Z`, compatible con `VenezuelaTimeHelper.ToVenezuelaTime` para preservar el día exacto) en `ejecutarProcesarCobro`, `ejecutarOmitirComprobante`, `imprimirCompromiso`, `imprimirConformidad`, `imprimirGarantia` y `finalizarFlujoFacturacion`.
- **`src/SistemaSatHospitalario.Frontend/src/app/features/admision/facturacion/facturacion.component.html`**
  - Se añadió `<input id="fechaVencimientoInput" type="date">` en el bloque **Términos del Financiamiento**, enlazado a `getFechaVencimientoValue()` y `onFechaVencimientoChange($event)`.

## 3. Reglas de zona horaria
- `YYYY-MM-DD` deserializado en .NET con `DateTimeKind.Unspecified` es preservado tal cual por `VenezuelaTimeHelper.ToVenezuelaTime(...)`.
- Si un cliente envía una marca de tiempo `UTC`, `VenezuelaTimeHelper` aplica `-4h` (`America/Caracas`).

## 4. Pruebas
- **Backend:** `tests/SistemaSatHospitalario.UnitTests/FechaVencimientoServiciosTests.cs` (5 casos).
- **Frontend:** `src/SistemaSatHospitalario.Frontend/src/app/features/admision/facturacion/facturacion.component.spec.ts` (3 casos).
- **Limitaciones locales:** Las pruebas Angular, de integración contra MySQL real y E2E con Playwright no se ejecutaron en este host porque Docker Desktop está detenido y no está activo el stack de frontend/BD; deben ejecutarse en CI.
