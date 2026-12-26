# 11 — Manual de usuario: Farmacia y perfiles heredados relacionados

## 1. Estado del rol Farmacia

Farmacia aparece en los helpers de roles del Frontend, pero no forma parte de los diez roles que crea el inicializador de Identity. Algunos helpers lo reconocen como operador de imagenología/RX, y existe una comprobación específica de Farmacia; eso no significa que reciba automáticamente permisos de inventario o de facturación.

Esta guía aplica únicamente a cuentas Farmacia que hayan sido creadas y autorizadas expresamente por el administrador.

## 2. Acceso visible

Cuando el rol está reconocido por el Frontend y cuenta con los permisos requeridos, puede mostrarse el acceso a Órdenes RX. La autorización real de la API prevalece sobre el menú.

1. Inicie sesión y confirme que el rol mostrado sea Farmacia.
2. Compruebe qué opciones aparecen.
3. Si el trabajo asignado es revisar órdenes RX, siga los pasos de [Asistente RX](07-asistente-rx.md).
4. Si el trabajo asignado es dispensación, despacho o control de inventario, solicite al administrador la guía y los permisos específicos que correspondan al proceso implantado en su sede.

No suponga que el nombre Farmacia habilita Stock por Sedes, compras, recepción o Kárdex.

## 3. Buenas prácticas de inventario

Cuando la cuenta tenga un acceso autorizado a un proceso de inventario:

- Compruebe insumo, código, presentación y unidad.
- Confirme la sede de origen y destino.
- Registre las cantidades reales.
- Documente el motivo de cada movimiento.
- Compruebe el movimiento en el Kárdex después de registrar la operación.
- Para medicamentos compuestos, revise el código del producto y su receta BOM; no cree ni cambie componentes sin aprobación del responsable de catálogo/inventario.

La existencia de un botón o de un rol llamado Farmacia no sustituye la autorización del Backend.

## 4. Perfiles heredados

| Nombre de cuenta/rol | Cómo interpretarlo |
|---|---|
| RX | El Frontend lo reconoce en el helper de órdenes RX; comprobar autorización del Backend. |
| Hospitalario | El Frontend lo reconoce como perfil hospitalario; no es uno de los roles base. Usar Asistente Hospitalario para nuevas cuentas. |
| Emergencia | El Frontend lo reconoce como perfil de emergencia; no es uno de los roles base. Usar Asistente de Emergencia para nuevas cuentas. |
| Asistente Seguro | Alias reconocido en algunos componentes para Asistente de Seguros. |
| Administrador | Alias de Admin. |

Antes de modificar un usuario heredado, el administrador debe verificar rol exacto, claims del usuario, claims del rol y políticas de los controladores. No sustituya un alias por Admin o Supervisor para conseguir acceso.

## 5. Si falta una opción

Envíe al administrador el nombre exacto del rol, el menú que espera utilizar y la tarea que necesita ejecutar. Solicite revisar la matriz de permisos y las políticas del Backend. No utilice una cuenta compartida ni una cuenta con permisos superiores.
