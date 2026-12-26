# 02 — Manual de usuario: Supervisor

## 1. Objetivo del rol

Supervisor realiza seguimiento operativo, revisa cuentas y reportes, coordina la atención de incidencias y puede administrar ciertos catálogos y datos médicos según los permisos predeterminados. No debe confundirse con Admin: no tiene asignados por defecto los permisos de gestión de usuarios ni de tasa de cambio.

## 2. Inicio de turno

1. Inicie sesión con su cuenta personal.
2. Compruebe que el rol mostrado sea Supervisor.
3. Revise el Panel de Control.
4. Abra las bandejas que correspondan a su área: Control de Citas, CxC, expediente, auditoría, órdenes o Pabellón.
5. Confirme que los registros pendientes se encuentren atendidos o asignados al responsable adecuado.

## 3. Supervisar facturación

El rol Supervisor tiene permisos predeterminados de consulta y creación de facturación particular y por convenio, además de permisos de cancelación. La ejecución de cada anulación puede requerir autorización adicional.

Procedimiento:

1. Busque al paciente por cédula o nombre.
2. Compruebe el tipo de ingreso y el convenio.
3. Abra la cuenta y revise servicios, cantidades, médico, especialidad y montos.
4. Verifique pagos y saldos pendientes.
5. Antes de autorizar una corrección o cancelación, compruebe la cuenta y el motivo.
6. Compruebe el estado final y el registro de auditoría.

No modifique un servicio solo para cuadrar el total. Identifique primero el error de origen.

## 4. Citas y agenda

En **Reportes Operativos → Control de Citas**:

1. Seleccione el día que desea revisar.
2. Busque por paciente, cédula o médico.
3. Utilice la vista agrupada o plana para organizar la lista.
4. Compruebe tipo de ingreso/convenio y estado.
5. Use las acciones de atención o cancelación solo cuando corresponda y esté autorizado.
6. Exporte el reporte si necesita preparar una revisión.

El permiso de gestión de citas permite operar la agenda dentro de sus límites; no equivale a administrar toda la configuración del sistema.

## 5. Auditoría y cuentas por cobrar

Use:

- **Cuentas por Auditar:** revisar cuentas seleccionadas para control.
- **Modificación de Ingresos:** revisar/corregir ingresos cuando la operación esté autorizada.
- **Cuentas por Cobrar:** consultar estados Pendiente, Parcial y Cobrada, filtrar por particular/seguro, convenio y fechas, y revisar compromisos o garantías.
- **Expediente de Facturación:** localizar cuentas y documentos por paciente y periodo.
- **Consolidado de Seguros e Imagenología:** revisar los consolidados disponibles.

Al detectar una diferencia, registre el identificador de cuenta o movimiento, la causa y el responsable de resolverla. No comparta los datos personales en canales no autorizados.

## 6. Gestión médica y catálogo

El perfil tiene permisos predeterminados para gestionar catálogo y médicos. Puede revisar médicos, especialidades y agenda cuando esas opciones estén habilitadas.

En el catálogo:

1. Busque el servicio existente.
2. Revise código, tipo, precio y estado.
3. Compruebe la receta de insumos si es un medicamento o paquete.
4. Solicite al Admin cualquier cambio que afecte reglas institucionales, tasa, seguridad o permisos de usuarios.

## 7. Inventario y Pabellón

El menú actual agrupa a Supervisor dentro de los perfiles administrativos para varias opciones del Frontend, por lo que puede mostrar Inventario, Cirugía/Pabellón o controles de supervisión. Utilice únicamente las operaciones autorizadas para su función:

- Revisar stock, Kárdex e historial.
- Dar seguimiento a solicitudes y recepciones.
- Consultar el tablero y calendario de Pabellón.
- Revisar requisitos, consumos e incidencias de cirugía según permisos.

No asuma que ver un botón significa que puede ejecutar cualquier operación.

## 8. Límites del rol

La autorización del Backend reserva para Admin/Administrador determinadas operaciones de caja, entre ellas abrir una caja, consolidar cajas, forzar el cierre y consultar los reportes administrativos de caja. Supervisor no tiene el permiso predeterminado ManageUsers ni ManageTasa.

Si una de esas opciones aparece en pantalla pero el servidor devuelve acceso denegado, solicite al Admin realizarla o revisar la regla. No intente resolverlo usando la cuenta de otro usuario.

## 9. Cierre de turno

Revise que las cuentas y citas que estaban bajo su seguimiento tengan un estado definido, registre las incidencias pendientes y cierre la sesión en equipos compartidos.
