# Remediación: Creación de Kits en Catálogo, BOM de Insumos y Resiliencia Contextual

## 1. Contexto y Diagnóstico del Incidente

Al intentar crear un producto tipo Kit/Medicamento en el Catálogo de Servicios (`/catalog`) en producción desde un dispositivo táctil (tablet), con 4 insumos asociados en la receta BOM (`JABON DE BAÑO`, `PAPEL HIGIENICO`, `CEPILLO DE DIENTES`, `CREMA DENTAL`), la acción fallaba silenciosamente sin generar registros de error en pantalla para el usuario ni permitir la persistencia en base de datos.

Tras la reproducción y análisis integral en el entorno de desarrollo y pruebas directas contra MySQL, se aislaron cuatro fallas estructurales encadenadas:

### Causa Raíz 1: Ausencia de `DEFAULT 1` en la columna `Activo` de `ServiciosClinicos` (MySQL Error 1364)
- **Diagnóstico:** En la tabla MySQL `ServiciosClinicos`, la columna `Activo` estaba definida como `tinyint(1) NOT NULL` sin una cláusula `DEFAULT`.
- **Mecanismo del fallo:** En Entity Framework Core (`SatHospitalarioDbContext.cs`), la propiedad estaba configurada con `.HasDefaultValue(true)`. Al crear una entidad con `Activo = true`, EF Core asume que la base de datos se encargará de proveer el valor por defecto y omite la columna en la instrucción SQL `INSERT`. MySQL, al estar configurado con `STRICT_TRANS_TABLES`, rechazó la inserción con la excepción:
  `MySqlConnector.MySqlException: Field 'Activo' doesn't have a default value`.

### Causa Raíz 2: Parseo Frágil de Unidades de Medida en Recetas Insumo (Violación de FK)
- **Diagnóstico:** En `CatalogController.cs`, `InventoryController.cs`, `CreateCatalogItemCommand.cs` y `UpdateCatalogItemCommand.cs`, la unidad de consumo se parseaba mediante:
  `Enum.TryParse<UnidadMedidaEnum>(r.UnidadMedidaConsumo, true, out var uomEnum)`.
- **Mecanismo del fallo:** Valores textuales como `"Unidad"`, `"UND"`, `"Kilogramo"`, `"Gramo"`, `"Litro"`, `"Mililitro"` o `"CC"` fallaban al parsearse contra los identificadores canónicos en mayúsculas de C# (`UNIDAD`, `KG`, `G`, etc.), asignando el valor `0`. Dado que `ServicioInsumoReceta.UnidadMedidaConsumoId` tiene una restricción de clave foránea estricta contra `UnidadesMedida(Id)` (cuyos IDs válidos van de 1 a 7), persistir `0` provocaba:
  `MySqlConnector.MySqlException: Cannot add or update a child row: a foreign key constraint fails (FK_ServiciosInsumoRecetas_UnidadesMedida_UnidadMedidaConsumoId)`.

### Causa Raíz 3: Desconexión entre Catálogo y BOM en Frontend (Falta de Atomicidad)
- **Diagnóstico:** El backend ya contaba con soporte en `CreateCatalogItemCommand` y `UpdateCatalogItemCommand` para recibir `RecetaInsumos`, pero en el frontend `CatalogService.createItem()` y `updateItem()` omitían por completo esta propiedad.
- **Mecanismo del fallo:** La UI intentaba guardar primero el servicio y luego disparar llamadas HTTP separadas a `POST /api/inventory/recetas`. Además, `InventoryController.CreateReceta` no era idempotente y generaba violación de clave única si se intentaba sincronizar una receta existente.

### Causa Raíz 4: Silenciamiento de Errores y Ausencia de Feedback Contextual (Regla 16 de `AGENTS.md`)
- **Diagnóstico:** En `BaseCatalogEditComponent.save()`, el callback de error HTTP ejecutaba únicamente `console.error(...)` y restauraba `isSaving.set(false)`.
- **Mecanismo del fallo:** En dispositivos móviles/tablets sin consola de desarrollador abierta, el usuario no recibía ninguna indicación visual de por qué la acción no se completaba. Asimismo, el botón de guardado se deshabilitaba de forma opaca ante campos inválidos sin indicar cuál campo requería atención.

---

## 2. Solución Arquitectónica Implementada

### A. Persistencia de Defaults en MySQL (`SystemDbInitializer.cs`)
Se incorporó la remediación DDL automática para asegurar que tanto en desarrollo como en producción la columna tenga su valor predeterminado a nivel de motor relacional:
```sql
ALTER TABLE ServiciosClinicos 
  MODIFY COLUMN Activo tinyint(1) NOT NULL DEFAULT 1, 
  MODIFY COLUMN Category int NOT NULL DEFAULT 0;
```

### B. Normalización Resiliente de Unidades de Medida (`UnidadMedidaConstants.cs`)
Se creó el método de dominio `UnidadMedidaConstants.ParseToEnum(string? input)` con soporte exhaustivo de sinónimos y tolerancia a mayúsculas/minúsculas:
- `"UND"`, `"UNIDAD"`, `"PZA"`, `"PIEZA"`, `"UNIDADES"` $\rightarrow$ `UnidadMedidaEnum.UNIDAD` (ID 1)
- `"KG"`, `"KILOGRAMO"`, `"KILOGRAMOS"` $\rightarrow$ `UnidadMedidaEnum.KG` (ID 2)
- `"G"`, `"GR"`, `"GRAMO"`, `"GRAMOS"` $\rightarrow$ `UnidadMedidaEnum.G` (ID 3)
- `"MG"`, `"MILIGRAMO"`, `"MILIGRAMOS"` $\rightarrow$ `UnidadMedidaEnum.MG` (ID 4)
- `"L"`, `"LT"`, `"LITRO"`, `"LITROS"` $\rightarrow$ `UnidadMedidaEnum.L` (ID 5)
- `"ML"`, `"CC"`, `"MILILITRO"`, `"MILILITROS"` $\rightarrow$ `UnidadMedidaEnum.ML` (ID 6)
- `"DG"` $\rightarrow$ `UnidadMedidaEnum.DG` (ID 7)
- **Fallback seguro:** Ante cadenas nulas o desconocidas, asigna por defecto `UnidadMedidaEnum.UNIDAD` (ID 1), impidiendo que se genere una violación de clave foránea.

### C. Persistencia Atómica Transaccional de BOM (`CreateCatalogItemCommand.cs` y `UpdateCatalogItemCommand.cs`)
- Al crear o actualizar un ítem del catálogo, las líneas de la receta (`RecetaInsumos`) se persisten dentro de la misma transacción de MediatR junto con el `ServicioClinico`.
- En `InventoryController.CreateReceta`, la operación se convirtió en **idempotente**: si ya existe una receta para el par `(ServicioClinicoId, InsumoId)`, se actualiza la cantidad y unidad en lugar de lanzar una excepción de clave duplicada.

### D. Enlace de Extremo a Extremo en Frontend (`catalog.service.ts` y `catalog-edit.models.ts`)
- En `formatAndSanitizeCatalogItem`, las líneas `bomLines` se formatean directamente al contrato `recetaInsumos`:
  ```typescript
  recetaInsumos: (raw.bomLines || []).map((b: any) => ({
    insumoId: b.insumoId,
    cantidad: Math.max(0.01, Number(b.cantidad) || 1),
    unidadMedidaConsumo: (b.unidadMedida || 'UNIDAD').trim()
  }))
  ```
- En `CatalogService.createItem()` y `updateItem()`, el payload incluye `recetaInsumos`, garantizando el envío atómico al WebAPI.

### E. Feedback Contextual Neón Dentro del Modal (`BaseCatalogEditComponent` y Templates)
Cumpliendo estrictamente con la **Regla 16** de `AGENTS.md`:
1. Se añadieron las señales reactivas `errorMessage = signal<string | null>(null)` y `successMessage = signal<string | null>(null)`.
2. Validaciones locales previas al guardado con mensajes claros en Español Latinoamericano:
   - "El nombre o descripción es obligatorio."
   - "El código del ítem es obligatorio."
   - "El precio base en USD debe ser mayor a 0.00."
3. Captura y extracción de errores de la API (`HTTP 400/500`) renderizados en un banner estilizado con `bg-rose-500/10 border-rose-500/30 text-rose-300` e icono `AlertCircle`, garantizando visibilidad inmediata al operador sin depender de la consola.
4. El botón de guardado permanece habilitado (deshabilitado únicamente durante `isSaving()`), permitiendo que el usuario haga clic y reciba feedback explicativo inmediato si algún campo está incompleto.

---

## 3. Matriz de Validación y Pruebas Unitarias

### Backend (xUnit & Direct DB Tests)
- **`KitCatalogoCreationTests.cs`**:
  - `DiagnosticarEstructura_ServiciosClinicos_Y_Recetas`: Valida que `Activo` admita valores por defecto en MySQL.
  - `CrearKitEnCatalogoConRecetaInsumos_DeberiaPersistirServicioYRecetaCorrectamente`: Valida la persistencia atómica de un kit con 4 insumos BOM.
  - `InventoryController_CreateReceta_ConDiferentesUnidades_DeberiaGuardarCorrectamente`: Valida el parseo resiliente de unidades y la idempotencia.
- **Total de pruebas en la suite**: **176/176 superadas (100% éxito)**.

### Terna Obligatoria de Verificación
1. **Compilación Backend Release:** `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` $\rightarrow$ 0 errores, 0 advertencias.
2. **Chequeo TypeScript Frontend:** `node node_modules/typescript/lib/tsc.js --noEmit` $\rightarrow$ 0 errores en todo el árbol de TypeScript (incluyendo `.spec.ts`).
3. **Compilación de Producción Angular:** `npm run build` $\rightarrow$ Bundle generado exitosamente en `dist/sistema-sat-hospitalario.frontend`.
