# 03 — Manual de usuario: Cajero

## 1. Objetivo del rol

El rol Cajero tiene permisos predeterminados para ver el panel, consultar/crear facturación particular, consultar el control de citas y revisar el expediente de facturación. No tiene asignados por defecto permisos de cancelación, facturación por convenio ni administración de usuarios.

## 2. Antes de operar

1. Inicie sesión con su propio usuario.
2. Compruebe que el rol mostrado sea Cajero.
3. Confirme la fecha operativa y que los datos correspondan a la sede donde trabaja.
4. Si no aparece el menú de trabajo esperado, consulte la sección **Limitación conocida del rol Cajero** al final de esta guía.

## 3. Flujo de facturación particular

Cuando la opción de facturación esté visible y habilitada para su cuenta:

1. Abra Gestión de Órdenes → Particular o el acceso de facturación que le proporcione la instalación.
2. Busque al paciente por cédula o nombre.
3. Verifique identidad y datos de contacto antes de continuar.
4. Seleccione el tipo de ingreso Particular.
5. Seleccione los servicios autorizados del catálogo.
6. Compruebe cantidades, médico, especialidad y precio.
7. Revise el carrito/resumen antes de confirmar.
8. Registre el pago con el método y monto realmente recibido.
9. Revise vuelto, saldo y documentos que el sistema genere.
10. Finalice el flujo y compruebe que la cuenta aparezca en el expediente correspondiente.

El permiso predeterminado es para el flujo Particular. No seleccione Seguro/Convenio, Hospitalización o Emergencia salvo que la administración haya configurado expresamente su cuenta para ello.

## 4. Caja y cierre propio

La pantalla **Recaudación** presenta el detalle por método de pago y el cierre de caja diaria. Cuando su caja esté abierta y la pantalla permita el cierre:

1. Compare el total del sistema con el conteo físico.
2. Declare cada método por separado.
3. Revise los importes recibidos, vueltos y netos.
4. Compruebe cualquier diferencia antes de cerrar.
5. Confirme el cierre y guarde/descargue el reporte personal si está disponible.

La apertura manual, consolidación total, cierre forzado e historial administrativo están protegidos para Admin/Administrador. Si necesita abrir una caja o corregir un cierre, solicite la intervención de Admin.

## 5. Consultas permitidas

Puede utilizar el expediente de facturación para buscar pacientes y cuentas en los rangos habilitados. Revise el paciente correcto antes de imprimir o compartir un documento.

## 6. Limitación conocida del rol Cajero

El repositorio crea el rol Cajero y le asigna claims de facturación particular, pero los helpers actuales del Frontend no lo agrupan igual que Asistente Particular y Asistente de Seguros. En consecuencia, algunas opciones pueden no aparecer en el menú aunque los claims de la cuenta incluyan Facturacion.View o Facturacion.Create.

Si ocurre:

- No solicite ni utilice una cuenta Admin.
- No cambie por su cuenta el rol.
- Informe al administrador que la cuenta usa el rol Cajero y que el menú no muestra el flujo requerido.
- El administrador debe revisar el mapeo de navegación y permisos; el equipo de desarrollo debe corregir la discrepancia en el código.

Esta nota es una limitación detectada en el código, no un paso de trabajo que deba resolver el cajero.
