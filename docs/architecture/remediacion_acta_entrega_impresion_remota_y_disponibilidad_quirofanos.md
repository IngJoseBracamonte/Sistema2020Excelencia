# Remediación: Impresión Resiliente de Acta de Entrega de Turno y Disponibilidad de Quirófanos

## 1. Executive Summary
Se resolvieron dos incidencias críticas de operación clínica y logística hospitalaria:
1. **Disponibilidad de Quirófanos en Traslados:** Al seleccionar "Área de Cirugía y Quirófano" en el módulo de Traslado Inteligente de Pacientes (Cierre de Cuenta y Enfermería), el selector de camas mostraba `"--- NO HAY CAMAS DISPONIBLES ---"`. Se removió el filtro restrictivo de clasificación en el backend permitiendo que los quirófanos disponibles sean seleccionables para traslados y asignaciones quirúrgicas.
2. **Impresión Remota de Acta de Entrega - Recepción de Turno:** En accesos remotos y entornos de red hospitalarios, el botón de generar acta abría una pestaña huérfana en `about:blank` sin renderizar ni imprimir el documento. Se eliminó la manipulación manual de popups HTML (`window.open('', '_blank')`) y se unificó el flujo con la infraestructura nativa de impresión `@media print` del sistema mediante `window.print()`, garantizando renderizado fiel en formato A4 portrait sin bloqueos de navegador.

---

## 2. Diagnóstico y Causa Raíz

### A. Omisión de Quirófanos en `GetCamasMonitoreoQuery`
- **Causa Raíz:** En `GetCamasMonitoreoQuery.cs`, la consulta LINQ aplicaba un filtro `&& a.ClasificacionId == SeedConstants.ClasificacionId_Cama && a.SedeId != cirugiaSedeId`. Esto forzaba a excluir cualquier ubicación con clasificación `ClasificacionId_Quirofano` o asociada a la sede de Cirugía.
- **Impacto:** Los quirófanos operativos (como "Quirófano 1") quedaban omitidos del inventario de ubicaciones devueltas a la API, provocando que los componentes de traslado en el frontend no encontraran camas asociadas al seleccionar Cirugía.
- **Solución Arquitectónica:** Se generalizó la consulta para incluir todas las áreas clínicas asistenciales, aplicando la regla de negocio de excluir únicamente el `Almacén Principal` (almacén administrativo/logístico). Se agregó `.AsSplitQuery()` para prevenir explosiones cartesianas (regla EF Core `csharpsquid:S8733`).

### B. Bloqueo de Popup `about:blank` en Impresión Remota
- **Causa Raíz:** `StockLocalAreaComponent.imprimirActa()` creaba una ventana con `window.open('', '_blank')` y trataba de inyectar `innerHTML` con `printWin.document.documentElement.innerHTML = htmlContent;`. En navegadores Chromium modernos accediendo de forma remota (IP, túnel o dominio hospitalario), las directivas de seguridad (Opener-Policy, sandbox y bloqueadores de ventanas emergentes) neutralizan la manipulación cruzada de documentos `about:blank`, congelando la pestaña en blanco.
- **Inconsistencia Detectada:** El componente ya contaba con una plantilla A4 data-bound completa en su propio template HTML (`.print-only-container`) y reglas CSS dedicadas en `@media print` en `stock-local-area.component.css` y `styles.css`.
- **Solución Arquitectónica:**
  - Al hacer clic en "IMPRIMIR ACTA (A4)", se cierra el modal de captura de personal (`showActaModal.set(false)`) y se invoca de forma directa y asíncrona `window.print()`.
  - El motor nativo de impresión del navegador toma el control inmediato, formateando el documento en A4 con encabezados, tabla de insumos del stock local con paginación limpia (`page-break-inside: avoid`), declarativa legal y firmas dobles (saliente y entrante), sin requerir popups ni pestañas secundarias.

### C. Remediación de Impresión en Blanco en Chrome Print Preview
- **Causa Raíz:** En `styles.css`, la regla `@media print` incluía el selector:
  `body:has(.print-only-container) app-enfermeria > div > *:not(app-stock-local-area) { display: none !important; }`
  Dado que en `enfermeria.component.html` el componente `<app-stock-local-area>` se encuentra anidado dentro de `<div *ngIf="moduleTab() === 'stock'">`, dicho elemento padre es una etiqueta `<div>` (no `<app-stock-local-area>`), por lo que `:not(app-stock-local-area)` evaluaba a `true` y aplicaba `display: none !important;` al contenedor completo del tab. Esto destruía la visibilidad de `<app-stock-local-area>` y de su contenedor hijo `.print-only-container`, generando un documento totalmente blanco en la vista previa de impresión de Chrome/Edge.
- **Solución Arquitectónica:**
  1. Se eliminó el selector defectuoso `:not(app-stock-local-area)`.
  2. Se marcaron con la clase `.no-print` los encabezados, selector de sedes y vistas no imprimibles de `enfermeria.component.html`.
  3. En `styles.css` y `stock-local-area.component.css`, se definió `.print-only-container` con `position: static !important; width: 100% !important;` en lugar de `position: absolute`, permitiendo que el motor de renderizado de Chrome pagine las tablas largas de inventario ordenadamente a lo largo de varias páginas A4 con encabezados repetidos (`display: table-header-group !important;`).
  4. Se resetearon las propiedades de scroll y viewport (`h-screen`, `overflow-hidden`, `overflow-y-auto`, `main`, `app-user-layout`) a `height: auto !important; overflow: visible !important;` durante `@media print`, eliminando el corte artificial de páginas.
  5. Se añadió prueba unitaria en `stock-local-area.component.spec.ts` validando la presencia del membrete, renglones de stock y firmas en `.print-only-container`.


---

## 3. Implementación Técnica

### Backend (.NET 9 / EF Core)
- [GetCamasMonitoreoQuery.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/Queries/Admision/GetCamasMonitoreoQuery.cs):
  - Inclusión de quirófanos asistenciales.
  - Exclusión selectiva del Almacén Principal (`SeedConstants.SedeId_Principal`).
  - `.AsSplitQuery()` para optimización LINQ EF Core.
  - Mapeo defensivo de `EstadoUbicacion.Ocupada` vs `EstadoUbicacion.Disponible`.

### Frontend (Angular 19 / TypeScript)
- [stock-local-area.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.ts):
  - Resolución dinámica de sede para Cirugía/Quirófano:
    ```typescript
    else if (norm.includes('CIRUGIA') || norm.includes('CIRUGÍA') || norm.includes('QUIROFANO') || norm.includes('QUIRÓFANO')) {
      resolvedId = '10000000-0000-0000-0000-000000000005';
    }
    ```
  - Simplificación de `imprimirActa()`:
    ```typescript
    public imprimirActa(): void {
      this.showActaModal.set(false);
      setTimeout(() => {
        window.print();
      }, 150);
    }
    ```
- [stock-local-area.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.html):
  - Migración a Control Flow moderno `@if (showActaModal())` y `@for (item of stockItems(); track item.insumoId || item.codigo) { ... } @empty { ... }`.
  - Inclusión de fila accesible cuando el inventario local no tiene ítems registrados.
- [styles.css](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/styles.css):
  - Ajuste del selector `@media print` para ocultar elementos de `app-stock-local-area` que no correspondan a `.print-only-container`.
- [traslados-destino.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.ts) & [traslados-destino.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.html):
  - Manejo de camas y quirófanos mediante `cama.camaId || cama.id`.
  - Texto adaptativo en dropdown: "Asignar Cama / Quirófano en Área Destino".

---

## 4. Pruebas Unitarias y Verificación (TDD)

### Pruebas Unitarias Backend (`TrasladoInteligenteDbDirectTests.cs`)
1. `TestDirectoBD_GetCamasMonitoreo_RetornaQuirofanosDisponiblesYExcluyeAlmacenPrincipal`: Valida que los quirófanos asociados a la sede de Cirugía sean devueltos como disponibles y que el Almacén Principal quede estrictamente excluido.
2. `TestDirectoBD_GetCamasMonitoreo_QuirofanoOcupado_MarcaEstadoOcupada`: Valida la detección de cuentas activas en quirófanos marcándolos como "Ocupada".
- **Resultado:** 295/295 pruebas unitarias de backend aprobadas (100% pasando).

### Pruebas Unitarias Frontend
1. [traslados-destino.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.spec.ts):
   - Valida que al seleccionar `Área de Cirugía y Quirófano` se filtre y disponibilice el quirófano para traslado con su monto de traslado sugerido ($450).
2. [stock-local-area.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/stock-local-area/stock-local-area.component.spec.ts):
   - Valida la apertura del modal con fecha/hora formateada.
   - Valida el cierre del modal y la invocación de `window.print()` sin invocar `window.open` (cero pestañas `about:blank`).
   - Valida resolución de sede y filtrado de existencias.

### Terna de Verificación Obligatoria (Regla 15)
- **1. Backend Release Build:**
  `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`
  -> **0 Advertencias, 0 Errores.**
- **2. TypeScript Exhaustivo:**
  `node node_modules/typescript/lib/tsc.js --noEmit`
  -> **0 Errores en todo el árbol de TypeScript.**
- **3. Angular Production Bundle:**
  `npm run build`
  -> **0 Errores, generación de bundles completada con éxito.**
