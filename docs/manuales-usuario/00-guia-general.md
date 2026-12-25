# 00 — Guía general de acceso y uso seguro

## 1. Antes de comenzar

El SAT Hospitalario es una aplicación por módulos. Cada persona debe utilizar su propia cuenta y el rol que corresponda a su función. El nombre del rol aparece en el panel lateral, debajo del nombre de usuario.

Antes de operar, compruebe:

- Que está usando su usuario personal, no el de un compañero.
- Que el rol mostrado corresponde a su puesto.
- Que puede ver únicamente las opciones necesarias para su trabajo.
- Que la fecha, la sede o área clínica y el paciente seleccionado son los correctos.

No se deben compartir contraseñas, sesiones abiertas ni códigos de autorización.

## 2. Iniciar sesión

1. Abra la dirección web institucional entregada por el administrador del sistema.
2. Introduzca su usuario y contraseña.
3. Pulse **Iniciar sesión**.
4. Si el sistema obliga a cambiar la contraseña, complete el cambio antes de continuar.
5. Confirme que aparece el nombre de usuario y su rol en el panel lateral.

Si las credenciales no funcionan, verifique que no haya espacios al copiar el usuario y solicite ayuda al administrador. No pruebe contraseñas de otros usuarios.

### Solicitar recuperación de contraseña

1. En la pantalla de acceso, utilice la opción de solicitud de restablecimiento si está disponible.
2. Introduzca el usuario solicitado por el sistema.
3. Espere la aprobación del administrador.
4. Cuando la solicitud sea aprobada, vuelva a entrar y complete el cambio de contraseña.

El administrador revisa las solicitudes pendientes en **Configuración → Solicitudes de Reset**. El proceso no autoriza al usuario a modificar la cuenta de otra persona.

## 3. Navegar por el sistema

El menú lateral se organiza por áreas. Según el rol y los permisos se pueden mostrar, entre otros, estos módulos:

| Área del menú | Uso general |
|---|---|
| Panel de Control | Resumen inicial y accesos habilitados para la cuenta. |
| Enfermería | Pacientes activos, ingreso, valoración, solicitudes a inventario, stock local, traslados y movimientos asistenciales. |
| Gestión de Órdenes | Flujos de facturación para Particular, Seguro, Hospitalización y Emergencia, según permisos. |
| Órdenes RX / Tomografía | Bandejas de estudios pendientes, procesados y anulados. |
| Recaudación / Cajas | Operación personal de caja y, para perfiles autorizados, revisión administrativa. |
| Reportes Operativos | Control de citas, expediente de facturación, CxC, auditoría y órdenes. |
| Cirugía / Pabellón | Tablero de pacientes, calendario y gestión quirúrgica. |
| Inventario | Stock por sede, compras, recepción, reposición, envíos, historial, catálogo y descarte. |
| Caja y Catálogos | Gestión de caja y maestro de servicios, según permisos. |
| Gestión Médica | Médicos, especialidades, agenda y honorarios. |
| Configuración | Datos generales, convenios, usuarios, permisos, métodos de pago y otras reglas administrativas. |

Para abrir un módulo, pulse su nombre en el menú. Los grupos con flecha se despliegan para mostrar sus opciones. Para cerrar la sesión, utilice el icono de salida en el panel inferior.

## 4. Reglas comunes de trabajo

### Buscar y seleccionar pacientes

1. Utilice la cédula o el nombre para buscar.
2. Compruebe cuidadosamente los datos del resultado.
3. Abra el expediente o seleccione al paciente solo después de confirmar su identidad.
4. Si no aparece, revise la escritura y los filtros antes de crear un registro nuevo.
5. No cree duplicados para resolver un error de búsqueda.

### Registrar una operación

1. Verifique el paciente, la cuenta, el tipo de ingreso y la sede.
2. Seleccione el servicio, insumo, estudio o acción correspondiente.
3. Revise cantidades, unidades y observaciones.
4. Compruebe el resumen antes de guardar, procesar, cerrar o confirmar.
5. Espere el mensaje de resultado.
6. Si la operación genera comprobante, orden, documento o movimiento, compruebe que se haya generado y que corresponda al paciente correcto.

### Fechas, horas y sedes

Las fechas de operación se calculan desde la fecha del servidor configurado para la instalación. La fecha del equipo cliente puede no coincidir. Compruebe siempre la fecha que aparece en el módulo y seleccione la sede o área correcta antes de registrar movimientos.

En inventario, un movimiento afecta a una sede concreta. No suponga que el stock consolidado equivale al stock disponible en una sede específica.

### Dinero y pagos

- Compruebe la moneda, tasa de cambio, método de pago, monto recibido y vuelto antes de confirmar.
- Diferencie un pago registrado de una cuenta cerrada o liquidada.
- No registre un pago como sustituto de una anulación del servicio.
- Si hay saldo pendiente, revise el mensaje y el flujo de compromiso de pago o garantía que corresponda.
- Los métodos de pago y permisos disponibles pueden variar por configuración.

### Anulaciones y correcciones

Una anulación puede afectar cuentas, pagos, inventario, caja y auditoría. Antes de confirmar:

1. Compruebe que seleccionó el registro correcto.
2. Lea el motivo o confirmación requerida.
3. Solicite autorización del supervisor o administrador cuando el sistema la exija.
4. Verifique el estado final y el registro de auditoría.
5. No repita la operación si la pantalla quedó esperando; primero consulte si la acción ya se aplicó.

Anular un pago no significa que un medicamento o material entregado deba regresar al inventario. La devolución de inventario corresponde a la anulación o reversión del consumo/servicio según el procedimiento autorizado.

## 5. Protección de la información

El sistema contiene datos personales, clínicos y financieros.

- Consulte únicamente pacientes necesarios para su función.
- No comparta por mensajería capturas de pantalla con cédulas, teléfonos, diagnósticos, saldos o datos de cuentas.
- No descargue reportes a equipos compartidos sin autorización.
- No deje expedientes ni sesiones abiertas al abandonar el puesto.
- No modifique datos clínicos o financieros para corregir un error fuera del flujo autorizado.
- Al reportar un incidente, use el identificador de cuenta, orden o movimiento; evite adjuntar datos sensibles cuando no sean necesarios.

## 6. Qué hacer cuando una opción no aparece

La ausencia de un menú puede deberse a:

- Rol equivocado o alias heredado.
- Permiso no asignado al rol o al usuario.
- Menú filtrado por el rol.
- Sede o área no configurada.
- Función disponible solo para otro perfil.

No solicite el rol Admin como solución. Pida al administrador que revise la matriz de permisos y el acceso que corresponde a la tarea. Si el Backend rechaza la operación, el usuario no debe intentar saltar esa validación.

## 7. Cómo reportar un problema

Incluya:

- Módulo y pantalla.
- Fecha y hora aproximadas.
- Rol con el que inició sesión.
- Acción que estaba intentando realizar.
- Identificador del registro (cuenta, cita, orden, factura o movimiento).
- Mensaje exacto que mostró el sistema.
- Pasos mínimos para reproducirlo.

No envíe contraseñas, tokens, información bancaria completa ni capturas con datos de pacientes sin autorización.

## 8. Cerrar sesión

Utilice el botón de salida del panel inferior. En equipos compartidos, cierre sesión al terminar el turno y cierre también la pestaña del navegador.
