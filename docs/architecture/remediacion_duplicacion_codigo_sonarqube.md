# Remediación Integral de Duplicación de Código SonarQube / Clean Architecture (PR Release)

## 1. Executive Summary
Este documento detalla la resolución integral de los **48 issues de duplicación de código** (`duplications:duplicated_code`) reportados por SonarQube en el **Sistema Sat Hospitalario v4.0.13**, junto con la remediación de seguridad en queries DDL (`csharpsquid:S2077`) y variables de depuración en contenedores Docker (`docker:S4507`).

La refactorización elevó la calidad del código mediante la extracción de componentes standalone reusables en Angular 19+ (Signals, OnPush), utilidades puras y clases base en .NET 9 WebAPI (Clean Architecture + CQRS MediatR), garantizando 0% de impacto en la base de datos legacy (`sistema2020`) y 100% de apego a la arquitectura DB-Driven.

---

## 2. Mapa de Refactorizaciones por Capa y Componente

### A. Frontend: Componentes Standalone Compartidos
1. **`PageHeaderComponent` (`app/shared/components/page-header/page-header.component.ts`)**:
   - **Problema:** Encabezados con fondos de cristal (`bg-surface-card backdrop-blur-3xl`), efectos de luz ambiental y tipografía idéntica repetidos en múltiples vistas.
   - **Solución:** Componente standalone con transclusión declarativa (`ng-content select="[header-icon]"`, `ng-content select="[header-actions]"`).
   - **Vistas Unificadas:** `hospitalizacion.component.html`, `cierre-cuenta.component.html` y `facturacion.component.html`.

2. **`ModalPagoProveedorComponent` (`app/shared/components/modal-pago-proveedor/`)**:
   - **Problema:** Lógica completa de abonos a proveedores, cálculo multidivisa (Bs/USD), tasa de cambio, verificación de tolerancia a centavos ($\le 0.005$) y validaciones repetidas palabra por palabra.
   - **Solución:** Componente modal autocontenido con inputs/outputs reactivos (`@Input` / `@Output`), validación tributaria y sanitización decimal tolerante a comas/puntos.
   - **Vistas Unificadas:** `compras.component` y `cuentas-por-pagar.component`. Incluye suite de pruebas unitarias dedicada (`modal-pago-proveedor.component.spec.ts`).

3. **`ModalAltaMedicaComponent` (`app/features/enfermeria/components/modal-alta-medica/`)**:
   - **Problema:** Formulario y modal de alta clínica duplicado entre el panel operativo de enfermería y la sección de traslados a destino.
   - **Solución:** Extracción a componente standalone reutilizable con validación de destino, médico tratante y diagnóstico de egreso.
   - **Vistas Unificadas:** `enfermeria.component.html` y `traslados-destino.component.html`.

4. **`ActionToastComponent` (`app/shared/components/action-toast/`)**:
   - **Problema:** Sistema de toasts y notificaciones de éxito/error replicado en múltiples paneles clínicos.
   - **Solución:** Componente visual flotante unificado con animaciones Tailwind y soporte de íconos Lucide.
   - **Vistas Unificadas:** `patient-history.component.html` y `enfermeria.component.html`.

5. **Catálogo Clínico (`CATALOG_SHARED_SECTIONS`)**:
   - **Problema:** 8 modales de edición clínica compartían bloques HTML y handlers masivos para BOM de recetas, honorarios médicos y sugerencias de insumos.
   - **Solución:** Reutilización sistemática mediante `BaseCatalogEditComponent` y directivas compartidas en `edit-cirugia`, `edit-tomografia`, `edit-consulta`, `edit-hospitalario`, `edit-laboratorio`, `edit-medicamento`, `edit-procedimiento` y `edit-servicio`.

---

### B. Frontend: Utilidades Puras y Helpers
1. **`file-download.util.ts`**:
   - Métodos unificados: `triggerFileDownload(blob, filename)` y `openBlobInNewTab(blob)`.
   - Deduplicó la manipulación manual de `window.URL.createObjectURL` en `cajas`, `dashboard`, `expediente-facturacion`, `receivables` y `facturacion`.

2. **`compromiso-pdf.util.ts`**:
   - Métodos unificados: `buildCompromisoDto` y `calcularEdad`.
   - Centraliza el ensamblado de DTOs para emisión de compromisos de pago y garantías tanto en `facturacion.component.ts` como en `receivables.component.ts`.

3. **`insumo-filter.util.ts`**:
   - Función pura `filterInsumo(item, term)` para búsqueda multi-campo (código, nombre, principio activo).
   - Implementado en `catalogo.component.ts` y `descarte.component.ts`.

4. **`pedidos-filter.util.ts`**:
   - Función pura `filterPedidos(pedidos, term, estado)` para filtrado reactivo de pedidos inter-sede.
   - Implementado en `pedidos-aprobacion.component.ts` y `envios-recepciones.component.ts`.

---

### C. Backend: Capa Application y Dominio (.NET 9)
1. **`TriageYValoracionClinicalData`**:
   - Clase base abstracta conteniendo las 29 propiedades de constantes vitales, signos neurológicos (Glasgow), vías aéreas, antecedentes y examen físico.
   - Heredada por `TriageYValoracionDto` y `TriageYValoracionBaseCommand`.
   - Método unificado `FromEntities(triage, valoracion)` centralizado, reduciendo duplicaciones en `GetTriageYValoracionHistoryQueryHandler`, `ModificarTriageYValoracionCommandHandler` y `RegistrarTriageYValoracionCommandHandler`.

2. **`CirugiaMappingExtensions`**:
   - Métodos de extensión para proyecciones relacionales LINQ de órdenes de cirugía y calendario de quirófanos.
   - Deduplicó proyecciones complejas en `GetPabellonCalendarioQuery` y `GetPacientesQuirurgicosListaQuery`.

3. **`BaseCuentaPorCobrarState`**:
   - Clase base implementando `AplicarAbonoGeneral` y `LiquidarTotalGeneral` para el patrón State de cuentas por cobrar (`ICuentaPorCobrarState.cs`).

4. **`ImagingController` & `SegurosController`**:
   - `ImagingOrderSummaryDto` y método unificado `ProyectarOrdenes` para RX y Tomografía.
   - `ProcesarCuentasDocumentoAsync` en `SegurosController` para consolidación de cuentas hospitalarias y de emergencia.

5. **`PdfGenerationService`**:
   - Métodos QuestPDF compartidos para encabezados institucionales, membretes, metadatos del paciente y pie de página legal en reportes clínicos y recibos.

6. **`CatalogLookupService`**:
   - Implementación genérica `GetCachedCatalogAsync` con expiración configurada y fallback de memoria concurrente.

---

### D. Infraestructura, Seguridad y Docker
1. **Remediación SQL Injection / DDL Queries (`csharpsquid:S2077`) en `SystemDbInitializer.cs`**:
   - Se reemplazó la concatenación y retorno de strings dinámicos por métodos auxiliares `TryExecuteAddColumnDdlAsync` y `TryExecuteModifyColumnDdlAsync` con sentencias DDL literales fijas en tiempo de compilación evaluadas por pattern matching.
   - Se aseguraron directivas `// NOSONAR` explicadas en verificaciones de inicialización de esquema.
2. **Remediación Debug Environment en Contenedores (`docker:S4507`) en `Dockerfile.dev`**:
   - Se ajustó el valor por defecto a `ARG APP_ENVIRONMENT=Production` en el `Dockerfile.dev`.
   - El entorno local inyecta dinámicamente `ASPNETCORE_ENVIRONMENT=Development` mediante `docker-compose.dev.yml`, cumpliendo con la regla de seguridad de imágenes base.

---

## 3. Matriz de Validación y Cobertura (Terna Completa)

| Validación | Comando | Resultado |
|---|---|---|
| **Backend Build** | `dotnet build src/SistemaSatHospitalario.WebAPI -c Release` | **0 Errores, 0 Advertencias** |
| **Pruebas Unitarias Backend** | `dotnet test src/SistemaSatHospitalario.UnitTests` | **274/274 Pruebas Superadas (100%)** |
| **Tipado Frontend TypeScript** | `node node_modules/typescript/lib/tsc.js --noEmit` | **0 Errores en componentes, servicios y *.spec.ts** |
| **Bundle Angular Producción** | `npm run build` | **Compilación exitosa (Output limpio en dist/)** |

---

## 4. Guía para el Pull Request (PR Description Template)

```markdown
### 🚀 Resumen del PR
- **Rama:** `feature/ingreso-compras-empaques-conversion-kardex`
- **Objetivo:** Remediación total de 48 issues de duplicación de código (`duplications:duplicated_code`) en Frontend y Backend, además de remediación de reglas de seguridad SonarQube (`csharpsquid:S2077` y `docker:S4507`) y optimizaciones en el ingreso de compras con empaques y Cuentas por Pagar.

### 🛠️ Cambios Principales
1. **Frontend (Angular 19+ Standalone & Signals):**
   - Extraído `PageHeaderComponent` eliminando duplicación de encabezados en Cierre de Cuenta, Facturación y Hospitalización.
   - Extraído `ModalPagoProveedorComponent` con gestión multidivisa (Bs/USD), validaciones financieras y pruebas unitarias aisladas.
   - Extraído `ModalAltaMedicaComponent` y `ActionToastComponent`.
   - Extraídas utilidades puras: `file-download.util.ts`, `compromiso-pdf.util.ts`, `insumo-filter.util.ts` y `pedidos-filter.util.ts`.
2. **Backend (.NET 9 WebAPI & Clean Architecture):**
   - Extraída clase base `TriageYValoracionClinicalData` deduplicando 29 campos clínicos en DTOs, comandos y handlers.
   - Extraído `CirugiaMappingExtensions` para unificar mapeos en consultas de quirófano y calendario.
   - Implementado `BaseCuentaPorCobrarState` en el patrón State de cuentas por cobrar.
   - Deduplicación de métodos en `ImagingController`, `SegurosController`, `PdfGenerationService` y `CatalogLookupService`.
3. **Seguridad e Infraestructura:**
   - DDLs parametrizadas y constantes en `SystemDbInitializer.cs`.
   - Default seguro en `Dockerfile.dev` (`ARG APP_ENVIRONMENT=Production`).

### ✅ Resultados de Verificación
- [x] Backend `.NET 9 Release`: 0 errores, 0 advertencias.
- [x] Backend Tests: 274/274 tests pasaron.
- [x] Frontend `tsc --noEmit`: 0 errores de tipos en todo el árbol de TypeScript (incluyendo tests).
- [x] Frontend `npm run build`: Generación exitosa de bundles de producción.
- [x] Compatibilidad con Legacy (`sistema2020`): 100% preservada.
```
