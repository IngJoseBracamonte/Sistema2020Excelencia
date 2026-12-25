# Roles heredados y equivalencias

Esta lista evita confundir nombres históricos del Frontend con los roles base que crea el inicializador de Identity.

| Nombre encontrado | Estado / equivalencia | Recomendación |
|---|---|---|
| Administrador | Alias reconocido de Admin en las constantes de autorización y en el Frontend. | Utilizar Admin para nuevas cuentas, salvo compatibilidad con una instalación existente. |
| Asistente Seguro | Alias reconocido por constantes y Frontend para Asistente de Seguros. | Para nuevas cuentas utilizar Asistente de Seguros. |
| Asistente RX | Rol base creado por Identity. | Usar su guía específica. |
| RX | Nombre heredado reconocido por el helper del Frontend para la estación RX. | No crear sin validar la autorización del Backend y los claims. |
| Asistente de Tomografía | Rol base creado por Identity. | Usar su guía específica. |
| Hospitalario | Nombre heredado reconocido por un helper del Frontend, pero no es uno de los roles base creados por Identity. | Usar Asistente Hospitalario para nuevas cuentas; validar autorización del Backend antes de migrar usuarios existentes. |
| Emergencia | Nombre heredado reconocido por un helper del Frontend, pero no es uno de los roles base creados por Identity. | Usar Asistente de Emergencia para nuevas cuentas; validar autorización del Backend. |
| Farmacia | Reconocido por el Frontend como parte del grupo RX en algunos helpers; no es un rol base creado por Identity ni equivale automáticamente a Supervisor de Inventario. | Definir permisos y acceso al módulo de farmacia/inventario con el administrador antes de crear cuentas. |
| Asistente de Seguros | Rol base creado por Identity. | Usar su guía específica. |
| Cajero | Rol base creado por Identity. | Consultar la limitación de navegación descrita en su guía y en la matriz de permisos. |

## Diferencias importantes entre Frontend y Backend

El Frontend tiene helpers que reconocen cadenas como RX, Farmacia, Hospitalario y Emergencia. El Backend protege algunos controladores con listas explícitas de roles, por ejemplo PersonalQuirurgico. Un alias reconocido por el Frontend no garantiza que el servidor acepte esa identidad en todas las operaciones.

Antes de convertir un usuario heredado:

1. Revise el nombre exacto del rol en Identity.
2. Revise los claims de permisos del rol y del usuario.
3. Revise las políticas de autorización del controlador que usa el módulo.
4. Compruebe el menú con una cuenta de prueba.
5. Ejecute una prueba de lectura y otra de operación permitida.
6. Registre la equivalencia aprobada y actualice esta tabla.

No reasigne usuarios de Farmacia a Admin o Supervisor como solución rápida.
