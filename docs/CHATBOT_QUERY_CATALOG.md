# Catálogo canónico de consultas del Asistente Hospitalario

**Estado:** contrato funcional definido; las 34 consultas no están todas implementadas ni disponibles para el modelo. No agregar herramientas al proveedor hasta que la API local, autorización, auditoría, DTO y pruebas de cada consulta estén terminados.

El contrato contiene ocho macrodominios y exactamente 34 consultas. La lista cerrada se mantiene también en `ChatAssistantQueryCatalog` y está protegida por pruebas xUnit. El esquema JSON de cada macroherramienta deberá usar `enum` para dominio, consulta y tipo de documento; no se aceptarán descripciones libres como sustituto del enum.

## Conteo canónico

| Macrodominio | Consultas | Cantidad |
|---|---|---:|
| Paciente — médico | médico asignado y tratantes; consultas recibidas; cirugías y equipo quirúrgico; estudios e intérpretes; visitas y estancias | 5 |
| Paciente — finanzas | resumen de deuda y pagos; detalle de métodos de pago; cargos facturados; carga familiar del titular | 4 |
| Paciente — documentos | documentos disponibles; descarga de documento PDF | 2 |
| Inventario total | stock y alertas; Kardex entradas/salidas; consumo del período; compras y proveedores; descartes y mermas; pedidos intersede y reposición; insumos de quirófano | 7 |
| Cuentas por pagar — proveedores | deuda de proveedores; trazabilidad de factura de compra; pagos a proveedores del período | 3 |
| Facturación y caja | ventas del período; ítems de factura; recaudación por método y moneda; estado de cajas y cierres; cuentas abiertas en piso; auditoría de anulaciones y cortesías | 6 |
| Cuentas por cobrar y seguros | cartera pendiente y vencida; CxC por convenio o tasa fija; compromisos por vencer | 3 |
| Médicos y operaciones | consultas y honorarios por médico; honorarios sin médico o pendientes; programación de pabellón; estudios de imágenes pendientes | 4 |
| **Total** | | **34** |

Comprobación: `5 + 4 + 2 + 7 + 3 + 6 + 3 + 4 = 34`.

## Valores de consulta permitidos

### 1. Paciente — médico

- `medico_asignado_y_tratantes`
- `consultas_recibidas`
- `cirugias_y_equipo_quirurgico`
- `estudios_e_interpretes`
- `visitas_y_estancias`

### 2. Paciente — finanzas

- `resumen_deuda_y_pagos`
- `como_pago_detalle_metodos`
- `cargos_facturados_detalle`
- `carga_familiar_titular`

### 3. Paciente — documentos

La consulta `documentos_disponibles` solo podrá enumerar estos seis tipos, obtenidos de documentos reales del sistema:

1. `cortes_cuenta`
2. `recibos_emitidos`
3. `compromisos_pago`
4. `garantias`
5. `conformidades_seguro`
6. `lotes_cxc`

La consulta `descarga_pdf_documento` acepta únicamente un identificador de documento devuelto previamente por la API local y un tipo de documento perteneciente a esa lista. El backend debe decidir si existe una ruta PDF real para el tipo solicitado. No construir nombres de archivo, IDs o URLs a partir de texto generado por el modelo.

La guía técnica contempla endpoints PDF para compromiso, garantía y conformidad. Los cortes, recibos y lotes no deben mostrarse como descargables hasta que se confirme una ruta real y autorizada para cada uno.

### 4. Inventario total

- `stock_y_alertas`
- `kardex_entradas_salidas`
- `consumo_periodo`
- `compras_y_proveedores`
- `descartes_y_mermas`
- `pedidos_intersede_y_reposicion`
- `insumos_quirofano`

### 5. Cuentas por pagar — proveedores

- `deuda_proveedores`
- `trazabilidad_factura_compra`
- `pagos_a_proveedores_periodo`

### 6. Facturación y caja

- `ventas_periodo`
- `items_de_factura`
- `recaudacion_por_metodo_y_moneda`
- `estado_cajas_y_cierres`
- `cuentas_abiertas_en_piso`
- `auditoria_anulaciones_y_cortesias`

### 7. Cuentas por cobrar y seguros

- `cartera_pendiente_y_vencida`
- `cxc_por_convenio_o_tasa_fija`
- `compromisos_por_vencer`

### 8. Médicos y operaciones

- `consultas_y_honorarios_medico`
- `honorarios_sin_medico_o_pendientes`
- `programacion_pabellon`
- `estudios_imagenes_pendientes`

## Reglas de contrato obligatorias

1. El proveedor solo puede escoger un macrodominio y un valor `consulta` enumerados. No aceptar valores libres.
2. Cada consulta resuelve una ruta backend explícita y registrada. Nunca convertir `consulta` en nombre de método, tabla, DbSet o URL dinámicos.
3. Cada ruta de datos del asistente debe exigir `[Authorize(Roles = "Admin,Administrador")]`, devolver `Cache-Control: no-store` y consultar con `AsNoTracking()` cuando sea lectura.
4. Cada consulta sensible debe registrar su `actionType` en `ChatAssistantAuditService.AllowedActions`. El payload de auditoría contiene GUIDs, fechas, conteos y estado; nunca nombre, cédula, teléfono, texto libre, diagnóstico ni monto.
5. Los resultados de las consultas locales específicas se muestran en Angular y no se incorporan a `modelMessages`. Solo se envían al proveedor los argumentos mínimos para seleccionar la consulta.
6. La descarga PDF se ejecuta directamente desde Angular hacia la API autenticada usando un identificador devuelto por la API. La respuesta PDF no vuelve al proveedor.
7. No exponer una consulta en el esquema del modelo hasta implementar ruta, autorización, política de datos, auditoría y pruebas determinísticas.
