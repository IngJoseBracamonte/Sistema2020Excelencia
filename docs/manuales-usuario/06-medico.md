# 06 — Manual de usuario: Médico

## 1. Objetivo del rol

El rol Médico dispone de permisos predeterminados para consultar el Control de Citas, atender citas y consultar órdenes. Su trabajo dentro del sistema está relacionado con la agenda y la atención asignada, no con la administración financiera ni de usuarios.

## 2. Comprobar el acceso

1. Inicie sesión con su usuario personal.
2. Confirme que el rol mostrado sea Médico.
3. Revise el Panel de Control.
4. Verifique con el administrador cuál es el acceso habilitado para el Control de Citas y las órdenes de su especialidad.

### Limitación de navegación conocida

La ruta de Control de Citas existe y el rol Médico tiene los permisos Citas.ViewControl y Citas.Atender en la configuración predeterminada. Sin embargo, el menú lateral actual agrupa ese enlace dentro de Reportes Operativos, grupo que no incluye explícitamente Médico. Por ello, el enlace puede no aparecer aunque el usuario tenga los claims.

Si no ve el acceso, informe al administrador para que valide el menú y los permisos. No utilice una cuenta administrativa ni intente realizar operaciones desde una URL no autorizada.

## 3. Revisar el Control de Citas

Cuando el acceso esté habilitado:

1. Abra Control de Citas.
2. Seleccione la fecha de atención.
3. Busque por nombre, cédula o médico.
4. Revise la lista agrupada o plana.
5. Confirme que el paciente y la cita correspondan a su agenda.
6. Abra los datos asociados a la atención antes de marcarla como atendida.

La acción **Marcar Atendida** debe utilizarse solo después de confirmar que la atención ocurrió. No marque una cita como atendida para limpiar pendientes ni modifique una cita de otro médico sin autorización.

## 4. Órdenes y estudios

El permiso de consulta de órdenes permite revisar las órdenes RX/Tomografía que la configuración exponga. Compruebe:

- Identificación del paciente.
- Estudio solicitado.
- Fecha y estado de la orden.
- Informe o resultado asociado, cuando el sistema lo muestre.

El procesamiento técnico de un estudio corresponde al personal RX o Tomografía autorizado. El médico debe registrar o consultar la información clínica que le corresponda, sin alterar el flujo del operador de imagenología.

## 5. Reglas de documentación clínica

- Registre información clínica veraz, pertinente y vinculada al paciente correcto.
- Revise la identidad antes de guardar.
- No complete datos clínicos por otra persona.
- No use el usuario de otro médico.
- No cambie montos, pagos, tasas ni datos de inventario.
- Si observa una discrepancia, comuníquela con el identificador de la cita o cuenta.

## 6. Límites del rol

Los permisos predeterminados no incluyen administración de catálogo, configuración financiera, gestión de usuarios, anulación de facturación ni administración de caja. Solicite al administrador cualquier acceso adicional que esté justificado por su función.
