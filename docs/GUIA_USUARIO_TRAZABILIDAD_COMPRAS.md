# Guía de Usuario: Trazabilidad de Compras, Cuentas por Pagar y Entradas de Inventario

## 1. Cómo consultar una Cuenta por Pagar y su número de factura
1. Ingrese al módulo **Inventario → Cuentas por Pagar**.
2. Utilice los filtros de **Estado** (`Por Pagar`, `Pagado`, `Todos`), **Buscador** (número de factura o proveedor) y rango de fechas.
3. En cada fila se muestra el **Nº Factura**, el **Proveedor**, la **Fecha de Emisión**, el **Monto Facturado**, el **Saldo Pendiente** y el **Estado**.

## 2. Cómo ver las entradas de inventario asociadas
1. En la fila de la factura deseada, pulse el botón verde **Ver Entradas**.
2. Se abrirá el panel **Entradas de Inventario Asociadas**, que incluye:
   - **Encabezado financiero:** Nº Factura, Fecha Factura, Monto Facturado, Saldo Pendiente y Estado CxP.
   - **Resumen por Producto:** cantidades totales recibidas agrupadas por **Código**, **Producto** y **Unidad de Medida** (nunca se mezclan unidades diferentes como `UND` y `KG`).
   - **Detalle de Recepciones:** cada entrega individual muestra su identificador (`ENT-<FACTURA>-01`, `02`, etc.), fecha/hora, sede/almacén, estado (`Recibida` o `Anulada`), cantidad de líneas y usuario responsable.

## 3. Cómo interpretar entregas parciales o múltiples
Si una factura fue recibida en varias fechas o almacenes distintos, cada recepción aparecerá como una tarjeta desplegable independiente. Haga clic en cualquiera para ver los productos exactos que ingresaron en esa entrega.

## 4. Cuentas sin entradas o registros históricos sin trazabilidad
Si la factura corresponde a un servicio sin mercancía o a un registro histórico anterior a la vinculación referencial, el sistema mostrará un aviso claro: *"No hay entradas de inventario registradas para esta cuenta por pagar"*.
