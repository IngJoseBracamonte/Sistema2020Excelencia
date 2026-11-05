# Exclusión de Ítems Inactivos y Purga de Stubs en Catálogo Unificado

## Resumen Ejecutivo
Se identificó y resolvió el problema donde stubs generados automáticamente en el Maestro de Servicios (`INS-AUT-XXXX` / `MED-AUT-XXXX`) con precio `$0.00` y estado inactivo (`Activo = 0`) continuaban apareciendo en la búsqueda clínica rápida de cargos de enfermería y cierre de cuenta a pesar de haber sido eliminados. Se implementó una exclusión estricta por defecto (`incluirInactivos = false`) a nivel de API y Frontend, eliminación física para registros sin uso histórico y purga directa en la base de datos MySQL.

## Causa Raíz
1. **Generación Automática de Stubs**: En `InventoryController.CreateInsumo`, al crear un insumo se generaba automáticamente un servicio clínico espejo desactivado (`Activo = false`) y precio base `$0.00` con prefijos `INS-AUT-` / `MED-AUT-`.
2. **Defecto de Parámetro en `CatalogController`**: El endpoint `GET /api/Catalog/unified` tenía el parámetro `bool incluirInactivos = true` como valor predeterminado, por lo que solicitudes operativas sin ese parámetro recibían todos los registros desactivados.
3. **Filtros Frontend**: `enfermeria.component.ts` y `cierre-cuenta.component.ts` no filtraban `s['activo'] !== false`, permitiendo que el stub inactivo pasara los filtros de texto y stock.
4. **Comportamiento de Eliminación**: `DeleteCatalogItemCommand` únicamente desactivaba (`Activo = false`) sin verificar si el ítem era un stub huérfano sin uso contable.

## Solución Aplicada
1. **Base de Datos**: Se eliminó definitivamente el registro huérfano `INS-AUT-6689` (`e681de69-c31a-468d-a2a7-9fdf0364ee98`) y su vinculación en `ServiciosInsumoRecetas` (`ce729075-0d86-4621-bc44-d57d519ca7f6`).
2. **Backend**:
   - `CatalogController.GetUnifiedCatalog`: Se modificó el valor predeterminado a `bool incluirInactivos = false`.
   - `DeleteCatalogItemCommandHandler`: Si el servicio nunca ha tenido uso en `DetallesServicioCuenta`, se elimina físicamente junto a sus recetas para evitar registros zombis. Si tiene historial, se desactiva (Soft Delete) para preservar la integridad contable.
3. **Frontend**:
   - `enfermeria.component.ts`: Se pasa explícitamente `incluirInactivos=false` en `loadCatalogForSede` y se añade filtro estricto `if (s.activo === false) return false;` en `reapplySearchFilter`.
   - `cierre-cuenta.component.ts`: Se incluye `incluirInactivos=false` y filtro `s['activo'] !== false`.
4. **Pruebas Unitarias (TDD)**:
   - Se crearon pruebas unitarias en `tests/SistemaSatHospitalario.UnitTests/CatalogItemExclusionTests.cs` (3/3 superadas).
   - Terna de verificación obligatoria ejecutada con 0 errores y 0 advertencias.

