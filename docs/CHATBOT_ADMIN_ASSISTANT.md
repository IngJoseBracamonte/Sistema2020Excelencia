# Asistente operativo — Sistema2020Excelencia

## Estado y acceso

El asistente funciona como pasarela de IA entre la interfaz Angular y las APIs existentes del sistema. Actualmente está habilitado únicamente para los roles Admin y Administrador. Permanece desactivado por defecto.

La conversación no se persiste en la base de datos. Las acciones de negocio se ejecutan desde Angular con el JWT del usuario autenticado y siguen sujetas a la autorización y validaciones de cada API.

## Configuración

Configurar en el entorno de despliegue, nunca en el repositorio:

- ChatAssistant__Enabled=true
- ChatAssistant__Groq__ApiKey
- ChatAssistant__Groq__PrimaryModel (opcional; predeterminado openai/gpt-oss-120b)
- ChatAssistant__Groq__FallbackModel (opcional; predeterminado openai/gpt-oss-20b)
- ChatAssistant__Groq__MaxCompletionTokens (opcional; predeterminado 4096; rango 512–4096)
- ChatAssistant__Cloudflare__AccountId
- ChatAssistant__Cloudflare__ApiToken
- ChatAssistant__Cloudflare__PrimaryModel (opcional; predeterminado @cf/meta/llama-3.3-70b-instruct-fp8-fast)
- ChatAssistant__Cloudflare__FallbackModel (opcional; predeterminado @cf/openai/gpt-oss-20b)
- ChatAssistant__Cloudflare__MaxTokens (opcional; predeterminado 4096; rango 512–4096)

Las claves de modelo antiguas `ChatAssistant__Groq__Model` y `ChatAssistant__Cloudflare__Model` se conservan como compatibilidad si no se define `PrimaryModel`. El gateway usa la escalera Groq primario → Groq fallback → Cloudflare primario → Cloudflare de emergencia. Las claves API permanecen en el backend.

## Herramientas actualmente disponibles

| Herramienta | Función | Ejecución |
|---|---|---|
| list_beds | Consultar camas y habitaciones | GET local |
| reactivate_bed | Preparar reactivación de cama inactiva | Confirmación + API tipada |
| list_specialties | Consultar especialidades activas | GET local |
| list_doctors | Consultar médicos | GET local |
| create_doctor | Preparar alta de médico | Stepper local + validación + confirmación |
| get_module_overview | Indicadores agregados de pacientes, inventario, enfermería y CxC | GET local |
| execute_api_request | Consultar rutas registradas del sistema | Solo GET, con lista permitida |

Los resultados HTTP genéricos se muestran en tarjetas locales del chat. La respuesta completa permanece en memoria del navegador para usuarios autorizados; el contexto reenviado al proveedor se limita, recorta y elimina campos identificables, texto libre y secretos.

## Capacidad API registrada

El repositorio contiene 42 clases de controlador WebAPI en la rama de implementación. ApiCapabilityRegistry y ChatAssistantPolicyGuard registran capacidades de lectura para los controladores operativos compatibles.

Están completamente bloqueados Auth, ChatAssistant y ChatAssistantData como rutas genéricas. Las consultas directas a Patient, Validation, Triage y Expediente también permanecen bloqueadas en la herramienta genérica hasta disponer de búsquedas locales tipadas que no envíen criterios identificables al proveedor de IA. Security es solo lectura de auditoría.

La existencia de un controlador no significa que el asistente pueda adivinar su ruta, DTO o reglas. Las escrituras genéricas POST, PUT y PATCH están rechazadas. Las modificaciones deben exponerse como capacidades tipadas, con DTO conocido, validación, revalidación de catálogos y confirmación explícita.

## Normalización y recuperación del historial conversacional

El backend proyecta cada respuesta de Groq/Cloudflare al contrato mínimo que usa Angular: `role`, `content` y, cuando corresponde, `tool_calls` con sus campos permitidos. Se descartan metadatos propios del proveedor como `reasoning`, `reasoning_content`, `channel`, `refusal`, `executed_tools` y campos adicionales en las llamadas de herramientas.

Angular aplica una segunda proyección defensiva antes de guardar el mensaje del asistente en el historial local. Si falla una solicitud HTTP durante un turno, revierte los mensajes de modelo añadidos en ese turno para permitir reintentar sin reenviar una secuencia parcial o contaminada.

**Limitación actual:** esta corrección aún no sustituye el historial local por persistencia de conversaciones en servidor. La tabla/entidad de sesiones, el identificador de conversación y la reconstrucción íntegra del contexto desde la base de datos permanecen pendientes de una fase con migración y política de retención propias.

## Seguridad aplicada

1. Autorización de controlador limitada a Admin,Administrador.
2. Validación de herramientas en backend tanto para solicitudes del navegador como para respuestas del proveedor.
3. Correlación obligatoria entre una llamada tool_call_id previa y su resultado; no se aceptan resultados de herramientas huérfanos.
4. Se omite del contexto enviado al LLM el texto de respuestas anteriores recibido desde el navegador, porque no puede autenticarse como salida original del proveedor.
5. Las respuestas de herramientas se envuelven como <untrusted_api_data> y se instruye al modelo a tratarlas exclusivamente como datos.
6. execute_api_request valida prefijo, controlador, ruta y parámetros; bloquea traversal, rutas destructivas, Auth y endpoints clínicos identificables.
7. Las mutaciones genéricas están deshabilitadas. Los cambios tipados vuelven a validar datos de catálogo antes de ejecutarse.
8. El gateway rechaza patrones evidentes de documentos numéricos, números de factura/recibo, teléfonos venezolanos y correos en el texto de usuario antes de contactar al proveedor. Este control es heurístico y no identifica de forma fiable nombres aislados; para consultas personales se deben usar únicamente los flujos locales tipados.
9. BodyGuard detecta recursivamente flags de desactivación/anulación, EstadoId y variantes equivalentes como defensa adicional.
10. El resultado enviado al LLM elimina identificadores personales, historia clínica, diagnósticos, texto libre y secretos. Las tarjetas de respuesta se construyen con la respuesta HTTP original en el cliente.
11. La pasarela limita historial, longitud de mensajes y uso de proveedores, y no guarda conversaciones.

## Interfaz

Al abrir el chat se muestran acciones rápidas para camas, médicos e indicadores agregados. El alta de médico tiene un Stepper local de tres pasos:

1. Seleccionar una especialidad activa cargada desde la API.
2. Capturar nombre y honorario base.
3. Revisar el resumen y confirmar.

El Stepper no consulta al proveedor de IA al avanzar o retroceder. La API revalida la especialidad inmediatamente antes de guardar.

## Límites conocidos / trabajo pendiente

- No se habilitan búsquedas genéricas de pacientes ni consultas clínicas/expedientes desde el LLM. La consulta de facturación por cédula solo está disponible mediante el endpoint administrativo local descrito abajo; no se entrega su resultado al modelo.
- No existe todavía un Stepper de escritura para cada uno de los 11 dominios del plan. Cada capacidad debe incorporarse una a una después de verificar ruta, DTO, reglas de negocio y permisos del controlador.
- La matriz completa de botones contextuales por endpoint depende de contratos API reales; no se deben construir con rutas o campos inferidos.
- El acceso permanece limitado a Admin y Administrador. No se amplían roles a Caja o Enfermería hasta auditar explícitamente los Authorize y los campos que devuelve cada endpoint.
- La suite automatizada cubre los guards y los flujos existentes; las baterías manuales de integración y E2E se mantienen como pendientes de ambiente beta.

## Verificación

- .NET: dotnet test src/SistemaSatHospitalario.ChatAssistant.Tests/SistemaSatHospitalario.ChatAssistant.Tests.csproj
- Frontend: ejecutar la spec de ApiCapabilityRegistry y chat-assistant-tools.service.spec.ts mediante el runner Angular configurado en CI.
- Antes de habilitar en beta: validar que el workflow de GitHub Actions concluya correctamente y revisar en logs que ninguna respuesta íntegra con PII llegue a Groq/Cloudflare.


## Consultas específicas Zero-PII — nueva fase

Estas consultas se ejecutan directamente desde Angular hacia \`ChatAssistantDataController\` con el JWT del administrador. **La cédula, el número de factura, los datos de pacientes y las respuestas de estas cuatro consultas no se agregan a \`modelMessages\` ni se envían a Groq/Cloudflare.**

| Consulta | Endpoint local | Resultado |
|---|---|---|
| Facturación de paciente por cédula y día | \`GET /api/ChatAssistantData/facturacion-paciente\` | Estancia/cuentas no anuladas, activo o facturada, días, ubicación, convenio/particular, ítems cargados ese día, recibos y totales de cuenta. |
| Producto por día (entradas/salidas) | \`GET /api/ChatAssistantData/inventario-producto-dia\` | Saldo inicial/final reconstruido desde stock y Kardex, movimientos, responsable, sede y consumos/facturaciones de pacientes. |
| Ítems de factura/recibo | \`GET /api/ChatAssistantData/items-factura\` | Busca recibos de pacientes y facturas de compra por separado; devuelve coincidencias para seleccionar cuando existe ambigüedad. |
| Consultas y honorarios por médico | \`GET /api/ChatAssistantData/consultas-medico\` | Citas por estado, servicios técnicos asociados, modalidad, monto cobrado y honorario colocado. |

Rutas auxiliares locales: \`GET /server-date\`, \`GET /buscar-insumos\` y \`GET /medicos\`. Todos estos endpoints heredan \`[Authorize(Roles = "Admin,Administrador")]\`, aplican \`Cache-Control: no-store\` y consultan con \`AsNoTracking()\`.

### Detección previa al LLM

\`ChatAssistantLocalIntentInterceptor\` se ejecuta en el compositor antes de escribir el mensaje en \`modelMessages\`. Cuando detecta una consulta específica abre el Stepper local; si el texto trae una cédula o referencia de factura, la extrae en el navegador y ejecuta la API interna. Si detecta un identificador personal sin una intención reconocida, bloquea el envío y pide usar la consulta local. Esta clase es un preflight del compositor, no un interceptor HTTP global.

El gateway .NET mantiene una segunda barrera: rechaza documentos numéricos, facturas/recibos, teléfonos y correos en el texto del usuario antes de enviar mensajes a cualquiera de los proveedores.

### Auditoría de acceso

Cada consulta de las cuatro APIs específicas escribe un registro en la tabla existente \`AuditLogs\`, sin crear otra tabla ni migración. Se guardan el GUID del usuario autenticado, tipo de acción (\`CHAT_QUERY_*\`), GUID(s) del recurso, fecha/rango, número de resultados, indicador de encontrado e IP de la conexión. No se guardan cédulas, nombres, teléfonos, diagnósticos, texto de búsqueda ni montos. Si no se puede persistir la auditoría, la API responde 503 y no muestra el resultado sensible.

La IP es un dato de trazabilidad de conexión y debe tratarse como dato potencialmente identificable; el compromiso de privacidad se refiere a no almacenar PII clínica/de pacientes en el payload de auditoría.

### Límites de exactitud conocidos

- El modelo actual de Kardex almacena cantidad, unidad de movimiento, sede, orden de compra y fecha, pero no conserva un costo unitario histórico por línea de compra. En factura de compra se muestra el costo vigente del catálogo como **referencia**, acompañado de una advertencia; no se presenta como costo exacto de la factura.
- Los consumos de inventario se cruzan desde \`ConsumosServiciosRealizados\`. La sede del consumo se determina por la sede del área clínica de la cuenta; si se filtra una sede, los consumos sin área/sede asociada no se incluyen.
- El saldo inicial diario se reconstruye desde stock actual y movimientos registrados desde la fecha seleccionada. Ajustes físicos no asentados en Kardex no pueden inferirse.
- Los detalles de paciente se relacionan con la cuenta de servicios; el esquema no vincula una línea individual a cada recibo por separado. Por eso la consulta de recibo presenta los ítems registrados en la cuenta asociada, no una reconstrucción fiscal de líneas por recibo.
- El clasificador de Kardex compartido trata \`Ingreso\`, \`TransferenciaEntrada\` y \`Devolucion\` como entradas, y usa el signo de \`CantidadBase\` para los ajustes de cierre. Este criterio se comparte entre el Kardex existente y el nuevo resumen diario.

### Comprobación

- Frontend: \`chat-assistant-local-intent.interceptor.spec.ts\` comprueba detección local, extracción de referencias y bloqueo de identificadores no reconocidos.
- Backend: \`ChatAssistantControllerTests\` comprueba el rechazo previo al proveedor de identificadores personales y números de factura; \`ChatAssistantAuditServiceTests\` comprueba persistencia solo con GUIDs/metadatos y fallo cerrado.
- Dominio: \`TipoMovimientoInsumoExtensionsTests\` cubre devoluciones y ajustes positivos/negativos.

## Endurecimiento adicional y estado del catálogo (2026-12-27)

- **Nombres de pacientes:** el gateway compara mensajes `user` y `tool` con los valores de `PacientesAdmision.NombreCorto` antes de crear el payload de proveedor. La comparación ignora mayúsculas, minúsculas y acentos; los nombres reconocidos se sustituyen por `[NOMBRE_REDACTADO]`. Solo se consulta/proyecta el nombre de presentación, no cédula, teléfono ni datos clínicos. La proyección de nombres se consulta directamente en la base de datos en cada solicitud; no se usa una caché que pueda quedar desactualizada. Nunca se registra el prompt ni los nombres en logs. Es una defensa adicional, no sustituye el uso de los flujos locales tipados.
- **Autorización:** `ChatAssistantController` y `ChatAssistantDataController` tienen `[Authorize(Roles = "Admin,Administrador")]` a nivel de clase. Las rutas actuales de datos heredan ese control. En esta rama aún no existen los tres endpoints PDF de lectura del Sprint 2 dentro de `ChatAssistantDataController`; no se deben reutilizar sin revisión las rutas de `SegurosController`, cuyo atributo admite también roles de asistentes de seguro y cuyas rutas actuales registran `DocumentLogs`.
- **Presupuesto de tokens:** Groq recibe `max_completion_tokens` (default 4096; configuración `ChatAssistant:Groq:MaxCompletionTokens`). Cloudflare Workers AI recibe `max_tokens` (default 4096; configuración `ChatAssistant:Cloudflare:MaxTokens`). Los valores se limitan a 512–4096. El proveedor se mantiene no-streaming y temperatura 0.
- **Catálogo cerrado:** `docs/CHATBOT_QUERY_CATALOG.md` y `ChatAssistantQueryCatalog` fijan ocho macrodominios y 34 consultas únicas, incluidas las dos consultas del dominio documental y seis tipos de documento. Las pruebas comprueban el conteo y rechazan claves fuera de catálogo.
- **Disponibilidad:** el catálogo de 34 consultas es todavía un contrato de implementación; no se expone al modelo mientras falten sus endpoints, auditoría y pruebas. Las cuatro consultas locales descritas anteriormente sí están implementadas. El listado/descarga de documentos y los dominios financieros/quirúrgicos ampliados requieren completar sus sprints.
- **Alcance de Zero-Return-to-LLM:** las cuatro APIs específicas existentes se ejecutan mediante los Steppers locales y sus resultados se conservan en la UI. El flujo genérico de herramientas del chat todavía incluye respuestas saneadas de herramientas en el historial de llamadas para que el modelo redacte una respuesta; no debe describirse esa ruta genérica como Zero-Return-to-LLM global. Las futuras macroconsultas deben usar ejecución local directa y no agregar sus resultados a `modelMessages`.

## Escalera de cuatro modelos (actualización 2026-12-27)

El gateway mantiene una sola llamada de completions por intento de herramienta; si un modelo primario devuelve un límite recuperable, puede enviar una segunda llamada al modelo fallback del mismo proveedor. Los resultados de herramientas ejecutadas por Angular siguen sujetos a las reglas de historial existentes.

| Escalón | Configuración | Valor predeterminado |
|---|---|---|
| 1. Groq primario | `ChatAssistant:Groq:PrimaryModel` | `openai/gpt-oss-120b` |
| 2. Groq ligero ante límite por minuto | `ChatAssistant:Groq:FallbackModel` | `openai/gpt-oss-20b` |
| 3. Cloudflare primario | `ChatAssistant:Cloudflare:PrimaryModel` | `@cf/meta/llama-3.3-70b-instruct-fp8-fast` |
| 4. Cloudflare de emergencia | `ChatAssistant:Cloudflare:FallbackModel` | `@cf/openai/gpt-oss-20b` |

También se pueden definir `ChatAssistant:Groq:MaxCompletionTokens` y `ChatAssistant:Cloudflare:MaxTokens` (default 4096, limitado a 512–4096). Se admite temporalmente la clave antigua `Model` como compatibilidad si no está definida `PrimaryModel`.

Los límites por minuto ponen en enfriamiento el modelo primario durante dos minutos y permiten usar el fallback; si ambos modelos del proveedor fallan, se activa el breaker del proveedor. Si Groq indica cuota diaria agotada, el gateway no gasta una segunda llamada de Groq y salta a Cloudflare. Las excepciones de red ponen en enfriamiento el proveedor por 45 segundos. Temperatura 0 y streaming desactivado. Se mantiene `parallel_tool_calls=false` porque el guard de conversación admite una sola llamada pendiente por turno.
