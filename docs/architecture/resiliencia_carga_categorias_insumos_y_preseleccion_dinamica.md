# Resiliencia en Carga de Categorías de Insumos y Preselección Dinámica

## 1. Contexto y Problema Detectado
En el módulo de Inventario (`app-catalogo`), el formulario **Nuevo Insumo / Medicamento** y la sección **Modificar Nombres de Categorías** presentaban un comportamiento donde las categorías no cargaban, dejando el control `<select>` y la lista colapsable completamente vacíos.

### Causas de Raíz Identificadas
1. **Falta de Siembra Programática en Inicializador**: Aunque las 6 categorías base canónicas (`Medicamento`, `Descartable`, `Material Médico`, `Reactivo`, `Material Quirúrgico`, `Otro`) estaban declaradas en el `ModelBuilder` vía `HasData()`, `SystemDbInitializer.cs` no disponía de un método de siembra en tiempo de ejecución. En bases de datos existentes o donde se omitió la re-ejecución de migraciones, la tabla `CategoriasInsumo` permanecía vacía.
2. **Caché en Memoria Vacío (Cache Poisoning / Stale Empty Cache)**: `CatalogLookupService` ejecutaba una consulta inicial contra `CategoriasInsumo`, obtenía una colección vacía (`[]`) y la almacenaba en `IMemoryCache` bajo la clave `"CATALOG_CATEGORIAS_INSUMO"`, propagando el estado vacío a todas las subsecuentes solicitudes.
3. **Falta de Invalidación de Caché en CRUD**: `InventoryController` permitía crear, actualizar y eliminar categorías, pero no invalidaba la clave `"CATALOG_CATEGORIAS_INSUMO"` en `ICatalogLookupService`.
4. **Violación de Regla 12 en Frontend (Preselección Estática)**: `insumoForm` en `catalogo.component.ts` se inicializaba con valores predeterminados no vinculados a la respuesta de la base de datos, impidiendo la reactividad y la preselección dinámica exigida por la arquitectura DB-Driven.

---

## 2. Solución Arquitectónica

### Backend (.NET 9 WebAPI + Clean Architecture)
1. **`SystemDbInitializer.cs`**:
   - Se implementó `SeedCategoriasInsumoAsync()`, verificando la existencia de las categorías base en la base de datos MySQL.
   - Si no existen o faltan categorías base canónicas (`SeedConstants.CategoriaId_...`), se insertan automáticamente de manera idempotente.
2. **`CatalogLookupService.cs`**:
   - `GetCategoriasInsumoAsync()` valida si la lista consultada está vacía. En tal escenario:
     - Invoca `AsegurarCategoriasBaseAsync()` para persistir las categorías canónicas.
     - Si la re-consulta en base de datos no devuelve registros (p. ej. por contextos de solo lectura o transacciones en curso), provee un fallback defensivo in-memory con los DTOs de las 6 categorías base.
3. **`InventoryController.cs`**:
   - Se inyectó `ICatalogLookupService`.
   - El endpoint `GetCategorias` ejecuta siembra automática si la tabla se encuentra vacía.
   - Los endpoints `CreateCategoria`, `UpdateCategoria` y `DeleteCategoria` ejecutan `_catalogLookup.Invalidate("CATALOG_CATEGORIAS_INSUMO")`, garantizando sincronización inmediata en caliente.

### Frontend (Angular 19+ Signals) — v2: Alineación DB-Driven Completa (Regla 12)
1. **`inventory.model.ts`**:
   - Las interfaces `Insumo`, `CreateInsumo` y `UpdateInsumo` incluyen `categoriaInsumoId?: string` (GUID), permitiendo la vinculación relacional estricta por FK.
   - El campo `categoria?: string` se conserva exclusivamente para visualización (readonly), nunca para mutaciones.
2. **`catalogo.component.ts`**:
   - El formulario reactivo `insumoForm` utiliza `categoriaInsumoId: string` (GUID) como campo de selección.
   - `preseleccionarCategoriaSiAplica(cats: CategoriaInsumo[])` recibe la lista de entidades y selecciona el `id` del registro "Medicamento" o el primer ID disponible.
   - `openCreateForm()` y `openEditForm()` inicializan `categoriaInsumoId` dinámicamente desde la lista cargada.
   - `saveInsumo()` y `reactivarYActualizar()` envían `categoriaInsumoId` en `CreateInsumo` / `UpdateInsumo`.
   - `crearNuevaCategoria()` asigna `categoriaInsumoId: cat.id` tras registrar la nueva categoría.
   - `guardarEdicionCategoria()` compara por `cat.id` (ID no cambia al renombrar).
   - Fallback automático: si `catalogLookup.loadCategoriasInsumo()` devuelve lista vacía o error, recurre a `inventoryService.getCategorias()`.
3. **`catalogo.component.html`**:
   - El `<select id="insumo-categoria-select">` enlaza con:
     - `[ngModel]="insumoForm().categoriaInsumoId"` (GUID)
     - `[value]="c.id"` (cada opción emite el GUID, no el nombre)
     - Muestra `{{ c.nombre }}` como etiqueta visual

---

## 3. Matriz de Pruebas y Verificación
- **Pruebas Unitarias Backend**:
  - `CatalogCategoriasInsumoTests.cs`:
    - `GetCategoriasInsumoAsync_Should_Return_Existing_Active_Categories`: Valida retorno correcto de categorías activas.
    - `GetCategoriasInsumoAsync_When_Empty_Should_AutoSeed_And_Return_Base_Categories`: Valida auto-siembra defensiva y fallback completo de las 6 categorías base.
- **Pruebas Unitarias Frontend**:
  - `catalogo.component.spec.ts`:
    - Valida carga inicial de catálogos e insumos.
    - Valida preselección dinámica de `categoriaInsumoId` (GUID) con prioridad para 'Medicamento'.
    - Valida invocación del fallback hacia `inventoryService.getCategorias` ante respuesta vacía o error en `catalogLookup`.
    - Valida que `openEditForm` asigna `categoriaInsumoId` desde el insumo existente.
    - Valida que `saveInsumo` envía `categoriaInsumoId` en el DTO de creación y actualización.

---

## 4. Resolución de Errores en Tiempo de Ejecución (Iconos Lucide y Hot-Reload Docker)

### 1. Error de Icono Lucide: `The "plus-circle" icon has not been provided`
- **Causa Raíz**: En `app.config.ts`, el proveedor `LucideAngularModule.pick({ ... })` no incluía `PlusCircle` / `CirclePlus` ni `Key` / `ShieldAlert`. Al renderizarse `reposicion-inventario.component.ts` (que invoca `<lucide-icon name="plus-circle">`), el componente de Lucide arrojaba un error crítico no capturado que abortaba el ciclo de vida de la vista.
- **Remediación**:
  - Se importaron y registraron `PlusCircle`, `CirclePlus`, `Key` y `ShieldAlert` en `app.config.ts`.
  - En `supervisor-auth-dialog.component.ts`, se normalizó el icono inexistente `shield-lock` hacia `shield-alert`.

### 2. Sincronización y Siembra en Contenedor Docker (`sat-api`)
- **Causa Raíz**: El proceso `dotnet watch` dentro del contenedor `sat-api` se encontraba a la espera de confirmación interactiva tras un cambio con llamada `await` en `CatalogLookupService.cs`, manteniendo en memoria binarios antiguos sin la rutina de siembra ni el fallback. La tabla `CategoriasInsumo` en MySQL contenía 0 filas.
- **Remediación**:
  - Se reinició el contenedor `sat-api`, desencadenando la compilación en limpio y la ejecución de `SystemDbInitializer.cs`.
  - Se confirmó en base de datos la siembra de las 6 categorías canónicas (`Medicamento`, `Descartable`, `Material Médico`, `Reactivo`, `Material Quirúrgico`, `Otro`).
  - Se verificó mediante script automatizado la respuesta HTTP 200 de los endpoints `/api/Catalog/catalogos/categorias-insumo` y `/api/Inventory/categorias` con los 6 registros completos.

---

## 5. Resolución de Errores de Creación de Insumos y Endpoints de Soporte

### 1. Error 404 en `/api/Settings/security`
- **Causa Raíz**: `SettingsService` en frontend consume `${environment.apiUrl}/api/Settings/security`. `AdminSettingsController` únicamente tenía la ruta `[Route("api/admin/settings")]`, arrojando 404 Not Found.
- **Remediación**: Se agregó `[Route("api/Settings")]` como atributo de ruta en `AdminSettingsController.cs`.

### 2. Error 403 Forbidden en `/api/tickets`
- **Causa Raíz**: `TicketsController` estaba decorado con `[Authorize(Roles = "Administrator,Administrador")]`. El rol asignado al usuario administrador del sistema es `"Admin"`.
- **Remediación**: Se normalizó a `[Authorize(Roles = AuthorizationConstants.AdminRoles)]` (`"Admin,Administrador"`).

### 3. Error 500 en `POST /api/inventory/insumos` (`Field 'IsRead' / 'UnidadMedidaConsumo' doesn't have a default value`)
- **Causa Raíz**:
  - Al crearse un insumo, el controlador dispara la creación de una notificación administrativa y una receta base (`ServicioInsumoReceta`).
  - En la tabla `Notifications`, `IsRead` era `NOT NULL` con `DEFAULT NULL`. EF Core configurado con `.HasDefaultValue(false)` omitía la columna en la sentencia SQL `INSERT`, disparando error de MySQL.
  - En `ServiciosInsumoRecetas`, tras la normalización 3FN a `UnidadMedidaConsumoId` (int), la columna legacy `UnidadMedidaConsumo` (varchar) permanecía `NOT NULL` sin default en MySQL.
- **Remediación**:
  - Se ejecutaron los `ALTER TABLE` en MySQL:
    - `ALTER TABLE Notifications MODIFY COLUMN IsRead tinyint(1) NOT NULL DEFAULT 0;`
    - `ALTER TABLE ServiciosInsumoRecetas MODIFY COLUMN UnidadMedidaConsumo varchar(20) NULL DEFAULT NULL;`
  - Se agregaron ambas instrucciones a `SystemDbInitializer.cs` para garantizar persistencia e idempotencia absoluta en todos los entornos Docker y CI/CD.
  - Se verificó con script automatizado la creación exitosa (HTTP 200) de nuevos insumos sin desbordamientos ni fallos de persistencia.


