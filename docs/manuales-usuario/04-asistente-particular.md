# 04 — Manual de usuario: Asistente Particular

## 1. Objetivo del rol

Este perfil atiende el flujo de pacientes particulares: localizar o registrar pacientes, abrir una cuenta Particular, cargar los servicios correspondientes y completar la operación de facturación/pago según los permisos asignados.

## 2. Iniciar el flujo

1. Inicie sesión y confirme que el panel lateral muestre Asistente Particular.
2. Abra **Gestión de Órdenes → Particular**.
3. Seleccione el tipo de ingreso Particular cuando el sistema lo solicite.
4. Busque al paciente por cédula o nombre.

Si el paciente existe, selecciónelo y confirme que la cédula y el nombre coincidan. Si no existe, utilice el formulario de registro. Complete como mínimo los campos obligatorios indicados en pantalla y verifique la fecha de nacimiento y los medios de contacto.

No registre un paciente nuevo si el mismo registro existe con otra escritura: solicite ayuda para localizarlo.

## 3. Confirmar los datos de admisión

Antes de cargar servicios, revise:

- Identidad del paciente.
- Tipo de ingreso Particular.
- Datos de contacto y, si aplica, responsable o trabajador titular/dependiente.
- Médico y especialidad, cuando el servicio los requiera.
- Fecha y condiciones de atención.

Si el paciente no es el titular de un convenio, no debe utilizar un convenio ajeno para continuar el flujo Particular.

## 4. Agregar servicios

1. Utilice el buscador del catálogo para localizar el servicio por código o nombre.
2. Revise la descripción y seleccione el servicio correcto.
3. Si el servicio necesita especialidad o médico, complete esos datos.
4. Introduzca la cantidad indicada.
5. Compruebe que el servicio aparezca en el carrito.
6. Repita para los demás servicios.
7. Revise el resumen y elimine únicamente los elementos agregados por error antes de confirmar.

### Consulta de una especialidad

Cuando una especialidad tenga una consulta predeterminada, el sistema debe proponerla. Si aún no existe una vinculación, la pantalla puede solicitar seleccionar la consulta del catálogo y ofrecer guardar esa relación como predeterminada. Seleccione solo la opción que corresponda al acto médico real. No elija un servicio parecido para salir del paso; solicite al administrador que revise el catálogo si no existe una consulta apropiada.

### Medicamentos o paquetes compuestos

Al cargar un medicamento/kit compuesto, revise que se trate del código correcto. El consumo de inventario depende de la receta BOM configurada para ese código. Si el producto no coincide con lo solicitado o el catálogo no muestra los componentes esperados, detenga la operación y comuníquelo al responsable de catálogo/inventario.

## 5. Revisar el total y registrar el pago

1. Compruebe los servicios y cantidades del carrito.
2. Revise los totales y la moneda.
3. En el módulo de pago, seleccione el método realmente recibido.
4. Introduzca el monto y referencia que correspondan.
5. Revise el saldo restante y el vuelto si aplica.
6. Registre cada método por separado cuando exista pago mixto.
7. Confirme la liquidación únicamente después de verificar la información.

Si el sistema presenta un saldo pendiente, revise el mensaje y utilice el procedimiento institucional de compromiso de pago o garantía cuando esté habilitado. No registre un pago ficticio para completar el cierre.

## 6. Finalizar y entregar documentos

Al completar el flujo, revise la pantalla de confirmación. Según la operación puede disponer de documentos de compromiso, garantía o comprobantes de pago.

1. Genere o imprima el documento requerido.
2. Compruebe nombre, cédula, cuenta e importes.
3. Entregue el documento al paciente o responsable por el canal institucional.
4. Compruebe que la cuenta aparezca en el expediente de facturación.

## 7. Citas y consultas posteriores

El rol tiene permiso predeterminado de consulta del Control de Citas. Puede revisar citas según la visibilidad configurada. Los permisos de administración, atención y cancelación de citas no están incluidos en el conjunto predeterminado de este rol.

## 8. Límites y errores frecuentes

- No facture por Seguro, Hospitalización o Emergencia desde el rol Particular.
- No cambie la tasa de cambio.
- No anule una cuenta o pago por iniciativa propia.
- No reutilice la cuenta de otro paciente.
- Si falta un servicio, solicite revisar el catálogo; no elija un código aproximado.
- Si la cuenta no aparece al buscar, revise fecha y filtros antes de abrir otra.
