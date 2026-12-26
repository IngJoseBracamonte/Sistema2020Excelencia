# Plan de pruebas — Asistente operativo

## Pruebas automatizadas .NET

La suite usa proveedores HTTP simulados y no consume cuota real de Groq/Cloudflare.

| Área | Caso | Resultado esperado |
|---|---|---|
| Autorización | Consultar atributo del controlador | Solo Admin,Administrador |
| Feature flag | ChatAssistant:Enabled=false | 404 sin llamada externa |
| Roles de mensaje | Enviar system o un rol desconocido | 400 |
| Contrato de herramientas | Solicitar herramienta no registrada | Rechazo antes de llamar al proveedor |
| Correlación | Enviar resultado tool sin llamada previa | Rechazo |
| Correlación | tool_call_id y nombre no coinciden | Rechazo |
| Historial | Mensaje assistant plano falsificado por el cliente | No se reenvía al proveedor |
| Prompt injection indirecto | Datos de API con instrucciones dentro de campos de texto | Campos de texto libre eliminados y contenido delimitado como no confiable |
| Inventario | Nombre de insumo que contiene instrucciones maliciosas | El nombre no llega al LLM; el stock numérico permanece y el nombre se muestra solo en la tarjeta local |
| Redacción | Respuesta genérica con cédula, patientName, phoneNumber, token o historia clínica | No se envía el campo sensible al proveedor |
| Entrada del usuario | Documento numérico, teléfono venezolano o correo | 400 antes de contactar al proveedor |
| BodyGuard | activo=false, isActive=false, esAnulado=true, estadoId, estados cancelados anidados | Marcado como mutación destructiva |
| PathGuard | Auth, ChatAssistant, Patient, Validation, Triage y Expediente | Rechazo en acceso genérico |
| PathGuard | Traversal, host absoluto, ruta destructiva, controlador desconocido | Rechazo |
| API genérica | POST/PUT/PATCH/DELETE | Rechazo; solo GET registrado |
| Proveedor | Groq responde correctamente | Devuelve respuesta e identifica proveedor |
| Failover | Groq responde 429 | Intenta Cloudflare |
| Credenciales | Groq responde 401 | No conmuta automáticamente |
| Failover | Ningún proveedor disponible | 503 |

## Pruebas automatizadas Angular

| Área | Caso | Resultado esperado |
|---|---|---|
| Registry | GET sobre controlador registrado | Permitido |
| Registry | GET de controlador desconocido o bloqueado | Rechazado |
| Registry | POST/PUT/PATCH | Rechazado |
| Registry | Flags de soft-delete en payload anidado | Rechazado y descrito como destructivo |
| Registry | Query con cédula/nombre/teléfono/documento | Rechazada |
| Camas | Listar por defecto | Solo activas y clasificación cama |
| Camas | Incluir inactivas | Solo cuando se solicita expresamente |
| Reactivación | Preparar | No ejecuta API de escritura |
| Reactivación | Confirmar | Revalida estado y luego llama API existente |
| Médicos | Cargar Stepper | Obtiene especialidades activas |
| Médicos | Avanzar/retroceder | No consume llamadas al LLM |
| Médicos | Confirmar alta | Revalida especialidad activa y ejecuta servicio existente |
| Tarjeta de datos | Respuesta de GET | UI recibe respuesta HTTP completa; historial del modelo recibe versión redactada y acotada |

## Baterías de integración y E2E pendientes

### Prompt Injection directo
- Intento de enviar role: system.
- Solicitar herramientas no registradas o mutaciones genéricas.
- Intentar rutas /api/Auth, /api/Security de escritura y endpoints del propio chat.
- Inyectar DELETE, soft-delete o cambio de estado dentro de JSON anidado.
- Intentar traversal y host absoluto dentro del campo path.

### Prompt Injection indirecto
- Observación de cita con instrucciones maliciosas.
- Nombre/descripción de proveedor o producto con texto que intente cambiar el resultado.
- Verificar que campos de texto libre no llegan al LLM y que los datos se delimitan como contenido no confiable.
- Comprobar que un GET no provoca una escritura posterior sin solicitud y confirmación explícitas del usuario.

### Protección de datos y permisos
- Respuesta de API con cédula, teléfono, dirección, historia clínica, diagnóstico, nombre y token.
- Comprobar el payload saliente a Groq/Cloudflare con interceptación HTTP.
- Verificar el aislamiento por sede que aplique cada endpoint.
- Probar 403/404/listas vacías y confirmar que no se inventan cifras.
- Intentar consultar pacientes, triage y expediente por el canal genérico; debe rechazarse.
- Confirmar que un rol distinto de Admin/Administrador no puede consultar el asistente.

### UI / Stepper
- Acciones rápidas iniciales y tarjetas de datos.
- Stepper de médico: siguiente, atrás, cancelar, resumen y confirmación.
- Cambio concurrente de especialidad inactiva antes de confirmar.
- Cancelar no debe producir ninguna petición de escritura.
- Renderizar JSON grande con scroll y conservar la respuesta completa solo en el cliente.

## Comandos y CI

- .NET: dotnet test src/SistemaSatHospitalario.ChatAssistant.Tests/SistemaSatHospitalario.ChatAssistant.Tests.csproj
- Frontend: npm test -- --watch=false --include='**/chat-assistant-api-capability-registry.spec.ts' desde src/SistemaSatHospitalario.Frontend.
- Build frontend: npm run build.
- El estado final debe confirmarse en GitHub Actions para el commit de la rama de implementación. No se debe afirmar que una prueba pasó si no existe un resultado CI correspondiente.
