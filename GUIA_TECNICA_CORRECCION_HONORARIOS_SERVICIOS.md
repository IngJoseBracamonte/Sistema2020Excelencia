# Guía Técnica: Corrección de Carga de Honorarios Configurados en Catálogo de Servicios

## 1. Causa raíz
Existía una sobrescritura explícita del honorario a `0` para cualquier servicio clasificado como estudio de imagen (`esEstudioImagen` / `esEstudioImagenBase`) tanto en el Frontend como en el Backend:
- **Frontend (`src/SistemaSatHospitalario.Frontend/src/app/features/admision/facturacion/facturacion.component.ts`):**
  - `calculateServicePricing` (líneas 1055 y 1057): forzaba `defaultHonorary = esEstudioImagen ? 0 : ...` y `finalHonorary = esEstudioImagen ? 0 : ...`.
  - `addServiceToLocalCart` (línea 1092) y `cargarServicioAsync` (línea 1227): forzaban `honorarioBase: esEstudioImagen ? 0 : ...`.
- **Backend (`src/SistemaSatHospitalario.Core.Application/Commands/Admision/CargarServicioACuentaCommand.cs`):**
  - Líneas 274–277: `if (esEstudioImagenBase) { finalHonorario = 0m; }`, descartando el `HonorarioBase` configurado en `ServicioClinico`.

Por ejemplo, en `RX Tórax` configurado con **Clínica `$8.00` + Honorario `$2.00`**, el sistema cargaba `Total: $8.00` y `Hon.: $0.00`.

## 2. Solución aplicada
- **Backend (`CargarServicioACuentaCommand.cs`):**
  - Eliminado el bloque que forzaba `finalHonorario = 0m` para estudios de imagen.
  - Si `esEstudioImagenBase` es verdadero y no hay honorario de médico específico, se respeta dinámicamente `baseService.HonorarioBase` (si es `0`, sigue quedando en `0` sin sumar ningún informe médico ni inventar valores).
  - Si `request.Precio == basePrice`, el total se calcula como `basePrice + doctorHonorary` sin duplicación.
- **Frontend (`facturacion.component.ts`):**
  - `calculateServicePricing` lee siempre `catalogHonorary = Number(s.honorarioUsd ?? s.honorarioBase ?? 0)` y lo suma al `precioBase` (priorizando el honorario del médico solo cuando aplica consulta o existe un médico con honorario > 0).
  - `addServiceToLocalCart` y `cargarServicioAsync` conservan `s.honorarioBase ?? finalHonorary`.

## 3. Pruebas agregadas
- Backend: [`tests/SistemaSatHospitalario.UnitTests/HonorariosCatalogoServiciosTests.cs`](tests/SistemaSatHospitalario.UnitTests/HonorariosCatalogoServiciosTests.cs) (`$8 + $2 = $10`, `$10 + $3 = $13`, `$60 + $0 = $60`).
- Frontend: [`facturacion.component.spec.ts`](src/SistemaSatHospitalario.Frontend/src/app/features/admision/facturacion/facturacion.component.spec.ts) (`RX Tórax 8 + 2 = 10` y estudio sin honorario `60 + 0 = 60`).
