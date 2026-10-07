# Arquitectura de Responsividad Multi-Dispositivo: Modales de Compromiso, Garantía y Cuentas por Cobrar

## 1. Contexto Operativo y Diagnóstico del Incidente
Al visualizar el modal de **Compromiso de Pago / Garantía Prendaria** en pantallas de computadoras portátiles (laptops con resoluciones verticales de 768px o escalado de Windows al 125%/150%), tablets o dispositivos móviles, se evidenciaban fallas graves de maquetación y accesibilidad:
1. **Desbordamiento Vertical y Botones Ocultos:**
   El contenedor del modal carecía de una restricción de altura máxima (`max-h`) y de un contenedor interno con desplazamiento (`overflow-y-auto`). Al contener más de 12 campos de formulario (Responsable, Garante, Fiador, Conceptos, Días, Cuotas, Edad, Garantías Prendarias), la altura del modal sobrepasaba el alto visible de la pantalla (`viewport height`). Como consecuencia, los botones de acción primarios (*"Cancelar"*, *"Guardar Garantías"*, *"Descargar Compromiso / Garantía"*) quedaban completamente cortados o renderizados fuera del alcance del usuario, por debajo de la barra de tareas de Windows.
2. **Colapso en Dispositivos Móviles (`grid-cols-2` estricto):**
   Los campos estaban forzados en dos columnas (`grid grid-cols-2`) sin breakpoints adaptativos, lo que en pantallas móviles (< 640px) apretaba los inputs en anchos menores a 140px, deteriorando la legibilidad.
3. **Corte Horizontal de Botones en Footer:**
   Los botones de acción estaban colocados en un contenedor horizontal rígido con paddings fijos extensos (`px-6 py-4`). En pantallas estrechas, los botones se montaban unos sobre otros o se salían del margen derecho de la pantalla ("no se ven partes de los botones").

---

## 2. Decisiones de Arquitectura de UI/UX (Patrón Tríptico Fijo-Scrollable)

Para resolver definitivamente el problema en todos los factores de forma (**Teléfonos Móviles, Tablets, Laptops y Monitores de Escritorio / PC Normal**), se implementó una estructura de 3 capas en los modales de `ReceivablesComponent` y `SegurosDashboardComponent`:

```mermaid
graph TD
    A["Modal Overlay (fixed inset-0, z-[200], p-2 sm:p-4 md:p-6)"] --> B["Dialog Card (max-h-[92vh] sm:max-h-[90vh], flex flex-col)"]
    B --> C["1. Header Fijo (shrink-0): Título + Subtítulo + Botón Cerrar (X)"]
    B --> D["2. Cuerpo Central Scrollable (flex-1 overflow-y-auto custom-scrollbar): Grid 1 Col en Móvil, 2 Cols en Tablet/Desktop"]
    B --> E["3. Footer Fijo (shrink-0): Botones de Acción Adaptativos (Stack en móvil, Row en Desktop)"]
```

### A. Capa 1: Header Fijo (`shrink-0`)
- **Permanencia**: Se mantiene siempre anclado en la parte superior del modal.
- **Botón de Cierre Rápido (X)**: Permite cerrar el modal en cualquier momento mediante toque o clic sin tener que desplazarse al fondo.
- **Tipografía Escalable**: `text-base sm:text-xl font-black` con truncado elegante (`truncate`) para evitar saltos de línea desproporcionados en pantallas pequeñas.

### B. Capa 2: Cuerpo Scrollable (`flex-1 overflow-y-auto custom-scrollbar min-h-0`)
- **Breakpoints Fluidos**:
  - `grid-cols-1` para smartphones (< 640px).
  - `sm:grid-cols-2` para tablets, laptops y pantallas de escritorio.
  - Campos de ancho completo (Dirección, Conceptos, Fiador, Garantías) utilizan `col-span-1 sm:col-span-2`.
- **Items de Garantía Responsivos**: En pantallas móviles, los campos de descripción y valor se apilan de forma natural (`flex flex-col sm:flex-row`), evitando que el botón de eliminar o los inputs numéricos se salgan de la pantalla.
- **Independencia de Altura**: No importa cuán larga sea la lista de conceptos o bienes en garantía, únicamente se desplaza el cuerpo interno, garantizando que el encabezado y el pie del modal nunca se muevan.

### C. Capa 3: Footer Fijo de Acciones (`shrink-0`)
- **Permanencia Garantizada**: Anclado en el fondo del modal con fondo oscuro contrastante (`bg-slate-950/80 backdrop-blur-md border-t border-white/5`).
- **Comportamiento en Móviles (< 640px)**:
  - Los botones se apilan verticalmente con `flex-col-reverse` (el botón de confirmación/descarga arriba y el botón de cancelar abajo para ergonomía de pulgar).
  - Ancho completo (`w-full`) y objetivos táctiles cómodos (`py-2.5 sm:py-3.5`).
- **Comportamiento en Tablets, Laptops y Monitores de Escritorio ($\ge$ 640px)**:
  - Disposición horizontal en fila (`sm:flex-row justify-end items-center gap-3`).
  - Textos e iconos nítidos, sin cortes ni desbordamientos horizontales.

---

## 3. Matriz de Adaptabilidad por Dispositivo

| Dispositivo | Resolución Típica | Comportamiento del Modal | Botones de Acción |
| :--- | :--- | :--- | :--- |
| **Teléfono Móvil** | 360px – 480px ancho | 1 Columna, padding `p-2`, scroll interno, `max-h-[94vh]`. | Apilados verticalmente, ancho completo, 100% visibles. |
| **Tablet** | 768px – 1024px ancho | 2 Columnas, padding `p-4`, scroll fluido, `max-h-[90vh]`. | En fila horizontal o wrap limpio, sin solapamientos. |
| **Laptop** | 1366x768 / 1080p (Escala 125%-150%) | 2 Columnas, header y footer anclados, cuerpo scrollable. | **Siempre visibles**, nunca quedan detrás de la barra de tareas. |
| **PC Normal / Desktop** | 1920x1080+ / 1440p / 4K | 2 Columnas con máxima comodidad, estética glassmorphic. | Alineados a la derecha, espaciados y con sombras de acento. |

---

## 4. Componentes Refactorizados

1. [receivables.component.html](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/receivables/receivables.component.html):
   - Refactorización de `showInsuranceModal()` con arquitectura tríptica (`shrink-0` header, `overflow-y-auto` body, `shrink-0` footer).
   - Optimización de `selectedAR()` (modal de liquidación) con paddings adaptativos y `max-h-[94vh]`.
   - Ajuste responsivo del contenedor principal (`p-3 sm:p-5 md:p-8`), encabezado y tabla (`min-w-[700px]` con scroll horizontal).
2. [seguros-dashboard.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/seguros/seguros-dashboard.component.ts):
   - Refactorización del modal de compromiso/garantía con la misma arquitectura de 3 capas.
   - Inclusión del icono `X` para cierre en header.
   - Ajustes responsivos en barra de filtros, tarjeta consolidadora y tabla.
