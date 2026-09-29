# Remediación Integral de Duplicación de Código SonarQube / Clean Architecture

## 1. Executive Summary
Se ha ejecutado la remediación sistemática de deuda técnica crítica por duplicación de código reportada por SonarQube/SonarCloud en el **Sistema Sat Hospitalario**. Las refactorizaciones abarcan tanto la capa de presentación Angular 19+ (componentes de edición del catálogo) como la capa de aplicación y servicios en .NET 9 WebAPI, reduciendo las tasas de duplicación superiores al 85% a 0% mediante herencia compositiva, clases base especializadas y helpers estáticos puros, preservando al 100% la compatibilidad hacia atrás y los contratos de API existentes.

---

## 2. Diagnóstico de Puntos Críticos y Solución Aplicada

### A. Modales de Edición del Catálogo Clínico (Frontend Angular)
* **Diagnóstico Inicial:** Los componentes `EditLaboratorioComponent`, `EditMedicamentoComponent`, `EditHospitalarioComponent`, `EditCirugiaComponent`, `EditProcedimientoComponent`, `EditTomografiaComponent`, `EditConsultaComponent` y `EditServicioComponent` presentaban entre 86% y 72% de duplicación de líneas.
* **Causa Raíz:** Cada componente duplicaba en su cuerpo:
  - 15 Signals delegados de los handlers BOM, Honorarios Médicos y Sugerencias.
  - 12 métodos de acción sobre BOM, honorarios y sugerencias (`addInsumoToBOM`, `updateBOMCantidad`, `removeBOMLine`, `onInsumoBlur`, etc.).
  - El ciclo de vida de persistencia y vinculación de recetas (`populateForm`, `save`, `saveRecipeAndFinish`, `loadItem`, `resetForm`).
* **Solución Arquitectónica:**
  - Se elevó la lógica completa a [`BaseCatalogEditComponent`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admin/catalog/components/base-catalog-edit.component.ts), parametrizada con la propiedad abstracta `catalogType: CatalogEditorType` y el hook `getItemPayload()`.
  - Cada componente hijo pasó de ~225 líneas a ~25-30 líneas declarativas, manteniendo intactos sus selectores HTML, plantillas y contratos de testing.

### B. Comandos de Admisión y Triage (Backend .NET 9)
* **Diagnóstico Inicial:** `RegistrarTriageYValoracionCommand.cs` (76% duplicado) y `ModificarTriageYValoracionCommand.cs` (74.5% duplicado).
* **Causa Raíz:** Ambos comandos duplicaban 29 propiedades idénticas de constantes vitales, valoración física de Glasgow, vías aéreas, pupilas y antecedentes.
* **Solución Arquitectónica:**
  - Se extrajo [`TriageYValoracionBaseCommand`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/Commands/Admision/TriageYValoracionBaseCommand.cs) heredando de `IRequest<TriageYValoracionDto>`.
  - `RegistrarTriageYValoracionCommand` y `ModificarTriageYValoracionCommand` heredan de la base, encapsulando únicamente sus identificadores transaccionales (`CuentaServicioId` y `TriageId`/`ValoracionId` respectivamente).

### C. Servicios de Integración y Ordenamiento de Imágenes
* **Diagnóstico Inicial:** `OrdenExternaService.cs` (67.8% duplicado).
* **Causa Raíz:** Los métodos `EnviarOrdenRXAsync` y `EnviarOrdenTomoAsync` repetían la lógica de consulta de órdenes existentes, upsert, guardado en base de datos, búsqueda de cédula y broadcast SignalR a `DashboardHub`.
* **Solución Arquitectónica:**
  - Se encapsuló la rutina en el método privado común `RegistrarYNotificarOrdenImagenAsync`, haciendo que tanto RX como TOMO deleguen de forma pura con su identificador de tipo.

### D. Controladores de Ajustes y Global Settings
* **Diagnóstico Inicial:** `GlobalSettingsController.cs` (41.9% duplicado) y `AdmisionSettingsController.cs` (35.2% duplicado).
* **Solución Arquitectónica:**
  - `GlobalSettingsController` hereda directamente de `AdmisionSettingsController`, sirviendo la ruta `/api/global-settings` sin duplicación de código en endpoints de configuración, usuarios, roles y tasas de cambio.

### E. Desglose y Liquidación de Caja Diaria
* **Diagnóstico Inicial:** `ForzarCierreCajaCommand.cs` (18.3%) y `CerrarCajaCommand.cs` (13.2%).
* **Solución Arquitectónica:**
  - Se implementó [`CajaCalculationHelper`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/Common/Helpers/CajaCalculationHelper.cs) centralizando el emparejamiento de métodos de cobro vs. métodos de vuelto y el cómputo de importes netos en moneda original y base USD.

---

## 3. Cobertura de Pruebas y Validación TDD

Se incorporaron nuevas pruebas unitarias:
1. `CajaCalculationHelperTests.cs`: Verificación determinística del cálculo de ingresos, vueltos y montos netos esperados por método.
2. `TriageCommandsTests.cs`: Validación de herencia, flags por defecto y atomicidad de propiedades.
3. Cobertura total de pruebas unitarias backend: **160/160 superadas**.

---

## 4. Terna de Verificación Obligatoria
1. **Compilación Backend Release:** `dotnet build ... -c Release` -> **0 Advertencias, 0 Errores**.
2. **Tipado Estricto Frontend:** `tsc --noEmit` -> **0 Errores**.
3. **Bundle de Producción:** `npm run build` -> **Generación exitosa en 23.4s**.
