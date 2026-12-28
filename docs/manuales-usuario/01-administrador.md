# 01 — Manual de usuario: Admin / Administrador

## 1. Objetivo del rol

El rol Admin es el perfil de administración funcional del SAT Hospitalario. Administra usuarios, permisos, parámetros generales, catálogos, configuración financiera y supervisión operativa. También puede realizar flujos asistenciales y financieros cuando la política del centro lo autoriza.

El nombre Administrador es un alias reconocido por la aplicación. El rol semilla y recomendado es Admin.

## 2. Panel de Control

Al iniciar sesión, abra **Panel de Control** para consultar los indicadores y accesos que la instalación tenga habilitados. Úselo como punto de entrada, no como sustituto de las bandejas operativas.

## 3. Usuarios, roles y permisos

Ruta habitual: **Configuración → Usuarios y Roles**.

### Crear una cuenta

1. Abra Configuración y seleccione la sección de usuarios.
2. Revise si la persona ya tiene una cuenta para evitar duplicados.
3. Cree el usuario con nombre de acceso, correo y contraseña inicial según la política institucional.
4. Asigne solo el rol que corresponda a su puesto.
5. Revise los permisos del rol y los permisos directos del usuario.
6. Guarde y solicite al colaborador que inicie sesión con su cuenta propia.

### Revisar o corregir permisos

1. Abra la matriz de seguridad o la sección de permisos de usuario.
2. Busque el rol o usuario que se va a revisar.
3. Consulte los permisos actuales antes de modificarlos.
4. Añada o retire solo los permisos requeridos por la responsabilidad de trabajo.
5. Guarde los cambios.
6. Pida al usuario cerrar sesión e iniciar sesión nuevamente para obtener un token actualizado.
7. Pruebe la operación concreta con la cuenta afectada.

El sistema reúne permisos del rol y permisos asignados directamente al usuario. No asuma que una cuenta nueva recibe exactamente los mismos claims que el usuario semilla de ese rol: compruebe su configuración efectiva.

### Crear o eliminar roles

La aplicación expone acciones para crear roles, eliminar roles y actualizar los permisos de los roles. Antes de borrar un rol, identifique a todos los usuarios que lo utilizan y confirme que existe un reemplazo aprobado. No elimine roles base ni alias de compatibilidad sin una revisión técnica.

### Recuperación de contraseña

1. Abra **Configuración → Solicitudes de Reset**.
2. Revise usuario y fecha de solicitud.
3. Confirme la identidad por el procedimiento interno.
4. Apruebe la solicitud únicamente si corresponde.
5. Pida al usuario completar el cambio de contraseña.

No restablezca una contraseña a petición informal sin verificar a la persona.

## 4. Configuración general y financiera

Ruta: **Configuración**.

Las pestañas implementadas incluyen, según el estado de la instalación:

- **General y Finanzas:** nombre institucional, identificación fiscal, IVA, clave de supervisor, logotipo y opciones de presentación/facturación.
- **Convenios:** alta y mantenimiento de aseguradoras/convenios y sus datos.
- **Cuentas por Cobrar:** parámetros y reglas relacionadas con la cartera.
- **Usuarios:** cuentas, roles y permisos.
- **Métodos de Pago:** catálogo de medios que se ofrecen al registrar pagos.
- **Pacientes:** opciones de datos del paciente.
- **Anulaciones:** gestión de las operaciones de anulación que la instalación exponga.

Procedimiento recomendado:

1. Cambie una sola familia de parámetros por vez.
2. Verifique los datos antes de guardar.
3. Registre el motivo y la autorización interna del cambio cuando afecte reglas financieras.
4. Compruebe el resultado en un caso de prueba o en un registro autorizado.
5. No cambie parámetros fiscales, tasa, convenios ni métodos de pago durante una operación de caja abierta sin coordinación con el responsable financiero.

## 5. Catálogo de servicios y medicamentos

Ruta habitual: **Caja y Catálogos → Maestro de Servicios**.

El catálogo determina qué servicios se ofrecen en facturación y sus reglas. Al crear o editar:

1. Busque primero el código y nombre para evitar duplicados.
2. Seleccione el tipo de servicio y su categoría correctos.
3. Revise el código, descripción, precio base y estado activo.
4. Configure la unidad y las reglas de uso cuando correspondan.
5. Si se trata de un medicamento, kit o servicio compuesto, revise cada componente de su receta BOM y la cantidad requerida por unidad del paquete.
6. Confirme que la opción de inventario sea coherente con la receta.
7. Guarde y compruebe el registro en el catálogo.

**Regla crítica para productos compuestos:** una receta BOM define los insumos que se consumirán al cargar el servicio. No cree una composición con cantidades estimadas o unidades incompatibles. Antes de usarla en producción, valide con Inventario que exista stock suficiente y que el consumo se refleje en la sede correcta.

## 6. Gestión médica y agenda

Ruta: **Gestión Médica**.

Puede incluir:

- **Médicos Nominal:** mantener el padrón de médicos.
- **Especialidades:** mantener especialidades.
- **Monitor de Agenda:** revisar horarios y disponibilidad.
- **Cálculo de Honorarios, Asignaciones y Configuración:** opciones reservadas al perfil Admin dentro de Gestión Médica.

Al modificar horarios o especialidades, revise las citas afectadas y evite duplicar bloques de disponibilidad. Cuando una especialidad no tenga consulta predeterminada, complete la vinculación asistida desde el flujo autorizado de facturación o desde el módulo que se haya habilitado; no asigne un código aproximado.

## 7. Caja y recaudación

Ruta: **Caja y Catálogos → Gestión de Cajas**.

Las acciones administrativas protegidas para Admin/Administrador incluyen:

- Abrir una caja.
- Consultar historial y resumen de cierres.
- Forzar el cierre de una caja.
- Consolidar cajas del día.

Para revisar un cierre:

1. Abra Gestión de Cajas.
2. Filtre por estado o usuario.
3. Abra el detalle.
4. Compare el efectivo y los demás métodos declarados con la recaudación del sistema.
5. Revise diferencias antes de consolidar.
6. Exporte la auditoría si se requiere respaldo.

Forzar un cierre o consolidar tiene efecto operativo y contable. Debe hacerse con la autorización interna correspondiente y dejando trazabilidad.

## 8. Facturación y cuentas

Admin puede revisar los flujos Particular, Seguro/Convenio, Hospitalización y Emergencia, cuando la sede y los permisos están configurados.

Antes de confirmar una cuenta:

- Verifique identidad y tipo de ingreso.
- Verifique convenio y titular/dependiente si aplica.
- Revise médico, especialidad, servicios, cantidades y detalles.
- Compruebe importes, pagos, saldos, compromiso o garantía cuando corresponda.
- Verifique el comprobante generado.

Use **Expediente de Facturación**, **Cuentas por Cobrar** y **Cuentas por Auditar** para la revisión posterior. Las anulaciones y modificaciones administrativas requieren revisar el historial y registrar la justificación.

## 9. Inventario

Para el procedimiento detallado de Cuentas por Pagar, factura y entregas parciales, consulte también la [Guía de trazabilidad de compras y entradas](../GUIA_USUARIO_TRAZABILIDAD_COMPRAS.md).\n\nEl menú Inventario puede incluir:

| Opción | Uso |
|---|---|
| Stock por Sedes / Áreas | Existencias por almacén y consolidado. Incluye Kárdex. |
| Reposición de Insumos | Solicitudes de reposición. |
| Compras & Entradas | Registrar compras y recepciones. |
| Cuentas por Pagar | Consultar deuda a proveedores y registrar pagos autorizados. |
| Envíos y Recepciones | Aprobar solicitudes inter-sede y despachar a subáreas. |
| Historiales | Consultar ingresos, compras, pedidos, envíos, descartes y CxP. |
| Catálogo & Principios Activos | Mantener datos maestros de insumos. |
| Descarte & Bajas | Registrar bajas con motivo y cantidad. |
| Sedes & Áreas Clínicas | Mantener la estructura de sedes y áreas, si el permiso está disponible. |

En **Stock por Sedes / Áreas**, utilice el filtro **Filtrar inventario por existencia** para elegir entre:
- **Todos los insumos:** muestra positivos, ceros y negativos.
- **Stock mayor que 0:** muestra únicamente existencias positivas.
- **Stock diferente de 0:** oculta únicamente los registros cuyo saldo sea exactamente cero; conserva también los saldos negativos.

La selección afecta la tabla. Al exportar Excel o PDF, confirme también en las opciones del reporte si desea incluir solo stock diferente de cero o todos los insumos.

No ajuste stock directamente para cuadrar un saldo. Use el tipo de movimiento correcto y documente el motivo.

## 10. Enfermería, hospitalización y pabellón

Cuando esté autorizado, Admin puede consultar pacientes activos, ingresos, traslados, camas, habitaciones, quirófanos y tableros de Pabellón. Utilice estos accesos para supervisión y soporte, sin sustituir la valoración del personal clínico.

## 11. Auditoría, reportes y soporte

El menú de Reportes Operativos puede mostrar:

- Control de Citas.
- Cuentas por Cobrar, incluida la vista de tasa fija.
- Expediente de Facturación.
- Cuentas por Auditar.
- Modificación de Ingresos.
- Consolidado de Seguros.
- Consolidado de Imagenología.
- Órdenes RX y Tomografía.

**Tickets de Error** y los reportes descargables deben utilizarse para investigar incidentes. Al compartir un reporte, proteja la información de pacientes.

## 12. Recomendaciones para el administrador

- No use la cuenta Admin para la operación diaria de otros puestos.
- Mantenga usuarios individuales y roles de mínimo privilegio.
- Revise que los roles nuevos tengan permisos de rol o permisos directos asignados.
- Verifique las acciones sensibles con el Backend; el menú no sustituye las reglas del servidor.
- Cada cambio funcional debe actualizar la guía del rol afectado dentro del mismo PR.
