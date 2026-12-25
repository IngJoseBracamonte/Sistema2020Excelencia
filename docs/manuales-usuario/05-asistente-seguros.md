# 05 — Manual de usuario: Asistente de Seguros

## 1. Objetivo del rol

Este perfil gestiona la admisión y facturación de pacientes cubiertos por una aseguradora o convenio. Su función es identificar correctamente el convenio, registrar la información del titular/dependiente cuando se solicite y cargar los servicios conforme a la cobertura autorizada.

El rol base creado por el sistema es **Asistente de Seguros**. Asistente Seguro es un nombre alternativo reconocido por algunos componentes; verifique con el administrador antes de crear cuentas con ese alias.

## 2. Abrir una cuenta por convenio

1. Inicie sesión y confirme el rol.
2. Abra **Gestión de Órdenes → Seguros**.
3. Busque al paciente por cédula o nombre.
4. Seleccione el paciente correcto o regístrelo si no existe.
5. Seleccione el tipo de ingreso Seguro y la modalidad de convenio.
6. Seleccione la aseguradora/convenio que corresponda.
7. Compruebe que el nombre del convenio y los datos de la cobertura sean correctos.

No seleccione una aseguradora por similitud de nombre. Si el convenio no está disponible, solicite al administrador que revise su alta y vigencia.

## 3. Verificar titular y beneficiario

Cuando el flujo muestre los datos del trabajador/titular:

1. Indique si el paciente es el titular o un dependiente.
2. Complete la identificación del titular.
3. Seleccione el parentesco correcto.
4. Verifique teléfono y datos de contacto.
5. Compruebe que la relación sea consistente con los documentos que presenta el paciente.

No registre al paciente como titular si no corresponde.

## 4. Cargar servicios y estudios

1. Seleccione los servicios del catálogo relacionados con la atención.
2. Verifique especialidad, médico y cantidades cuando corresponda.
3. Revise las tarifas que el sistema presenta para ese convenio.
4. Compruebe que el carrito contenga solo los servicios solicitados.
5. Revise las sugerencias o servicios referidos antes de aceptarlos.
6. Si falta un servicio, no sustituya por uno de descripción aproximada; solicite actualizar el catálogo o la vinculación.

Para imagenología, complete la información adicional de zona o región anatómica cuando el sistema la solicite.

## 5. Revisar y completar documentos

Al finalizar el flujo de Seguro, el sistema puede ofrecer documentos de conformidad, compromiso de pago o garantía según el convenio y la configuración institucional.

1. Compruebe nombre del paciente, cédula, titular, aseguradora y cuenta.
2. Revise los conceptos, importes y condiciones.
3. Complete los campos de responsable, fiador, teléfono, dirección, plazo y cuotas solo cuando el documento los solicite y la información esté respaldada.
4. Genere el documento.
5. Verifique que el PDF corresponda al expediente correcto.
6. Entregue o archive según el procedimiento administrativo del centro.

No prometa cobertura ni autorización que no conste en la documentación o en la configuración de la aseguradora.

## 6. Consultas y seguimiento

El rol tiene acceso predeterminado a:

- Consulta del Control de Citas.
- Reporte de Cuentas por Cobrar.
- Expediente de Facturación.

Utilice los filtros de fecha, paciente, aseguradora y estado para localizar las cuentas. Una cuenta pendiente, parcial o cobrada debe conservar su estado real; no modifique pagos para que el reporte aparezca liquidado.

## 7. Límites del rol

Los permisos predeterminados permiten la facturación por convenio, no el flujo Particular. No se asignan por defecto permisos de cancelar facturación, administrar catálogo, cambiar la tasa o administrar usuarios.

Si requiere una excepción, solicite autorización y asignación explícita de permisos al administrador. No use otra cuenta para completar una operación.
