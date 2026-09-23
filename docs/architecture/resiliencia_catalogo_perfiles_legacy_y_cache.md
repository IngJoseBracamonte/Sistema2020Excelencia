# Arquitectura: Resiliencia del Catálogo de Perfiles Legacy, Prevención de Cache Poisoning y Sanitización de Búsquedas

## 1. Contexto y Diagnóstico del Problema

El catálogo unificado de servicios hospitalarios (`GetUnifiedCatalogQuery` / `/api/Catalog/unified`) integra dos fuentes de datos fundamentales:
1. **Servicios Clínicos Modernos** (persisten en la base de datos moderna `SatHospitalario`).
2. **Perfiles y Exámenes de Laboratorio Legacy** (persisten en la base de datos histórica MySQL `sistema2020`).

### Síntomas Detectados:
- En la interfaz de usuario de Facturación, Cierre de Cuenta, Enfermería y Configuración del Sistema, los servicios clínicos se cargaban pero los **perfiles legacy no aparecían** o la pantalla fallaba al intentar cargar el catálogo.
- La invalidación del catálogo no lograba recuperar los perfiles legacy.

---

## 2. Causas Raíz Identificadas (Root Cause Analysis)

1. **Sensibilidad a Mayúsculas/Minúsculas en MySQL (`perfil` vs `Perfil`)**:
   - En entornos Linux o según la configuración `lower_case_table_names` del servidor MySQL, la consulta `INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = @db AND TABLE_NAME = 'perfil'` devolvía 0 filas si la tabla estaba nombrada como `Perfil` (PascalCase) o si el nombre del esquema en la cadena de conexión difería en mayúsculas/minúsculas.
   
2. **Fallback Fatal en Detección de Columnas**:
   - Al no encontrar columnas mediante `INFORMATION_SCHEMA`, la lógica ejecutaba una rama de fallback que intentaba consultar `SELECT IdPerfil, Descripcion, Precio, PrecioDolar, Estado FROM perfil`.
   - Sin embargo, en el esquema legacy real, los campos se llaman `NombrePerfil` (no `Descripcion`) y `Activo` (no `Estado`). MySQL arrojaba la excepción:
     `Unknown column 'Descripcion' in 'field list'`
   - Esta excepción era capturada en un bloque silencioso que retornaba una lista vacía `new List<PerfilLegacy>()`.

3. **Envenenamiento de Caché (Cache Poisoning)**:
   - `CachedLegacyLabRepository` utilizaba `_cache.GetOrCreateAsync(CacheKey, ...)` con una duración de 4 horas (`LongCacheDuration`).
   - Al ocurrir un fallo transitorio o un error de columna en `LegacyLabRepository`, se retornaba la lista vacía `[]`, la cual quedaba **almacenada en la memoria caché por 4 horas**. Todos los usuarios subsiguientes recibían de inmediato la lista vacía sin intentar reconsultar la base de datos.
   - La invalidación en `CatalogController` no purgaba las claves de caché del repositorio de perfiles legacy (`AvailableProfiles_vF`).

4. **Omisión de `TipoServicioId` en la Proyección Unificada**:
   - `GetUnifiedCatalogQueryHandler` mapeaba los perfiles legacy sin asignar `TipoServicioId` (quedando en 0 en lugar de `TipoServicioConstants.Laboratorio = 2`).
   - Esto provocaba que los filtros de categorización en Angular excluyeran los perfiles legacy de las pestañas de laboratorio.

5. **Excepción por Duplicidad en Diccionario de Precios por Convenio**:
   - `GetPreciosPorConvenioQuery` utilizaba `.ToDictionaryAsync(x => x.PerfilId, x => x.PrecioDolar)`. Si existían registros redundantes para el mismo perfil en `ConvenioPerfilPrecios`, EF Core lanzaba `ArgumentException: An item with the same key has already been added`.

6. **Bloqueo en Angular por Métodos de Cadena sobre Valores Nulos**:
   - En las señales computadas (`serviciosFiltrados`) de `billing-facade.service.ts`, `facturacion.component.ts`, `cierre-cuenta.component.ts`, `enfermeria.component.ts` y `rx-orders.component.ts`, llamadas directas a `s.descripcion.toLowerCase()` o `s.descripcion.toUpperCase()` arrojaban `TypeError: Cannot read properties of null (reading 'toLowerCase')` si algún perfil legacy venía con descripción nula o vacía.

---

## 3. Solución Arquitectónica Implementada

### 3.1. Detección Resiliente de Esquema Legacy (`LegacyLabRepository`)
Se reemplazó la dependencia frágil de `INFORMATION_SCHEMA` por una cascada de inspección directa:
- Primero ejecuta `SHOW COLUMNS FROM \`perfil\`` y, ante fallo por casing, `SHOW COLUMNS FROM \`Perfil\``.
- Si la inspección de esquema no resuelve, la consulta SQL utiliza proyecciones con alias resilientes:
  ```sql
  SELECT IdPerfil, NombrePerfil AS Descripcion, Precio, 0.0 AS PrecioDolar, Activo AS Estado FROM perfil WHERE Activo = 1
  ```
- Si la tabla está en PascalCase, se reintenta automáticamente con `Perfil`.

### 3.2. Prevención de Envenenamiento de Caché (`CachedLegacyLabRepository`)
Se eliminó la asignación incondicional en caché. La lista solo se guarda si contiene elementos:
```csharp
var profiles = await _innerRepository.GetAvailableProfilesAsync(cancellationToken);
if (profiles != null && profiles.Count > 0)
{
    _cache.Set(CacheKey, profiles, _longCacheDuration);
}
return profiles ?? new List<PerfilLegacy>();
```
Adicionalmente, se configuró la invalidación explícita de `AvailableProfiles_vF` y `LegacyAgreementIds` en `CatalogController.InvalidateCatalogs`.

### 3.3. Clasificación Canónica y Sanitización (`GetUnifiedCatalogQueryHandler`)
- Se asigna explícitamente `TipoServicioId = TipoServicioConstants.Laboratorio` (2).
- Se sanitiza la descripción: `string.IsNullOrWhiteSpace(p.Descripcion) ? $"Perfil #{p.IdPerfil}" : p.Descripcion.Trim()`.
- Se evalúa el estado activo de forma booleana: `p.Estado != 0`.
- Se agrupan registros de convenios duplicados con `.GroupBy(x => x.PerfilId).ToDictionary(g => g.Key, g => g.First().PrecioDolar)`.

### 3.4. Resiliencia de Búsqueda Reactiva en Frontend (Angular 19 Signals)
Se incorporó operador de coalescencia nula en todas las evaluaciones de cadenas dentro de componentes y facades:
```typescript
filtered = filtered.filter(s =>
  (s.descripcion || '').toLowerCase().includes(term) ||
  (s.tipo || '').toLowerCase().includes(term) ||
  (s.id || '').toLowerCase().includes(term)
);
```

---

## 4. Diagrama de Secuencia

```mermaid
sequenceDiagram
    autonumber
    actor User as Usuario / Facturador
    participant UI as Angular 19 (BillingFacade / CierreCuenta)
    participant API as CatalogController (.NET 9)
    participant Query as GetUnifiedCatalogQueryHandler
    participant Cache as CachedLegacyLabRepository (IMemoryCache)
    participant Repo as LegacyLabRepository
    participant DB as MySQL Legacy (sistema2020)

    User->>UI: Ingresa a Facturación / Abre Catálogo
    UI->>API: GET /api/Catalog/unified
    API->>Query: Handle(GetUnifiedCatalogQuery)
    Query->>Cache: GetAvailableProfilesAsync()
    
    alt Caché contiene perfiles válidos
        Cache-->>Query: List<PerfilLegacy> (Hit)
    else Caché vacía o expirada (Miss)
        Cache->>Repo: GetAvailableProfilesAsync()
        Repo->>DB: SHOW COLUMNS FROM `perfil`
        DB-->>Repo: Metadatos de columnas
        Repo->>DB: SELECT IdPerfil, NombrePerfil AS Descripcion, ...
        DB-->>Repo: Registros de perfiles
        alt Perfiles recuperados > 0
            Repo-->>Cache: List<PerfilLegacy> (>0)
            Cache->>Cache: _cache.Set("AvailableProfiles_vF", profiles, 4h)
        else Error transitorio o 0 registros
            Repo-->>Cache: List<PerfilLegacy> (Empty)
            Note over Cache: NO se guarda en caché (Evita Envenenamiento)
        end
        Cache-->>Query: List<PerfilLegacy>
    end

    Query->>Query: Sanitizar Descripciones, asignar TipoServicioId=2, filtrar Activos
    Query-->>API: List<ServicioCatalogoDto> (Unificado)
    API-->>UI: 200 OK con Catálogo Completo
    UI->>UI: Computed Signals con (s.descripcion || '').toLowerCase()
    UI-->>User: Visualización fluida y selección sin errores
```

---

## 5. Pruebas Unitarias de Respaldo (TDD First)

Se incorporaron pruebas automatizadas que certifican el comportamiento:
- `CachedLegacyLabRepositoryTests.GetAvailableProfilesAsync_Should_Not_Cache_Empty_List_When_Repository_Returns_Empty`
- `CachedLegacyLabRepositoryTests.GetAvailableProfilesAsync_Should_Cache_Non_Empty_List`
- `GetUnifiedCatalogQueryHandlerTests.Handle_Should_Map_Legacy_Profiles_Correctly_With_TipoServicioId_And_Laboratory`
- `GetUnifiedCatalogQueryHandlerTests.Handle_Should_Exclude_Inactive_Legacy_Profiles_When_IncluirInactivos_Is_False`
- `GetUnifiedCatalogQueryHandlerTests.Handle_Should_Sanitize_Null_Or_Empty_Legacy_Profile_Description`
- `GetUnifiedCatalogQueryHandlerTests.Handle_Should_Handle_Duplicate_Convenio_Perfil_Precios_Gracefully`
- `GetPreciosPorConvenioQueryHandlerTests.Handle_Should_Sanitize_Null_Or_Empty_Profile_Description_To_Prevent_UI_Crash`

Total de pruebas de la suite: **122/122 exitosas (100% Green)**.
Compilación: **0 Errores en .NET 9 WebAPI Release y 0 Errores en Angular Frontend**.
