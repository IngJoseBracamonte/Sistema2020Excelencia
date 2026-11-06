# Remediación Integral SonarCloud: Vulnerabilidades de Seguridad, Confiabilidad y Deduplicación

## 1. Resumen Ejecutivo (Executive Summary)
Este documento detalla la resolución técnica y arquitectónica de los hallazgos críticos de SonarCloud en el repositorio `Sistema2020Excelencia`. Se subsanó la vulnerabilidad de denegación de servicio por expresiones regulares sin timeout (`csharpsquid:S6444`), se eliminó el error de confiabilidad y accesibilidad por identificador HTML duplicado (`Web:S7930`), se desacopló el modal de edición de proveedores en un componente Angular standalone reutilizable eliminando la duplicación de código (`new_duplicated_lines_density`), y se normalizó la accesibilidad web (WCAG 2.1 AA) y los estilos de impresión CSS (`css:S9423`).

## 2. Mapa Arquitectónico y Análisis de Causas Raíz

### 2.1. Vulnerabilidad Regex Timeout (`csharpsquid:S6444`)
- **Archivo**: `src/SistemaSatHospitalario.Core.Application/Common/Helpers/TelefonoVenezolanoHelper.cs`
- **Causa Raíz**: Métodos estáticos `Regex.IsMatch` y `Regex.Replace` invocados sin parámetro `matchTimeout`, exponiendo la aplicación a un ataque de *Regular Expression Denial of Service (ReDoS)* en caso de procesar cadenas malformadas en hilos de trabajo.
- **Solución**: Se implementó una constante inmutable `private static readonly TimeSpan DefaultRegexTimeout = TimeSpan.FromMilliseconds(500);` y se configuró explícitamente en todas las evaluaciones de expresiones regulares del helper.

### 2.2. Confiabilidad y Accesibilidad HTML (`Web:S7930` & `Web:S7927`)
- **Archivo**: `src/SistemaSatHospitalario.Frontend/src/app/features/inventario/compras/compras.component.html`
- **Causa Raíz**: Coexistían dos controles de entrada (descuento por porcentaje vs. descuento por monto fijo) compartiendo el identificador estático `id="comprasDescuentoGlobalInput"`. Esto provocaba que las etiquetas `<label for="...">` apuntaran siempre al primer control y los lectores de pantalla leyeran nombres inaccesibles.
- **Solución**: Se segregaron los IDs en `comprasDescuentoPorcentajeInput` y `comprasDescuentoMontoInput`, enlazando dinámicamente el `for` del label mediante `[attr.for]="tipoDescuento() === 'porcentaje' ? 'comprasDescuentoPorcentajeInput' : 'comprasDescuentoMontoInput'"`. Además, se ajustaron los `aria-label` de botones para contener el texto visible exacto (`Web:S7927`).

### 2.3. Duplicación de Código y Componente Reutilizable (`new_duplicated_lines_density`)
- **Problema**: El modal para cambio de proveedor con log de auditoría se encontraba duplicado en `compras.component.html` y `cuentas-por-pagar.component.html` (~90 líneas repetidas), elevando la densidad de duplicación nueva a 26.2% (> 3.0% umbral de Quality Gate).
- **Solución**: Creación del componente standalone `ModalModificarProveedorComponent` en `src/app/shared/components/modal-modificar-proveedor/`:
  - Enfoque DB-Driven con Signals y control flow moderno.
  - Comunicación limpia vía `@Input` y `@Output` con eventos tipados `{ nuevoProveedorId: string; motivo: string }`.
  - Reemplazo del markup duplicado en ambos módulos, eliminando más de 160 líneas repetidas.

### 2.4. Limpieza de Especificidad CSS (`css:S9423`)
- **Archivos**: `stock-local-area.component.css` y `src/styles.css`
- **Causa Raíz**: Uso indiscriminado de flags `!important` en reglas de impresión `@media print`.
- **Solución**: Depuración y eliminación de `!important` redundantes manteniendo la especificidad adecuada para medios de impresión A4 portrait.

## 3. Protocolo de Verificación Mandatoria (Terna Obligatoria)
1. **Pruebas Unitarias .NET**: 30/30 pruebas aprobadas (100% éxito en `SistemaSatHospitalario.UnitTests`).
2. **Compilación Backend Release**: 0 advertencias, 0 errores en `SistemaSatHospitalario.WebAPI`.
3. **Verificación Estricta TypeScript**: 0 errores en `tsc --noEmit` y `tsc --noEmit --project tsconfig.spec.json`.
4. **Empaquetado Frontend Producción**: `ng build --configuration docker` completado exitosamente.

