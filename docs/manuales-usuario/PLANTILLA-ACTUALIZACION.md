# Plantilla de actualización de guía de usuario

Utilice esta plantilla cuando una modificación del sistema cambie el comportamiento que ve o ejecuta una persona usuaria.

## Datos del cambio

- **PR / incidencia:**
- **Módulo:**
- **Pantalla o ruta:**
- **Rol o roles afectados:**
- **Tipo de cambio:** alta de función / cambio de flujo / validación / permiso / reporte / documento / anulación / otro.
- **Fecha:**

## Qué debe actualizarse

### 1. Antes del cambio

Describa en una o dos frases cómo se realizaba la tarea y cuál era su limitación.

### 2. Después del cambio

Indique qué cambió para el usuario, en qué pantalla lo verá y qué comportamiento debe esperar.

### 3. Procedimiento actualizado

1. Primer paso.
2. Segundo paso.
3. Validación que debe realizar.
4. Resultado esperado.

### 4. Permisos y límites

- Permiso nuevo o retirado:
- Rol que puede ejecutar la acción:
- Acción que sigue reservada a otro rol:
- Mensajes de error que pueden aparecer:

### 5. Pruebas de aceptación

- [ ] El rol correcto ve la opción.
- [ ] Un rol sin permiso no puede ejecutar la operación.
- [ ] El flujo funciona con datos de prueba.
- [ ] El resultado o comprobante es correcto.
- [ ] La guía del rol afectado fue actualizada.
- [ ] El índice y la matriz se actualizaron si corresponde.

## Criterio de cierre

El PR funcional no se considera documentalmente completo hasta que:

- La guía del usuario afectado describe el nuevo flujo.
- La matriz de roles se actualiza si cambió el acceso.
- Se eliminaron instrucciones obsoletas.
- La descripción del PR indica cuáles guías se modificaron.

No incluir contraseñas, tokens, cédulas, nombres reales de pacientes ni capturas con información clínica o financiera.
