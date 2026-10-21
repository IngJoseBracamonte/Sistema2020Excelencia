# Documentación de Feature: Optimización de Triage, Búsqueda de Médicos, Disponibilidad de Quirófanos y Acta Remota

- **Rama Feature:** `feature/optimizacion-triage-filtro-medicos-quirofanos-acta`
- **Rama Destino (Target):** `main`
- **Estado de Calidad:** 100% Verificado (0 Errores en Backend Release, 0 Errores en TypeScript `tsc --noEmit`, 0 Errores en Angular Production Bundle, 295/295 Pruebas Unitarias de Backend Pasando).

---

## 1. Resumen Ejecutivo (Executive Summary)

Este Feature consolida cuatro optimizaciones críticas de flujo clínico, logístico y de facturación en el **Sistema Sat Hospitalario**:

1. **Disponibilidad de Quirófanos en Traslados Asistenciales:** Se removió la exclusión restrictiva de sedes en `GetCamasMonitoreoQuery`, permitiendo que el personal médico y de enfermería visualice y asigne quirófanos (ej. "Quirófano 1") en el módulo de Traslado Inteligente de Pacientes al seleccionar el Área de Cirugía y Quirófano, excluyendo de forma estricta únicamente al Almacén Principal logístico.
2. **Impresión Resiliente del Acta de Entrega - Recepción de Turno:** Se reemplazó la apertura de ventanas emergentes (`window.open('', '_blank')`) —que causaban bloqueos en navegadores remotos dejando pestañas congeladas en `about:blank`— por la integración directa con la infraestructura `@media print` de la ventana activa mediante `window.print()`, generando un documento A4 Portrait limpio con membrete, tabla de insumos y firmas dobles.
3. **Buscador de Médicos y Desactivación de Filtro por Especialidad:** En el asistente de carga de servicios y medicamentos (Paso 2: Médico), se incorporó un buscador reactivo por nombre o especialidad médica sobre el catálogo completo y un botón toggle interactivo para eliminar el filtro automático por especialidad sugerida cuando el médico tratante requerido no figure en el filtro inicial.
4. **Triage Opcional en Admisión y Gestión de Órdenes:** Se implementó la opción de omitir la valoración de triage (tanto desde el Paso 1 de selección de paciente como desde el Paso 2 de signos vitales) para casos de ingreso administrativo, facturación directa o cuando los signos vitales ya han sido recabados previamente en piso, permitiendo abrir la cuenta clínica de forma ágil y sin bloqueos.

---

## 2. Diagnóstico, Causa Raíz y Solución Arquitectónica

### A. Quirófanos Disponibles en Traslados
* **Causa Raíz:** En `GetCamasMonitoreoQuery.cs`, la consulta LINQ filtraba rígidamente `&& a.ClasificacionId == SeedConstants.ClasificacionId_Cama && a.SedeId != cirugiaSedeId`, dejando fuera cualquier quirófano.
* **Solución:** Se incluyeron todas las áreas asistenciales activas y se aplicó la regla de negocio de excluir únicamente al Almacén Principal (`SeedConstants.SedeId_Principal`). Se incorporó `.AsSplitQuery()` para evitar explosiones cartesianas (regla `csharpsquid:S8733`).

### B. Acta de Entrega de Turno en Remoto (`about:blank`)
* **Causa Raíz:** El método `imprimirActa()` creaba un documento dinámico en una nueva ventana con `window.open`. En navegadores Chromium bajo entornos remotos (RDP, túneles, IPs remotas), las directivas Opener-Policy y los bloqueadores de popups neutralizaban la inyección de script, dejando la pestaña en blanco.
* **Solución:** Se unificó el flujo con el contenedor `.print-only-container` preexistente en el template HTML. Al hacer clic en "IMPRIMIR ACTA", el modal se cierra y se ejecuta `window.print()` con un breve retardo (150ms). `@media print` oculta el layout de la aplicación y renderiza el acta A4 con formato oficial y paginación impecable.

### C. Filtro de Especialidad de Médicos en Carga Rápida
* **Causa Raíz:** El cálculo reactivo `medicosFiltrados` restringía las opciones del `<select>` a los médicos cuya especialidad coincidiera con las primeras 4 letras de la descripción del servicio. Si el médico tratante pertenecía a otra especialidad o su cargo difería ligeramente, no aparecía en la lista y el usuario no podía seleccionarlo.
* **Solución:**
  * En `StepDoctorSelectComponent` y `StepLabRxPriceComponent` se introdujo el input `[allMedicos]`.
  * Se diseñó un buscador reactivo `filtroBusqueda` que busca por nombre o especialidad en el catálogo completo.
  * Se añadió un botón de acción rápida `Eliminar Filtro (Ver Todos N)` / `Restaurar Filtro Especialidad` con conteo dinámico de médicos.
  * Se implementó un algoritmo defensivo en `medicosVisibles` para asegurar que el médico actualmente seleccionado se conserve en el `<select>` aún cuando el término de búsqueda cambie, evitando que el control pierda el valor seleccionado.

### D. Triage Opcional en Admisión (Gestión de Órdenes)
* **Causa Raíz:** Al ingresar un paciente a la sección de Emergencia desde el panel de Gestión de Órdenes (`cierre-cuenta`), el flujo obligaba a navegar forzosamente al Paso 2 de triage y completar el relato del motivo de consulta y signos vitales, impidiendo que el personal administrativo o de facturación abriera la cuenta sin esos datos clínicos.
* **Solución:**
  * Se introdujo el signal reactivo `omitirTriage` en `CierreCuentaComponent` y `EnfermeriaComponent`.
  * En el Paso 1 se integró una tarjeta interactiva con checkbox para "⚡ Omitir Triage (Apertura Directa)" y un botón de acción inmediata `⚡ OMITIR TRIAGE Y ABRIR CUENTA`.
  * En el Paso 2 se añadió el botón de bypass `⚡ OMITIR TRIAGE Y ABRIR CUENTA` (`omitirTriageYAbrirCuenta()`) que procede directamente a `abrirCuentaParaPaciente(pacienteId)` sin exigir campos clínicos.

---

## 3. Matriz de Archivos Modificados

| Capa | Archivo | Modificación |
| :--- | :--- | :--- |
| **Backend Application** | [GetCamasMonitoreoQuery.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/Queries/Admision/GetCamasMonitoreoQuery.cs) | Inclusión de quirófanos asistenciales, exclusión de Almacén Principal, `.AsSplitQuery()` |
| **Frontend Step Panels** | [step-doctor-select.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/step-panels/step-doctor-select.component.ts) | Buscador por nombre/especialidad, botón toggle para quitar filtro, input `allMedicos` |
| **Frontend Step Panels** | [step-doctor-select.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/step-panels/step-doctor-select.component.spec.ts) | Pruebas unitarias de búsqueda, toggle de filtro y preservación de selección |
| **Frontend Step Panels** | [step-lab-rx-price.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/step-panels/step-lab-rx-price.component.ts) | Buscador por nombre/especialidad y toggle de filtro para estudios de Laboratorio y Rayos X |
| **Frontend Stock Local** | [stock-local-area.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.ts) | Resolución de sede Cirugía/Quirófano, impresión directa vía `window.print()` |
| **Frontend Stock Local** | [stock-local-area.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.html) | Control Flow `@if` y `@for ... @empty` en modal y reporte de impresión A4 |
| **Frontend Stock Local** | [stock-local-area.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.spec.ts) | Pruebas unitarias del modal de entrega, resolución de área y `window.print()` |
| **Frontend Admisión** | [cierre-cuenta.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/cierre-cuenta/cierre-cuenta.component.ts) | Signal `omitirTriage`, bypass en `procesarIngreso` y métodos de apertura directa |
| **Frontend Admisión** | [cierre-cuenta.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/cierre-cuenta/cierre-cuenta.component.html) | Checkbox y botones para omitir triage en pasos 1 y 2, pase de `[allMedicos]` |
| **Frontend Admisión** | [cierre-cuenta.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/cierre-cuenta/cierre-cuenta.component.spec.ts) | Pruebas unitarias de omisión de triage en paso 1 y paso 2 |
| **Frontend Enfermería** | [enfermeria.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/enfermeria.component.ts) | Signal `omitirTriage`, métodos `omitirTriageYAbrirCuenta` y `procesarIngresoSinTriage` |
| **Frontend Enfermería** | [enfermeria.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/enfermeria.component.html) | Controles de omisión de triage en admisión y pase de `[allMedicos]` a stepper |
| **Frontend Enfermería** | [enfermeria.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/enfermeria.component.spec.ts) | Pruebas unitarias de omisión de triage en paso 1 y paso 2 |
| **Frontend Traslados** | [traslados-destino.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.ts) | Normalización `cama.camaId \|\| cama.id`, tarifa quirúrgica sugerida |
| **Frontend Traslados** | [traslados-destino.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.html) | Adaptación de etiquetas a "Cama / Quirófano" |
| **Frontend Traslados** | [traslados-destino.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.spec.ts) | Pruebas unitarias para selección de quirófano y sugerencia de tarifa |
| **Frontend Global Styles** | [styles.css](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/styles.css) | Reglas `@media print` para aislamiento de `.print-only-container` |

---

## 4. Terna de Verificación Obligatoria (Regla 15)

1. **Compilación Release Backend (.NET 9 C#):**
   ```bash
   dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release
   # Resultado: 0 Advertencias, 0 Errores.
   ```
2. **Pruebas Unitarias de Backend (.NET 9 xUnit):**
   ```bash
   dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj
   # Resultado: 295 superadas, 0 con error, 0 omitidas. Total: 295.
   ```
3. **Validación Exhaustiva de Tipos TypeScript:**
   ```bash
   cmd /c "cd /d src/SistemaSatHospitalario.Frontend && node node_modules/typescript/lib/tsc.js --noEmit"
   # Resultado: 0 Errores de tipos en todo el árbol de TypeScript (componentes, servicios, specs).
   ```
4. **Empaquetado Angular Production Bundle:**
   ```bash
   cmd /c "cd /d src/SistemaSatHospitalario.Frontend && npm run build"
   # Resultado: Application bundle generation complete. 0 Errores.
   ```
