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
| Entrada del usuario | Número de factura/recibo aunque tenga solo 4–6 dígitos | 400 antes de contactar al proveedor; se debe usar el Stepper local |
| Auditoría | Identidad Admin GUID válida y acción CHAT_QUERY permitida | Escribe AuditLog solo con GUIDs, fecha/rango, conteo y estado |
| Auditoría | Identidad no GUID, acción desconocida o fallo de escritura | La consulta no devuelve datos sensibles (fallo cerrado) |
| Auditoría | Revisar NewValue/OldValue | No aparecen cédula, nombre, teléfono, descripción, diagnóstico ni montos |
| Auditoría | Verificar IPAddress | Se guarda la IP de conexión como dato de trazabilidad |
| Kardex | Devolución y ajuste positivo/negativo | Devolución y ajuste positivo suman; ajuste negativo resta, igual en Kardex y consulta diaria |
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


## Consultas específicas locales — pruebas adicionales

| Área | Caso | Resultado esperado |
|---|---|---|
| Detección local | "Facturación de cédula V-12345678 hoy" | Identifica intención/cédula en el navegador, abre Facturación de paciente y no llama a \`/api/ChatAssistant/chat\` |
| Detección local | "Consultar factura 00452" / "ítems recibo REC-2026-00125" | Extrae referencia, ejecuta la API local y no envía el número a Groq/Cloudflare |
| Detección local | Documento sin intención reconocida | Bloquea el mensaje en el navegador; no lo agrega al historial LLM |
| Detección local | Pregunta general sobre producto o médico | Abre el Stepper correspondiente localmente |
| API 1 | Paciente sin coincidencia | \`encontrado=false\`, auditoría con cero recursos y sin PII |
| API 1 | Paciente ambiguo | 409 sin elegir paciente automáticamente |
| API 1 | Cuenta activa, facturada y anulada | Solo incluye las no anuladas y conserva estado/fechas correctos |
| API 1 | Ítems cargados hoy vs cuenta acumulada | KPI del día solo suma detalles del día; acumulado suma la cuenta |
| API 1 | Convenio, particular y responsable de ingreso | Devuelve modalidad correcta, solo al usuario Admin autenticado |
| API 2 | Stock inicial + movimientos del día | Saldo inicial/final concuerda con los movimientos registrados y Kardex |
| API 2 | Devolución, transferencia y ajuste positivo/negativo | Clasificación compartida entre Kardex y consulta diaria |
| API 2 | Filtro por sede | Movimientos, stock y consumos se limitan a la sede seleccionada |
| API 2 | Consumos BOM/directos | Los consumos registrados para el insumo aparecen con paciente, servicio y cantidad |
| API 3 | Recibo de paciente | Presenta cabecera y detalles de la cuenta vinculada |
| API 3 | Factura CxP | Presenta proveedor, estado, total, abonado, saldo y entradas trazadas por orden |
| API 3 | Coincidencia paciente y compra | Lista opciones GUID/tipo para que el usuario elija; no selecciona por orden |
| API 4 | Citas atendidas, pendientes y canceladas | Cuenta y separa cada estado; solo atendidas suman al total de honorarios atendidos |
| API 4 | Asignación de varios médicos | Usa monto asignado al médico consultado, sin duplicar los detalles emparejados |
| API 4 | Honorario detalle/base | Prioriza asignado, luego honorario del detalle, luego base del médico |
| API 4 | Servicios técnicos adicionales | Incluye realizados con médico responsable sin duplicar citas ya relacionadas |
| UI | Cuatro botones de consultas específicas | Siempre disponibles en el chat, con validación y fecha del servidor |
| UI | Resultados específicos | Tarjetas multi-sección legibles, no JSON crudo |
| UI | Factura ambigua | Cada coincidencia se puede abrir con una acción local |
| UI | Botones de navegación | Abren cuenta, expediente, Kardex, stock, CxP, Control Citas y honorarios |

## Limitaciones que deben verificarse en UAT

- La factura de compra no conserva costo unitario histórico por línea en los movimientos actuales. La UI debe etiquetar el costo del catálogo como referencia, no como valor exacto de compra.
- El esquema asocia las líneas de servicio a la cuenta, no a cada recibo individual. La consulta de recibo devuelve los detalles de la cuenta vinculada; no debe presentarse como una reconstrucción fiscal de las líneas históricas del recibo.
- El saldo inicial depende de que el historial de movimientos esté completo. Los ajustes físicos que no se registraron en Kardex no se pueden reconstruir.
- Auditoría guarda IP como trazabilidad de conexión. Aunque el payload de auditoría no incluye PII clínica del paciente, la IP puede considerarse dato identificable y debe tener acceso/retención protegidos.


## Pruebas adicionales de privacidad, catálogo y proveedores (2026-12-27)

| Área | Caso | Resultado esperado |
|---|---|---|
| Redacción de nombres | Nombre exacto del paciente con acentos/mayúsculas diferentes | Sustituido por `[NOMBRE_REDACTADO]` antes de enviar al proveedor |
| Redacción de nombres | Nombre parcial dentro de otra palabra o nombre no registrado | No se altera por coincidencia parcial |
| Redacción de nombres | Mensaje `user` o contenido `tool` contiene un nombre conocido | El proveedor no recibe la cadena del nombre |
| Redacción de nombres | BD no disponible al refrescar el directorio | Solicitud falla cerrada; no se envía texto original al proveedor |
| Autorización | Leer metadata de `ChatAssistantDataController` | `[Authorize(Roles = "Admin,Administrador")]` en el controlador |
| Autorización PDF | Registrar futura ruta PDF dentro de controlador de datos | Hereda Admin/Administrador; no se permite `[AllowAnonymous]` |
| Catálogo | Conteo de macrodominios y consultas | Exactamente 8 dominios y 34 consultas únicas |
| Catálogo documental | Tipos del listado de documentos | Enum cerrado de seis tipos: corte, recibo, compromiso, garantía, conformidad y lote CxC |
| Catálogo | Enviar consulta o dominio no enumerado | Rechazo antes de consultar BD |
| Groq | Presupuesto de generación | Envía `max_completion_tokens`, default 4096 |
| Cloudflare | Presupuesto de generación | Envía `max_tokens`, default 4096 |
| Token limit | Configurar un valor fuera de 512–4096 | El backend limita el valor a ese rango |

**Límites conocidos:** la comparación de nombre se realiza contra `NombreCorto` y requiere coincidencia de nombre completo, pares nombre-apellido en ambos órdenes y tokens individuales conocidos; no detecta apodos no almacenados, errores ortográficos ni alias no registrados. Por eso el modelo no debe usarse como buscador autónomo de pacientes. El redactor consulta la proyección actual de nombres directamente en la base de datos por cada solicitud, por lo que no depende de una caché de nombres desactualizada.

El catálogo de 34 consultas se valida como contrato, pero no debe habilitarse en Tools JSON hasta completar sus endpoints y sus pruebas. Los resultados de las consultas específicas deben permanecer en la UI local y nunca agregarse a `modelMessages`.

## Casos de escalera de modelos (actualización 2026-12-27)

| Caso | Respuesta del proveedor | Resultado esperado |
|---|---|---|
| Groq primario | 200 | Se devuelve la respuesta de `openai/gpt-oss-120b` |
| Groq primario | 429 por minuto | Enfría el primario y prueba `openai/gpt-oss-20b` |
| Groq primario | Cuota diaria agotada | No llama al fallback de Groq; pasa directamente al primario de Cloudflare |
| Groq fallback | 200 | Respuesta desde el modelo ligero de Groq |
| Groq primario + fallback | Ambos con error recuperable | Abre breaker de Groq y pasa a Cloudflare |
| Cloudflare primario | 429 recuperable | Enfría el primario y prueba `@cf/openai/gpt-oss-20b` |
| Cloudflare fallback | 200 | Respuesta desde el modelo de emergencia |
| Cloudflare primario + fallback | Ambos con error recuperable | Abre breaker de Cloudflare |
| Groq o Cloudflare | 401/403 | No repetir con otro modelo del mismo proveedor por credenciales inválidas |
