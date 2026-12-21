# Documentación Técnica: Trazabilidad de Compras, Cuentas por Pagar y Entradas de Inventario

## 1. Arquitectura y Relación de Datos (3FN)
La solución reutiliza las entidades y claves foráneas ya existentes en el proyecto, sin crear tablas redundantes ni alterar saldos ni movimientos históricos:

`OrdenCompraInventario (1)` ──< `MovimientoInsumo (N)` (`OrdenCompraId`, `TipoMovimiento == Ingreso`) ──> `Insumo`, `Sede`, `UnidadMedidaCatalogo`.

## 2. Backend (.NET 9 / CQRS / MediatR)
- **DTOs:** `src/SistemaSatHospitalario.Core.Application/DTOs/Inventario/TrazabilidadOrdenCompraDto.cs`
  - `TrazabilidadOrdenCompraDto`
  - `EntradaInventarioGrupoDto`
  - `EntradaInventarioDetalleDto`
  - `ResumenProductoRecibidoDto`
- **Query & Handler:** `src/SistemaSatHospitalario.Core.Application/Queries/Inventario/GetTrazabilidadOrdenCompraQuery.cs`
  - Usa `AsNoTracking()` y proyecciones directas para evitar carga innecesaria y problemas N+1.
  - Filtra estrictamente `m.OrdenCompraId == orden.Id && m.TipoMovimiento == TipoMovimientoInsumo.Ingreso`.
  - Agrupa los totales por `(InsumoId, Codigo, Producto, Unidad)` para no mezclar unidades de medida incompatibles.
  - Resuelve nombres de usuario de forma resiliente con `IUserResolverService` opcional.
- **Endpoint:** `GET /api/CuentasPorPagar/ordenes/{id:guid}/entradas-inventario` en `CuentasPorPagarController.cs` (protegido por `[Authorize]`).

## 3. Frontend (Angular 19)
- **Modelos:** `src/app/core/models/cuentas-por-pagar.model.ts` (`TrazabilidadOrdenCompra`, `EntradaInventarioGrupo`, `EntradaInventarioDetalle`, `ResumenProductoRecibido`).
- **Servicio:** `CuentasPorPagarService.getEntradasInventario(ordenId)`.
- **Componente:** `src/app/features/admin/inventory/cuentas-por-pagar.component.ts` / `.html`
  - Botón **Ver Entradas** en cada orden.
  - Modal responsivo con resumen financiero, tabla de resumen por producto/unidad y acordeón de recepciones individuales.

## 4. Migraciones
No se requirieron migraciones de esquema adicionales porque `MovimientoInsumo.OrdenCompraId` ya existía con integridad referencial hacia `OrdenCompraInventario.Id`.

## 5. Pruebas Automatizadas
Suite unitaria en `tests/SistemaSatHospitalario.UnitTests/CuentasPorPagarTrazabilidadTests.cs`:
- Orden inexistente (`null`).
- Cuenta sin entradas asociadas (histórico/servicio).
- Factura con una sola entrada.
- Factura con múltiples entregas parciales y agrupación estricta por unidad sin mezclar `UNIDAD` y `KG` (excluyendo movimientos de consumo).
- Orden anulada (estado `Anulada` en cabecera y recepciones).
