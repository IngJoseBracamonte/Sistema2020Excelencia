# Arquitectura de Anulación Reversible (Soft Delete) de Órdenes de Compra y Exclusión en Cierres

## 1. Executive Summary
Este documento describe la arquitectura e invariantes de dominio implementados para el **Borrado Lógico Reversible (Soft Delete)** de Órdenes de Compra a Proveedores (`OrdenCompraInventario`), su exclusión estricta de los cierres financieros y reportes de Cuentas por Pagar, y su panel de recuperación administrativa en **Configuración > Anulaciones** (`/settings?tab=anulaciones`). Adicionalmente, garantiza la trazabilidad e integridad del Kárdex en `StockSede` (Almacén Principal) reversando las entradas de inventario al anular y reintegrándolas al restaurar.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    actor Admin as Administrador / Almacén
    participant UI as Compras / CuentasPorPagar UI
    participant SettingsUI as Configuración > Anulaciones
    participant API as CuentasPorPagarController
    participant Handler as Anular / Restaurar CommandHandler
    participant DB as SatHospitalarioDbContext (MySQL)

    Note over Admin,DB: Flujo 1: Borrado Lógico (Soft Delete) y Exclusión del Cierre
    Admin->>UI: Clic en botón "Borrar" (Ingresa motivo)
    UI->>API: POST /api/CuentasPorPagar/ordenes/{id}/anular
    API->>Handler: Send(AnularOrdenCompraCommand)
    Handler->>DB: Consulta OrdenCompraInventario y MovimientosInsumo vinculados
    Handler->>Handler: Valida StockActual >= CantidadBase en Almacén Principal
    Handler->>DB: StockSede.RegistrarSalida() + MovimientoInsumo (AjusteCierre)
    Handler->>DB: OrdenCompraInventario.Anular(usuarioId, motivo)
    DB-->>UI: 200 OK (Excluida de GetOrdenesCompraQuery, KPIs y GetHistorialPagosQuery)

    Note over Admin,DB: Flujo 2: Restauración ("Devolver Todo") desde Configuración
    Admin->>SettingsUI: Clic en "Devolver Todo / Restaurar"
    SettingsUI->>API: POST /api/CuentasPorPagar/ordenes/{id}/restaurar
    API->>Handler: Send(RestaurarOrdenCompraCommand)
    Handler->>DB: Verifica ausencia de factura duplicada activa
    Handler->>DB: StockSede.RegistrarEntrada() + MovimientoInsumo (AjusteCierre)
    Handler->>DB: OrdenCompraInventario.Restaurar(usuarioId)
    DB-->>SettingsUI: 200 OK (Reactiva estado previo PorPagar/Pagado y saldos)
```

## 3. Core Technical Implementation

### 3.1. Modelo de Dominio (`OrdenCompraInventario` y `MovimientoInsumo`)
- **`OrdenCompraInventario`**:
  - Campos de auditoría: `Anulada` (`bool`), `FechaAnulacion` (`DateTime?`), `UsuarioAnulacionId` (`Guid?`), `MotivoAnulacion` (`string?`), `EstadoPrevioAnulacion` (`string?`).
  - `Anular(Guid? usuarioId, string motivo)`: Guarda el estado previo (`PorPagar` o `Pagado`), marca `Anulada = true`, `Estado = "Anulada"`, y registra fecha, usuario y motivo.
  - `Restaurar(Guid? usuarioId)`: Restaura el estado previo (o recalcula según `SaldoPendienteUSD <= 0.005m`), limpia los metadatos de anulación y deja traza en `Observaciones`.
  - Protección en `RegistrarAbono`: Lanza `InvalidOperationException` si se intenta abonar a una orden anulada.
- **`MovimientoInsumo`**:
  - Propiedad `OrdenCompraId` (`Guid?`) que vincula cada movimiento de ingreso de compra con su factura en `InventoryController.RecordPurchase`.

### 3.2. Exclusión Financiera en Cierres y Consultas CQRS
- **`GetOrdenesCompraQueryHandler`**:
  - Cuando `SoloAnuladas == false` (por defecto en `/inventario/compras` y `/inventario/cuentas-por-pagar`), filtra `.Where(o => !o.Anulada && o.Estado != "Anulada")`.
  - Cuando `SoloAnuladas == true` (usado en `/settings?tab=anulaciones`), retorna únicamente `.Where(o => o.Anulada || o.Estado == "Anulada")`.
- **`GetHistorialPagosQueryHandler`**:
  - Excluye del historial y sumatorias de auditoría cualquier abono perteneciente a una orden anulada (`.Where(p => !p.OrdenCompra.Anulada && p.OrdenCompra.Estado != "Anulada")`).
- **Anti-duplicidad Inteligente (`InventoryController.RecordPurchase`)**:
  - Permite volver a registrar el mismo `NumeroFactura` si el registro anterior fue anulado (`!o.Anulada && o.Estado != "Anulada"`).

### 3.3. Modificación de Proveedor con Registro de Auditoría Inmutable
- **Requerimiento Operativo**: Ante el error humano común de seleccionar un proveedor equivocado (ej: asignar una factura de insumos a un proveedor distinto), se provee una alternativa directa y no destructiva frente a la anulación total.
- **Entidad de Dominio (`OrdenCompraInventario.ModificarProveedor`)**:
  - Valida que la orden no esté anulada (`Anulada == false`).
  - Asigna `ProveedorId = nuevoProveedor.Id`, `Proveedor = nuevoProveedor` y actualiza la relación en BD.
  - Genera automáticamente una traza de auditoría inmutable en `Observaciones`:
    `"[AUDITORÍA dd/MM/yyyy HH:mm UTC] Proveedor modificado de '{anterior}' a '{nuevo}' por {usuario}. Motivo: {motivo}"`.
- **Command CQRS & Endpoint API**:
  - `ModificarProveedorOrdenCompraCommand(Guid OrdenCompraId, Guid NuevoProveedorId, string? Motivo)` manejado en `ModificarProveedorOrdenCompraCommandHandler`.
  - Expuesto vía `PUT /api/CuentasPorPagar/ordenes/{id}/proveedor` con DTO `ModificarProveedorOrdenCompraRequest`.
- **Experiencia de Usuario (UI/UX)**:
  - Presente en las tablas de `/inventario/compras` y `/inventario/cuentas-por-pagar` mediante el botón `[Cambiar Prov.]` (color celeste/sky con icono `Building2`).
  - Al abrir el modal, muestra los datos de la factura, el proveedor actual, un dropdown DB-Driven de proveedores activos y un campo obligatorio de motivo de auditoría.
  - La fila de la tabla renderiza una nota contextual bajo el nombre del proveedor con el icono de información (`Info`) y el texto de auditoría, visible con tooltip y truncado elegante.

## 4. Security & Reliability Analysis
- **Guardia de Integridad de Stock**: `AnularOrdenCompraCommandHandler` verifica que el stock actual en la Sede Principal sea suficiente para reversar las unidades ingresadas en la factura. Si el lote ya fue consumido o despachado a otra sub-sede, bloquea la anulación con un mensaje descriptivo dentro del modal.
- **Auditoría Permanente**: Tanto la anulación/restauración como la modificación de proveedor preservan la identidad del operador y la marca de tiempo, previniendo alteraciones no trazables.
- **Migración DDL Auto-Curativa**: `SystemDbInitializer` e `InventoryController.EnsureMontoDescuentoColumnAsync` verifican e inyectan en caliente las nuevas columnas en MySQL sin requerir recreación de contenedores.
- **Extensión a Pagos Duplicados (Caja / CxC y CxP)**: El panel `/settings?tab=anulaciones` integra también la anulación reversible y restauración de cobros de pacientes (`DetallePago`) y abonos individuales a proveedores (`PagoProveedor`). Ver detalle completo en `docs/architecture/anulacion_reversible_pagos_duplicados_cxc_cxp.md`.


