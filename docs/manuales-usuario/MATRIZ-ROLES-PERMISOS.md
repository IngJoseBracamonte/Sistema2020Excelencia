# Matriz de roles y permisos

Esta matriz resume los permisos iniciales que IdentityDbInitializer.BuildRoleDefaultPermissions() asigna a los usuarios semilla identificados por cada rol. El inicializador crea los roles, pero agrega esos permisos como claims directos de los usuarios semilla. En tiempo de inicio de sesión, JwtAuthService reúne tanto los claims del rol como los claims directos del usuario. Por eso el acceso efectivo depende de ambas fuentes y puede ser personalizado.

## Permisos funcionales

| Código | Significado |
|---|---|
| Permissions.Dashboard.View | Ver el panel de control. |
| Permissions.Facturacion.View | Consultar/entrar al flujo de facturación. |
| Permissions.Facturacion.Create | Crear operaciones/cargar servicios de facturación. |
| Permissions.Facturacion.Cancel | Acceso a acciones de cancelación sujetas a validaciones y autorización del servidor. |
| Permissions.Facturacion.Convenio | Flujo de facturación por seguro o convenio. |
| Permissions.Facturacion.Particular | Flujo de facturación particular. |
| Permissions.Citas.ViewControl | Ver el control de citas. |
| Permissions.Citas.Manage | Administrar citas. |
| Permissions.Citas.Cancel | Cancelar citas, sujeto a validaciones del servidor. |
| Permissions.Citas.Atender | Marcar/gestionar atención de citas. |
| Permissions.Reportes.ViewCxC | Consultar reportes de cuentas por cobrar. |
| Permissions.Reportes.ViewExpediente | Consultar el expediente de facturación. |
| Permissions.Reportes.ViewAudit | Consultar auditoría de cuentas. |
| Permissions.Reportes.ViewOrders | Consultar órdenes RX/Tomografía. |
| Permissions.Admin.AccessSettings | Acceso a opciones de configuración. |
| Permissions.Admin.ManageUsers | Administrar usuarios. |
| Permissions.Admin.ManageCatalog | Administrar catálogo de servicios. |
| Permissions.Admin.ManageMedicos | Administrar médicos y opciones relacionadas. |
| Permissions.Admin.ManageTasa | Administrar tasa de cambio. |

## Permisos iniciales de los usuarios semilla según su rol

| Rol base | Permisos predeterminados |
|---|---|
| Admin | Dashboard; Facturación View/Create/Cancel/Convenio/Particular; Citas ViewControl/Manage/Cancel/Atender; Reportes ViewCxC/ViewExpediente/ViewAudit/ViewOrders; Admin AccessSettings/ManageUsers/ManageCatalog/ManageMedicos/ManageTasa. |
| Cajero | Dashboard; Facturación View/Create/Particular; Citas ViewControl; Reportes ViewExpediente. |
| Supervisor | Dashboard; Facturación View/Create/Cancel/Convenio/Particular; Citas ViewControl/Manage/Cancel; Reportes ViewCxC/ViewExpediente/ViewAudit/ViewOrders; Admin AccessSettings/ManageCatalog/ManageMedicos. |
| Asistente de Seguros | Dashboard; Facturación View/Create/Convenio; Citas ViewControl; Reportes ViewCxC/ViewExpediente. |
| Médico | Dashboard; Citas ViewControl/Atender; Reportes ViewOrders. |
| Asistente Particular | Dashboard; Facturación View/Create/Particular; Citas ViewControl; Reportes ViewExpediente. |
| Asistente RX | Dashboard; Reportes ViewOrders; Citas ViewControl. |
| Asistente de Tomografía | Dashboard; Reportes ViewOrders. |
| Asistente Hospitalario | Dashboard; Reportes ViewExpediente; Citas ViewControl. |
| Asistente de Emergencia | Dashboard; Reportes ViewExpediente; Citas ViewControl. |

Los nombres de los permisos anteriores son los códigos de autorización; los nombres visibles en el menú pueden ser diferentes.

## Qué no debe inferirse de esta matriz

- No equivale a una lista universal de botones. Hay condiciones adicionales por rol, área, sede y estado del registro.
- Un permiso de lectura no autoriza a modificar, anular, liquidar o aprobar.
- Un usuario nuevo creado desde Configuración recibe el rol seleccionado, pero el flujo de creación no copia por sí solo los claims directos que el inicializador asignó a cada usuario semilla. El administrador debe validar los claims del rol y los permisos específicos del usuario antes de habilitar el trabajo.
- Inventario utiliza además reglas de rol en el Frontend (por ejemplo, perfil administrador/supervisor o nombre de rol relacionado con inventario); no existe un grupo completo de permisos de inventario en PermissionConstants.
- Los endpoints pueden exigir roles específicos adicionales. Un botón visible no garantiza que una llamada sea aceptada por el Backend.
- Los administradores y supervisores tienen diferencias importantes: por ejemplo, las operaciones de apertura, consolidación, forzar cierre y consulta administrativa de cajas están protegidas para Admin/Administrador en el controlador de caja.

## Observaciones de consistencia detectadas en el código

### Rol Cajero

El inicializador crea el rol Cajero y le asigna claims de facturación particular, pero los helpers del Frontend para el grupo administrativo y isCajero no incluyen explícitamente el rol independiente Cajero (este último agrupa Asistente Particular, Asistente de Seguros y Admin). Por eso el usuario Cajero puede tener claims y, aun así, no ver el mismo menú que los asistentes.

**Instrucción operativa:** si una cuenta Cajero no muestra la opción esperada, no se debe elevarla a Admin para resolverlo. Solicite validar el mapeo de navegación/permisos y corregirlo en el código.

### Rol Supervisor

El Frontend incluye Supervisor dentro de RoleGroups.Administrative, que se usa en el helper isAdmin. Algunas partes del menú pueden mostrar controles de aspecto administrativo; sin embargo, el Backend mantiene operaciones exclusivas de Admin/Administrador.

**Instrucción operativa:** si una acción de caja o configuración devuelve acceso denegado, no es un error del usuario. Solicite al Admin que realice la operación o que se revise la regla de autorización. No se debe prometer a Supervisor una operación que el Endpoint no permite.

## Administración de permisos

La pantalla **Configuración → Usuarios y Roles** permite revisar usuarios, roles y permisos cuando el perfil tiene acceso. El administrador debe:

1. Confirmar el rol correcto antes de cambiar permisos.
2. Revisar los permisos del rol y los permisos específicos del usuario.
3. Aplicar solo los permisos necesarios para la función.
4. Pedir al usuario que cierre sesión y vuelva a entrar para recibir un token actualizado.
5. Verificar la acción en la interfaz y, cuando corresponda, en el Backend.

No use permisos de Admin como solución genérica a una opción faltante.
