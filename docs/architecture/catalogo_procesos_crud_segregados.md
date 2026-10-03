# Arquitectura: Segregación de Procesos CRUD en Catálogo y Orquestación en Maestro de Servicios

**Versión:** 4.0.13  
**Fecha:** 12 de Septiembre de 2026  
**Rama:** `modificacionCatalogoMaestro`  
**Autor:** Senior Full-Stack Architect & Lead Developer (.NET 9 + Angular 19+)

---

## 1. Resumen Ejecutivo (Executive Summary)

El módulo de Maestro de Servicios (`CatalogManagementComponent`) se refactoriza para desacoplar el antiguo flujo de creación genérico compartido y dar paso a una **arquitectura de procesos clínicos segregados**. Cada tipo de servicio (`Consulta`, `Cirugía`, `Laboratorio`, `Tomografía`, `Medicamento`, `Procedimiento`, `Estancia Hospitalaria`, `Servicio Base`) cuenta con su propio ciclo CRUD independiente, orquestado desde la barra de herramientas del maestro mediante el botón desplegable interactivo **`Nuevo Ítem ▼`**. Adicionalmente, el ciclo de eliminación lógica se transforma en un **Soft Delete con Visibilidad Persistente**, garantizando que los ítems desactivados permanezcan en la grilla de administración con indicador explícito `DESACTIVADO` y con facultad inmediata de **Reactivación**, protegiendo la integridad histórica de facturación y auditoría.

---

## 2. Segregación de los 8 Procesos CRUD

Cada categoría de servicio hospitalario responde a reglas de negocio e invariantes relacionales específicos. Al invocar la creación desde el desplegable, se activa directamente el componente especializado en modo creación (`isEditing = false`, `itemId = null`):

```mermaid
graph TD
    A[Maestro de Servicios: Nuevo Ítem ▼] -->|Selección de Proceso| B{Tipo de Servicio}
    B -->|CONSULTA| C[app-edit-consulta: Honorarios Médicos N:M + Receta BOM + Sugerencias]
    B -->|CIRUGIA| D[app-edit-cirugia: Equipo Quirúrgico + Kit Quirófano BOM]
    B -->|LABORATORIO| E[app-edit-laboratorio: Bioanalista + Reactivos de Muestra BOM]
    B -->|TOMOGRAFIA| F[app-edit-tomografia: Radiólogo + Contraste y Placas BOM]
    B -->|MEDICAMENTO| G[app-edit-medicamento: Principio Activo + Kárdex Almacén BOM]
    B -->|PROCEDIMIENTO| H[app-edit-procedimiento: Honorario Tópico + Descartables BOM]
    B -->|HOSPITALARIO| I[app-edit-hospitalario: Tarifa Diaria Cama + Kit Ingreso BOM]
    B -->|SERVICIO| J[app-edit-servicio: Servicios Generales y Administrativos]
```

### Detalle de Procesos Clínicos y Operativos:
1. **Consulta Médica (`CONSULTA`)**:
   - Componente: `EditConsultaComponent`
   - Características: Honorario base USD, tarifas personalizadas por médico (`DoctorHonorarioDto`), receta de insumos de consultorio (`ServicioInsumoRecetaDto`), y servicios diagnósticos sugeridos.
2. **Cirugía / Quirófano (`CIRUGIA`)**:
   - Componente: `EditCirugiaComponent`
   - Características: Tiempos de pabellón, honorarios para cirujano principal, primer ayudante y anestesiólogo, kit de insumos quirúrgicos (suturas, compresas, descartables) con descargo unidireccional.
3. **Laboratorio Clínico (`LABORATORIO`)**:
   - Componente: `EditLaboratorioComponent`
   - Características: Honorario del bioanalista procesador, tubos de ensayo y reactivos de prueba analítica, sincronización con perfiles y catálogo legacy MySQL.
4. **Tomografía / Imágenes (`TOMOGRAFIA`)**:
   - Componente: `EditTomografiaComponent`
   - Características: Protocolos técnicos de corte, honorarios de médico radiólogo para informe, medios de contraste yodado, catéteres y placas.
5. **Medicamento / Fármaco (`MEDICAMENTO`)**:
   - Componente: `EditMedicamentoComponent`
   - Características: Principio activo, dosis y presentación, enlace estricto con el Kárdex de Almacén/Farmacia para control de existencias unidireccionales.
6. **Procedimiento Ambulatorio (`PROCEDIMIENTO`)**:
   - Componente: `EditProcedimientoComponent`
   - Características: Sala de procedimiento/emergencia, honorario de médico o técnico tratante, materiales de curación descartables.
7. **Estancia Hospitalaria (`HOSPITALARIO`)**:
   - Componente: `EditHospitalarioComponent`
   - Características: Habitación/cama (Suite, Privada, UCI), cargo diario de hospitalización, honorario médico de visita diaria, kit de admisión/lencería.
8. **Servicio General (`SERVICIO`)**:
   - Componente: `EditServicioComponent`
   - Características: Logística, traslados y servicios administrativos base.

---

## 3. Arquitectura de Soft Delete Visible y Reactivación

### Principio de No Destrucción Histórica
Las cuentas de pacientes, cierres de auditoría y facturas emitidas referencian permanentemente las claves primarias (`Guid Id`) de los servicios clínicos. Eliminar físicamente un registro causaría violaciones de integridad referencial o inconsistencias contables.

### Flujo de Estado:
1. **Desactivación (Soft Delete)**:
   - Endpoint: `DELETE api/Catalog/{id}`
   - Comando: `DeleteCatalogItemCommand`
   - Dominio: `ServicioClinico.Desactivar(usuarioId)` -> `Activo = false`, registra usuario y timestamp UTC.
   - Frontend: El ítem **no se elimina de la grilla**. Se actualiza la señal reactiva para reflejar `activo: false`.
2. **Visualización en Grilla**:
   - Filas de ítems inactivos: Renderizadas con estilo atenuado (`opacity-60`) y título tachado.
   - Badge destacado: `DESACTIVADO` en rojo (`bg-rose-500/10 border-rose-500/30 text-rose-400`).
   - Filtro de Estado en Toolbar: Selector declarativo con opciones `TODOS` (activos y desactivados), `ACTIVOS` y `DESACTIVADOS`.
3. **Reactivación**:
   - Endpoint: `PATCH api/Catalog/{id}/reactivate`
   - Comando: `ReactivateCatalogItemCommand`
   - Dominio: `ServicioClinico.Activar()` -> `Activo = true`, limpia metadatos de desactivación.
   - Frontend: Botón `Reactivar` en la columna de acciones (ícono `RotateCcw` en verde esmeralda) que restaura el ítem a activo inmediatamente.

---

## 4. Matriz de Seguridad y Segregación

- **Facturación y Admisión**: Las consultas de catálogo ejecutadas desde los módulos de cuentas de paciente y caja aplican estrictamente `IncluirInactivos = false` (`Where(s => s.Activo)`), impidiendo que personal operativo cargue servicios dados de baja.
- **Administración y Maestro de Catálogo**: La consulta administrativa invoca `api/Catalog/unified?incluirInactivos=true`, garantizando plena visibilidad de la totalidad de servicios registrados.

---

## 5. Normalización y Resiliencia de Tipos de Catálogo (v4.0.13+)

Para garantizar la interoperabilidad de extremo a extremo entre Domain DDD, EF Core, CQRS y Angular Signals, se remediaron las siguientes discrepancias funcionales:

### A. Sincronización Automática de Categorías de Dominio (`ServiceCategoryConstants`)
En `ServicioClinico`, el constructor y los comandos `CreateCatalogItemCommand` / `UpdateCatalogItemCommand` mapean automáticamente la categoría `Category` a partir del texto `TipoServicio`:
- `CONSULTA`, `CITAS`, `MEDICO` $\rightarrow$ `ServiceCategoryConstants.Consultation` (1)
- `LABORATORIO`, `LAB`, `EXAMEN`, `PERFIL` $\rightarrow$ `ServiceCategoryConstants.Laboratory` (2)
- `RX`, `RAYOSX`, `RADIOGRAFIA` $\rightarrow$ `ServiceCategoryConstants.Radiology` (3)
- `TOMOGRAFIA`, `TOMO` $\rightarrow$ `ServiceCategoryConstants.Tomography` (6)
- `MEDICAMENTO`, `INSUMO`, `FARMACIA` $\rightarrow$ `ServiceCategoryConstants.Insumo` (4)
- `EMERGENCIA`, `HOSPITALARIO`, `UCI` $\rightarrow$ `ServiceCategoryConstants.Emergency` (5)
- `PROCEDIMIENTO`, `CIRUGIA`, `SERVICIO` $\rightarrow$ `ServiceCategoryConstants.Other` (0)

Esto garantiza que las estrategias de carga (`ConsultationLoadingStrategy`, `ImagingLoadingStrategy`, `LegacyLabLoadingStrategy`) y las consultas técnicas de validación (`GetTechnicalValidationListQuery`) reconozcan inmediatamente cualquier servicio creado desde la administración.

### B. Resolución Unívoca de EditorType en Catálogo Unificado
En `GetUnifiedCatalogQueryHandler.ResolveEditorType`:
- Se incorporó soporte explícito para `PROCEDIMIENTO` (evitando su caída en fallback `SERVICIO`).
- Se segregó `RX` de `TOMOGRAFIA`, asignando `editorType: "RX"` con su estilo cyan/sky blue y preservando la precisión en los filtros de la interfaz.

### C. Enlace Dinámico de Procesos en Frontend
- El desplegable `Nuevo Ítem ▼` calcula reactivamente su catálogo de opciones (`{{ createTypeOptions.length }} PROCESOS`), incluyendo de forma nativa `Rayos X / Radiología` (`RX`).
- `app-edit-servicio` recibe `[initialTipo]="activeEditorType()"`, auto-seleccionando `tipoServicioId = 3` para estudios de Radiología con selector de informe médico y honorarios de radiólogo.

---

## 6. Resultados de Validación y Cobertura (TDD)

### Backend (xUnit & MediatR Tests)
- Suite de pruebas de tipos y resiliencia: `CatalogTypesFullValidationTests.cs` (36 pruebas).
- Total de pruebas en backend: **213/213 superadas (100% éxito)**.

### Terna Obligatoria de Verificación
1. **Compilación Backend Release:** `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` $\rightarrow$ 0 errores, 0 advertencias.
2. **Chequeo TypeScript Frontend:** `node node_modules/typescript/lib/tsc.js --noEmit` $\rightarrow$ 0 errores en todo el árbol de TypeScript (incluyendo `.spec.ts`).
3. **Compilación Producción Angular:** `npm run build` $\rightarrow$ Bundle generado exitosamente en `dist/sistema-sat-hospitalario.frontend`.

---

## 7. Resiliencia en Creación de Cirugías, Auto-Generación de Códigos y Prevención de Duplicados

### Diagnóstico de la Incidencia (`COLECISTEPTOMIA PARALOSCOPICA`)
Al intentar crear una cirugía como `COLECISTEPTOMIA PARALOSCOPICA`, se identificaron tres factores concurrentes:
1. **Colisión de Código Único en BD:** La cirugía ya se encontraba registrada previamente con el código `CIR-PARA-02` bajo la descripción `COLECISTEPTOMIA PARALOSCOPIA`. Al intentar crear un nuevo registro con el mismo código, el motor MySQL arrojaba una violación de clave única (`IX_ServiciosClinicos_Codigo`), la cual no era capturada con un mensaje amigable y resultaba en un error HTTP 500 no informativo.
2. **Obligatoriedad Estricta de Código sin Auto-Generación:** Si el usuario dejaba el campo de código en blanco creyendo que el placeholder (`CIR-APP-001`) era un valor por defecto o auto-generado, el formulario bloqueaba la acción con *"El código del ítem es obligatorio"*.
3. **Manejo No Resiliente de Precios y Errores:** En locales en español, la separación decimal con coma (`1500,00`) podía invalidarse, y el extractor de errores del frontend solo leía `err.error.message`, omitiendo `detail`, `title` y los mensajes de validación devueltos por ASP.NET Core.

### Solución Arquitectónica Implementada
1. **Auto-Generación Inteligente de Códigos (Backend & Frontend):**
   - En `CreateCatalogItemCommandHandler`: Si `Codigo` viene nulo o vacío, el backend determina automáticamente el prefijo según el tipo (`CIR`, `CONS`, `LAB`, `TOMO`, `RX`, `MED`, `PROC`, `HOSP`, `SRV`) y asigna el siguiente número secuencial libre (`CIR-0001`, `CIR-0002`, etc.) garantizando unicidad.
   - En `BaseCatalogEditComponent`: Se implementó `generateCodeCandidate()` y `autoGenerateCode()` con botón de acción en `edit-cirugia.component.html`, permitiendo generar el código con un clic o dejarlo en blanco para asignación automática al guardar.
2. **Validación Preventiva de Duplicados:**
   - Tanto `CreateCatalogItemCommandHandler` como `UpdateCatalogItemCommandHandler` verifican la existencia previa del código en base de datos antes de persistir, lanzando `InvalidOperationException` con mensaje claro: *"Ya existe un servicio clínico con el código '...'."*.
   - `CatalogController` captura `InvalidOperationException` y responde limpiamente con HTTP 400 Bad Request (`{ message: "..." }`).
3. **Sanitización Decimal y Extracción de Errores Exhaustiva:**
   - Se integró `parseNumeric` en `BaseCatalogEditComponent` para admitir indistintamente punto y coma.
   - `extractErrorMessage` ahora inspecciona `message`, `Message`, `detail`, `title` y la colección de `errors`, desplegando el motivo exacto de rechazo en el banner contextual del modal.
4. **Normalización del Registro Existente:**
   - Se actualizó el registro existente `Id = 25619689-0693-4e4b-ad65-3189164644b8` a `COLECISTECTOMÍA LAPAROSCÓPICA (COLECISTEPTOMIA PARALOSCOPICA)` con código `CIR-PARA-02`, permitiendo su búsqueda inmediata tanto por la terminología médica correcta como por la variante solicitada.

---

## 8. Remediación de Calidad y Seguridad SonarCloud (PR #80)

### Problemas Detectados por SonarCloud
1. **`Math.random()` como Generador Pseudoaleatorio (`typescript:S2245` - Security):** En `base-catalog-edit.component.ts` (L269), el uso de `Math.random()` fue catalogado como riesgo de seguridad criptográfica.
2. **Complejidad Cognitiva Elevada (36 > 15) y Ternarios Anidados (`typescript:S3776` & Clean Code - Maintainability):** En `generateCodeCandidate` (L260-L268), se identificaron 7 ternarios encadenados consecutivamente, elevando la complejidad cognitiva a 36.
3. **Complejidad Cognitiva en Extracción de Errores (17 > 15):** En `extractErrorMessage` (L328), las evaluaciones anidadas de diccionarios de errores de ASP.NET Core superaban el límite de 15 permitido por SonarCloud.
4. **Tipos de Unión Redundantes con `any` (`typescript:S4335` - Maintainability):** En `catalog.service.ts` (L51, L71), las firmas `item: Partial<CatalogItem> | any` fueron catalogadas como redundantes dado que `any` anula cualquier otro tipo en una unión.

### Soluciones Implementadas
1. **Generación Criptográficamente Segura (CSPRNG):**
   - Se reemplazó `Math.random()` por `crypto.getRandomValues(new Uint32Array(1))` con fallback a timestamp, garantizando aleatoriedad sin vulnerabilidades criptográficas.
2. **Mapeo O(1) con `PREFIX_MAP`:**
   - Se eliminaron todos los ternarios anidados mediante un diccionario tipado indexado por `CATALOG_EDITOR_TYPES`. La complejidad cognitiva se redujo de 36 a 3.
3. **Descomposición Modular de Extracción de Errores:**
   - Se extrajeron métodos auxiliares específicos: `extractFromValidationErrors` (complejidad 6) y `extractFromErrorBody` (complejidad 5), reduciendo la complejidad cognitiva de `extractErrorMessage` a 9 (bien por debajo del umbral de 15).
4. **Tipado Estricto en `CatalogService`:**
   - Se eliminó el `| any` redundante en `createItem` y `updateItem`, dejando la firma limpia y fuertemente tipada como `item: Partial<CatalogItem>`.
5. **Cobertura de Pruebas Unitarias (TDD):**
   - Se incorporó la suite `base-catalog-edit.component.spec.ts` validando la generación por prefijos, rango numérico del sufijo y extracción resiliente de errores ante 7 escenarios de respuesta HTTP.



