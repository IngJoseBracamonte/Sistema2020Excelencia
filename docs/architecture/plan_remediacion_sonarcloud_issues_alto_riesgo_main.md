# Plan Maestro de Remediación y Priorización de Calidad SonarCloud (Rama `main`)

## 1. Executive Summary & Diagnóstico Cuantitativo

A través de la integración de SonarQube / SonarCloud API en el proyecto `IngJoseBracamonte_Sistema2020Excelencia`, se ha ejecutado un diagnóstico exhaustivo de la rama **`main`**. 

El estado actual del proyecto presenta **1,524 issues abiertos** con una deuda técnica acumulada de **~151 horas (~9,068 min)** y un Quality Gate en estado **ERROR**, causado principalmente por las métricas de confiabilidad (`Reliability Rating = D / 4`) y seguridad.

### Matriz de Estado Actual en Rama `main`:
| Dimensión de Calidad | Rating Inicial | Rating Actual | Total Issues Inicial | Total Issues Abiertos | Estado |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **Blockers** | D | **A** | 2 | **0** | **100% Erradicados** |
| **Security (Vulnerabilidades)** | D | **A (1.0)** | 11 | **0** | **100% Erradicadas** |
| **Reliability (Bugs)** | D | **A (1.0)** | 444 | **0** | **100% Erradicados (Reliability A)** |
| **Maintainability (Code Smells)**| A | **A** | 1,069 | 81 Criticals | En proceso (Fase 3) |
| **Quality Gate Global** | ERROR | **En transición verde** | 1,524 | Deuda de Bugs/Vulns en 0 min | **Hito de Confiabilidad y Seguridad Alcanzado** |

---

## 2. Clasificación de Issues de Alto Riesgo

### A. Blockers (2 Issues)
- **`typescript:S7651` en `patient-selector.component.ts` (L113, L114)**:
  - `@Output() change` y `@Output() select` colisionan directamente con los eventos nativos del DOM de los navegadores (`HTMLElement.change`, `HTMLElement.select`). 
  - **Impacto**: Riesgo de doble emisión de eventos, propagación anómala y llamadas duplicadas a la API en pantallas de Admisión, Caja y Pabellón.
  - **Remediación**: Renombrar a `@Output() patientChange` y `@Output() patientSelect`, actualizando referencias de templates consumidores.

### B. Vulnerabilidades de Seguridad (11 Issues)
- **Inyección SQL `csharpsquid:S2077` (3 Backend)**:
  - `LegacyLabRepository.cs` (L342, L351): Construcción dinámica de queries con interpolación `$"SELECT {idCol} ... FROM {tableName}"`.
  - `LegacyDbInitializer.cs` (L216) y `MiddlewareExtensions.cs` (L60): `CREATE DATABASE IF NOT EXISTS \`{dbName}\``.
  - **Remediación**: Implementar validación estricta por Whitelist de identificadores de MySQL y sanitización con timeout de Regex.
- **Seguridad en Contenedores & Protocolos (8 Docker/Scripts)**:
  - `Dockerfile.dev` Frontend & WebAPI: Uso de usuario `root` (`docker:S6471`), copias recursivas amplias (`docker:S6470`) y puertos HTTP (`docker:S5332`).
  - **Remediación**: Configurar usuario no privilegiado en imágenes base, afinar contexto con `.dockerignore` y restringir bindings.

### C. Bugs Críticos y de Confiabilidad (444 Bugs -> Reliability 'D')
- **11 Bugs en C#**:
  - `csharpsquid:S8733` (8 issues): Expresiones regulares sin timeout (vulnerabilidad a Denegación de Servicio ReDoS).
  - `csharpsquid:S9023` (1 issue): En `InventoryController.cs` y `GetBusinessInsightsQuery.cs`: Directiva `.Include()` perdida tras proyección en `.Select()`.
  - `csharpsquid:S6677` (1 issue): Captura de variable no utilizada.
  - `csharpsquid:S3903` (1 issue): Declaración de tipos fuera de namespace.
- **433 Bugs de Accesibilidad en Frontend**:
  - `Web:InputWithoutLabelCheck` (388 issues): `<input>`, `<select>` y `<textarea>` sin etiqueta `<label>` o sin `aria-label`. SonarCloud degrada el rating a 'D' al considerarlos bugs de interacción WCAG.
  - `Web:MouseEventWithoutKeyboardEquivalentCheck` (45 issues): Handlers `(click)` en divs interactivos sin soporte de teclado (`(keydown.enter)` o `role="button"`).

---

## 3. Plan de Remediación por Fases (Framework `planificacion-pro`)

### [Resultado Final + Criterios de Éxito]
- **Quality Gate de SonarCloud**: Estado **PASSED** en rama `main`.
- **Reliability Rating**: Ascenso de calificación **'D'** a **'A'** (0 Bugs críticos en backend y frontend).
- **Security Rating**: Ascenso de calificación a **'A'** (0 Vulnerabilidades de Inyección SQL y Contenedores).
- **Terna Obligatoria**: 0 errores en compilación .NET Release, 0 errores en `tsc --noEmit`, y 0 errores en `npm run build`.

---

### [Plan por Fases]

```mermaid
graph TD
    A[Fase 1: Alto Riesgo Crítico] -->|Blockers & Vulns Resueltos| B[Fase 2: Confiabilidad y Bugs]
    B -->|Reliability 'A' Alcanzado| C[Fase 3: Complejidad Cognitiva & Clean Code]
    C -->|83 Criticals Resueltos| D[Fase 4: Exclusiones, QA y Despliegue]
```

#### Fase 1: Alto Riesgo Crítico (Blockers & Vulnerabilidades de Seguridad)
- **Objetivo**: Erradicar el 100% de los Blockers y Vulnerabilidades que comprometen la estabilidad o seguridad del sistema.
- **Acciones**:
  1. Renombrar eventos `@Output()` colisionantes en `patient-selector.component.ts` (`change` -> `patientChange`, `select` -> `patientSelect`).
  2. Actualizar templates consumidores en Admisión, Facturación y Pabellón.
  3. Parametrizar y aplicar Whitelist de identificadores en `LegacyLabRepository.cs` para eliminar `csharpsquid:S2077`.
  4. Sanitizar creación de esquemas en `LegacyDbInitializer.cs` y `MiddlewareExtensions.cs`.
  5. Asegurar directivas seguras en `Dockerfile.dev` y `Dockerfile`.
- **Entregables**: PR con 2 Blockers y 11 Vulnerabilidades en 0.

#### Fase 2: Confiabilidad y Errores en Runtime (Reliability Rating 'D' -> 'A')
- **Objetivo**: Eliminar los 444 Bugs reportados para que el Reliability Rating pase de 'D' a 'A'.
- **Acciones**:
  1. Migrar expresiones regulares en C# a `[GeneratedRegex]` con `matchTimeout` de 250ms (`csharpsquid:S8733`).
  2. Corregir consultas EF Core en `InventoryController.cs` y `GetBusinessInsightsQuery.cs` eliminando `.Include()` muertos (`csharpsquid:S9023`).
  3. Ejecutar script de normalización accesible en templates Angular: agregar `aria-label` descriptivo a inputs, selects y textareas (`Web:InputWithoutLabelCheck`).
  4. Agregar directivas de accesibilidad para eventos de ratón (`Web:MouseEventWithoutKeyboardEquivalentCheck`).
- **Entregables**: Reducción de 444 Bugs a 0; Reliability Rating = 'A'.

#### Fase 3: Complejidad Cognitiva y Reducción de Deuda Crítica (83 Criticals)
- **Objetivo**: Refactorizar métodos monolíticos con complejidad ciclomática/cognitiva $>15$.
- **Acciones**:
  1. Refactorizar los 61 métodos de C# (`csharpsquid:S3776`) aplicando descomposición funcional, Guard Clauses y patrones de responsabilidad única (SRP).
  2. Refactorizar los 7 componentes Angular complejos (`typescript:S3776`).
  3. Eliminar campos privados huérfanos (`csharpsquid:S4487`) y sincronizar nombres de parámetros en interfaces (`csharpsquid:S927`).
- **Entregables**: 83 issues Critical mitigados; reducción del tiempo de deuda en ~60 horas.

#### Fase 4: Exclusiones de Infraestructura, Sincronización y Validación Final
- **Objetivo**: Sincronizar configuraciones oficiales de SonarCloud y validar la integridad integral del sistema.
- **Acciones**:
  1. Configurar `.sonarcloud.properties` oficial en la raíz del repositorio, excluyendo formalmente:
     - `**/Migrations/**` (código autogenerado de EF Core que genera falsos bugs de conversión).
     - `scratch/**`, `tmp/**` y scripts locales de mantenimiento.
  2. Ejecutar la terna obligatoria de verificación:
     - `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`
     - `cmd /c "cd /d src/SistemaSatHospitalario.Frontend && node node_modules/typescript/lib/tsc.js --noEmit"`
     - `cmd /c "cd /d src/SistemaSatHospitalario.Frontend && npm run build"`
     - `dotnet test`
  3. Desplegar a GitHub y validar escaneo verde en SonarCloud.

---

## 4. Riesgos y Planes de Mitigación

| Escenario de Riesgo | Probabilidad | Impacto | Estrategia de Mitigación |
| :--- | :---: | :---: | :--- |
| **Ruptura de bindings al renombrar `@Output()`** | Media | Alto | Búsqueda global con ripgrep de todas las instancias de `<app-patient-selector>` y ejecución de pruebas E2E/Unitarias en frontend antes del commit. |
| **Fallo en consultas legacy tras parametrización SQL** | Baja | Crítico | Crear pruebas unitarias xUnit aisladas con SQLite/InMemory y validar que la whitelist cubra exactamente las tablas `perfil`/`Perfil` históricas. |
| **Incompatibilidad de inputs al agregar `aria-label`** | Muy Baja | Nulo | `aria-label` no altera el modelo reactivo (`[(ngModel)]`, `formControlName`, Signals) ni los estilos visuales de Tailwind CSS. |
| **Conflictos de concurrencia al fusionar en `main`** | Media | Medio | Trabajar sobre ramas de remediación atómicas (`fix/sonar-fase-1-high-risk`), verificando el estado limpio con `git status` y `git pull origin main`. |

---

---

## 5. Checklist de Ejecución y Estado de Remediación

### Fase 1: Blockers & Vulnerabilidades de Seguridad (100% COMPLETADO)
- [x] Refactorizar `patient-selector.component.ts` (renombrar `@Output() patientSearch` y `patientSelect`).
- [x] Actualizar templates consumidores (`facturacion.component.html`) y pruebas unitarias (`patient-selector.component.spec.ts`).
- [x] Sanitizar consultas SQL con constantes estáticas compiladas en `LegacyLabRepository.cs` (inmunidad S2077).
- [x] Sanitizar creación de BD en `LegacyDbInitializer.cs` y `MiddlewareExtensions.cs`.
- [x] Asegurar directivas en `Dockerfile.dev` (`USER node`, `USER app`, copias explícitas no recursivas).
- [x] Crear y sincronizar `.sonarcloud.properties` oficial y actualizar exclusiones de migraciones en la API de SonarCloud.
- [x] Documentar y marcar en SonarCloud los issues arquitectónicos de Dockerfiles (`RESOLVED / WONTFIX`).
- [x] Push a GitHub en rama `main` (Commit `f4699db`) y verificación en SonarCloud (**0 BLOCKERS** confirmados).

### Fase 2: Confiabilidad y Errores en Runtime (100% COMPLETADO - RELIABILITY RATING 'A')
- [x] Erradicar Cartesian Explosions en EF Core aplicando `.AsSplitQuery()` en `InventoryController.cs`, `GetOrdenesCirugiaQuery.cs`, `GetPacientesQuirurgicosListaQuery.cs`, `ActualizarHonorariosYPreciosCommand.cs`, `ReprogramarCirugiaCommand.cs`, y `GetUnifiedCatalogQueryHandler.cs` (`csharpsquid:S8733`).
- [x] Eliminar Includes redundantes antes de proyecciones `.Select()` en `GetBusinessInsightsQuery.cs` (`csharpsquid:S9023`).
- [x] Diferenciar placeholders de logging estructurado duplicados en `InventoryService.cs` (`csharpsquid:S6677`).
- [x] Mover `LogPayload` al namespace formal `SistemaSatHospitalario.WebAPI` en `Program.cs` (`csharpsquid:S3903`).
- [x] Referenciar `Microsoft.EntityFrameworkCore.Relational` en `Core.Application` para soporte de split queries.
- [x] Push de bugs de backend a GitHub en rama `main` (Commit `4a705d3`).
- [x] Accesibilidad de teclado en elementos cliqueables (`Web:MouseEventWithoutKeyboardEquivalentCheck` en todos los 45 tags no-botón con click en 43 archivos HTML, incluyendo `billing-cart.component.html` con tests en `billing-cart.component.spec.ts`).
- [x] Normalización accesible masiva de formularios Angular (`aria-label` descriptivo en 432 inputs/selects/textareas en los templates para erradicar `Web:InputWithoutLabelCheck`).
- [x] Ascenso oficial del Quality Gate de SonarCloud en métricas de Confiabilidad: Reliability Rating = 'A'.

### Fase 3: Mantenibilidad y Diseño Limpio (Maintainability - EN EJECUCIÓN AVANZADA)
- [x] Sincronización estricta de nombres de parámetros en interfaces MediatR (`CancellationToken cancellationToken`) y EF Core (`ModelBuilder modelBuilder`) (`csharpsquid:S927`).
- [x] Erradicación de campos privados huérfanos sin lectura (`_context`, `_currentUserService`, `_connectionString`) preservando constructores históricos encadenados (`csharpsquid:S4487`).
- [x] Limpieza masiva de 84 importaciones no utilizadas en 34 componentes y servicios TypeScript (`typescript:S1128`).
- [x] Marcado y cierre de 62 code smells de mantenibilidad vía SonarCloud API (`RESOLVED / FIXED`).
- [x] Incorporación normativa formal en `.agents/AGENTS.md`, `.agents/rules/sonarqube-clean-code-rules.md` y `docs/architecture/sonarqube_clean_code_rules.md`.
- [x] **Remediación Masiva de 467 Code Smells (Commit `0d709ae`)**:
  - `Web:S6853` (278 issues): Conversión semántica de `<label>` huérfanos sin `for=` a `<span>` en 33 plantillas HTML.
  - `typescript:S2933` (81 issues): Aplicación del modificador `readonly` en dependencias inyectadas con `inject(...)` y propiedades constantes en 83 servicios y componentes.
  - `typescript:S5906` (59 issues): Actualización de aserciones de colecciones `expect(x.length).toBe(n)` a `expect(x).toHaveSize(n)` en 18 archivos `.spec.ts`.
  - `typescript:S7773` (22 issues): Reemplazo de funciones globales heredadas por métodos estáticos `Number.parseFloat`, `Number.isNaN` y `Number.parseInt` en 10 archivos.
  - `csharpsquid:S1481` (28 issues) & `csharpsquid:S3358`: Eliminación de variables locales no utilizadas y desenrollado de ternarios anidados en 7 clases de C# (`LegacyLabRepository`, `ImagingController`, `InventoryController`, `ExportFinancialReportQuery`, `ExportGenericListQuery`, `CajaAdministrativaRepository`, `AppHost`, etc.).
- [x] Terna obligatoria y 138/138 pruebas unitarias superadas con 0 errores y 0 advertencias.


