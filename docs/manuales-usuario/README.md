# Manuales de usuario por rol — SAT Hospitalario

**Estado:** documentación propuesta basada en el código disponible en main.  
**Audiencia:** personal de admisión, caja, atención clínica, imagenología, inventario y administración.  
**Última revisión del contenido:** 24-12-2026.

Esta carpeta contiene instrucciones operativas separadas por el rol con el que se inicia sesión. No sustituye la capacitación clínica, financiera ni los protocolos internos del hospital.

## Guías disponibles

| Rol base | Guía |
|---|---|
| Admin / Administrador | [01 — Administración](01-administrador.md) |
| Supervisor | [02 — Supervisión](02-supervisor.md) |
| Cajero | [03 — Caja](03-cajero.md) |
| Asistente Particular | [04 — Admisión particular](04-asistente-particular.md) |
| Asistente de Seguros | [05 — Admisión por convenio/seguro](05-asistente-seguros.md) |
| Médico | [06 — Médico](06-medico.md) |
| Asistente RX | [07 — Rayos X](07-asistente-rx.md) |
| Asistente de Tomografía | [08 — Tomografía](08-asistente-tomografia.md) |
| Asistente Hospitalario | [09 — Hospitalización](09-asistente-hospitalario.md) |
| Asistente de Emergencia | [10 — Emergencia](10-asistente-emergencia.md) |
| Farmacia / roles heredados | [11 — Farmacia y equivalencias heredadas](11-farmacia-y-roles-heredados.md) |

Documentos transversales:

- [00 — Guía general de acceso y uso seguro](00-guia-general.md)
- [Matriz de roles y permisos predeterminados](MATRIZ-ROLES-PERMISOS.md)
- [Roles heredados y equivalencias](ROLES-HEREDADOS.md)
- [Plantilla para actualizar una guía cuando cambia el sistema](PLANTILLA-ACTUALIZACION.md)

## Qué roles se consideran oficiales

El inicializador de Identity crea estos diez roles base: Admin, Cajero, Supervisor, Asistente de Seguros, Médico, Asistente Particular, Asistente RX, Asistente de Tomografía, Asistente Hospitalario y Asistente de Emergencia.

Administrador es un alias reconocido para Admin. Otros nombres presentes en el Frontend o en constantes (Asistente Seguro, RX, Hospitalario, Emergencia, Farmacia) se explican en [Roles heredados y equivalencias](ROLES-HEREDADOS.md). No se debe crear un usuario nuevo con un alias sin comprobar antes la autorización del Backend.

## Cómo interpretar estas guías

1. **El rol define la función principal**, pero el acceso efectivo también depende de permisos asignados al rol y directamente al usuario.
2. **El menú puede ocultar o mostrar opciones** según el rol y sus permisos. Que una ruta exista no significa que el usuario tenga autorización para ejecutar todas sus operaciones.
3. **La autorización del servidor prevalece.** Si una acción devuelve “No autorizado” o “Acceso denegado”, no se debe intentar saltar la restricción entrando por una URL directa.
4. Los permisos pueden ser personalizados. La matriz representa la configuración predeterminada declarada por el inicializador para los usuarios de ejemplo, no una promesa de que todas las cuentas de producción tengan exactamente la misma configuración.
5. Los nombres de botones y secciones pueden variar ligeramente entre versiones. Cuando una opción no aparezca, revisar la guía de permisos y solicitar la validación del administrador.

## Regla para mantener la documentación junto con el sistema

**Toda modificación funcional que cambie una pantalla, permiso, paso de trabajo, validación, reporte, impresión, anulación o resultado visible debe revisar la guía del rol afectado en el mismo Pull Request.**

En cada PR que cambie comportamiento de usuario:

- Identificar el rol o roles afectados.
- Actualizar las instrucciones, precondiciones, advertencias y resultado esperado.
- Actualizar la matriz cuando cambien permisos predeterminados o controles de acceso.
- Añadir una captura nueva solo si es útil y no contiene datos reales de pacientes.
- En la descripción del PR, indicar “Guía actualizada: sí/no” y justificar cualquier “no”.
- Si aparece una función transversal, actualizar también 00-guia-general.md.

No se debe dar por terminada una función de usuario si el manual correspondiente quedó desactualizado.

## Alcance y limitaciones de esta primera versión

Las guías se redactaron contrastando rutas Angular, menú lateral, constantes de autorización, permisos definidos por el inicializador y componentes de cada módulo. Son una primera propuesta operativa; no se pudo validar visualmente cada flujo contra una base de datos de producción ni se dispone de capturas actuales de cada pantalla. Los puntos marcados como **verificar con administrador** o **limitación conocida** requieren validación en la instalación antes de convertirlos en un procedimiento definitivo.

Repositorio: [IngJoseBracamonte/Sistema2020Excelencia](https://github.com/IngJoseBracamonte/Sistema2020Excelencia).
