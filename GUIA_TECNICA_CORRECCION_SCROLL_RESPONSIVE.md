# Guía Técnica: Corrección de Desplazamiento Horizontal en Tablas y Barras de Navegación

## 1. Causa raíz
1. **Ocultamiento explícito del scrollbar en barras horizontales de pestañas:**
   - En `system-settings.component.html` (Configuración Maestra: *General, Finanzas, Cuentas por Cobrar, Seguridad, Métodos Pago, Pacientes, Anulaciones*) existía la clase local `.scrollbar-none::-webkit-scrollbar { display: none; }` junto con `style="scrollbar-width: none; -ms-overflow-style: none;"`.
   - En tablets o dispositivos táctiles el usuario podía deslizar con el dedo, pero en escritorio/laptop con mouse no existía barra visible, ni flechas de desplazamiento, ni traducción de rueda vertical del mouse (`wheel`) a desplazamiento horizontal.
   - El mismo patrón `.scrollbar-none` / `scrollbar-width: none` se repetía en `enfermeria.component.html` y `historiales.component.html`.
2. **Contraste insuficiente del scrollbar global en modo oscuro (`styles.css`):**
   - `::-webkit-scrollbar-thumb` usaba `var(--surface-card)` (`#0f172a`) sobre `var(--surface)` (`#0a0f1a`), resultando prácticamente invisible en tablas horizontales como la pestaña **Pacientes** de Configuración Maestra.

## 2. Solución aplicada
- **[`styles.css`](src/SistemaSatHospitalario.Frontend/src/styles.css):**
  - Scrollbars globales y `.custom-scrollbar` con contraste visible (`#475569`, hover `#64748b` / `#e11d48`), `height: 8px; width: 8px`, `scrollbar-width: thin` (Firefox) y `-webkit-overflow-scrolling: touch` (tablets/móviles).
- **[`system-settings.component.ts`](src/SistemaSatHospitalario.Frontend/src/app/features/admin/settings/system-settings.component.ts) y [`system-settings.component.html`](src/SistemaSatHospitalario.Frontend/src/app/features/admin/settings/system-settings.component.html):**
  - Eliminado `.scrollbar-none` y `scrollbar-width: none`.
  - Añadidas flechas laterales funcionales (`data-testid="tabs-scroll-left"` / `data-testid="tabs-scroll-right"`) con estado `disabled` reactivo según `scrollLeft`, `clientWidth` y `scrollWidth`.
  - Añadido manejador `(wheel)="onTabsWheel($event)"` para desplazar horizontalmente las pestañas usando la rueda del mouse en PC.
  - Añadido `min-w-[780px]` y `custom-scrollbar` a la tabla de **Pacientes** para evitar cortes o compresión de columnas.
- **[`enfermeria.component.html`](src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/enfermeria.component.html) y [`historiales.component.html`](src/SistemaSatHospitalario.Frontend/src/app/features/inventario/historiales/historiales.component.html):**
  - Reemplazado `scrollbar-none` y `scrollbar-width: none` por `custom-scrollbar`.

## 3. Pruebas automatizadas
- Se agregó la suite Playwright [`horizontal-scroll-responsive.spec.ts`](src/SistemaSatHospitalario.Frontend/e2e/horizontal-scroll-responsive.spec.ts) cubriendo los viewports `1920x1080`, `1366x768`, `1024x768` y `390x844`.
- **Nota de entorno local:** Docker Desktop / Node no están disponibles localmente en este equipo Windows para ejecutar `ng build` o Playwright; deben ejecutarse en el pipeline de CI del Pull Request.
