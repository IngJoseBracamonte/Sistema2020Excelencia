# Asistente operativo — Sistema2020Excelencia

## Estado y acceso

El asistente funciona como pasarela de IA entre la interfaz Angular y las APIs existentes del sistema. Actualmente está habilitado únicamente para los roles Admin y Administrador. Permanece desactivado por defecto.

La conversación no se persiste en la base de datos. Las acciones de negocio se ejecutan desde Angular con el JWT del usuario autenticado y siguen sujetas a la autorización y validaciones de cada API.

## Configuración

Configurar en el entorno de despliegue, nunca en el repositorio:

- ChatAssistant__Enabled=true
- ChatAssistant__Groq__ApiKey
- ChatAssistant__Groq__Model (opcional; predeterminado openai/gpt-oss-20b)
- ChatAssistant__Cloudflare__AccountId
- ChatAssistant__Cloudflare__ApiToken
- ChatAssistant__Cloudflare__Model (opcional; predeterminado @cf/openai/gpt-oss-20b)

Groq se usa primero. Ante límite de cuota, timeout o error recuperable se activa el fallback a Cloudflare Workers AI. Las claves permanecen en el backend.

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

## Seguridad aplicada

1. Autorización de controlador limitada a Admin,Administrador.
2. Validación de herramientas en backend tanto para solicitudes del navegador como para respuestas del proveedor.
3. Correlación obligatoria entre una llamada tool_call_id previa y su resultado; no se aceptan resultados de herramientas huérfanos.
4. Se omite del contexto enviado al LLM el texto de respuestas anteriores recibido desde el navegador, porque no puede autenticarse como salida original del proveedor.
5. Las respuestas de herramientas se envuelven como <untrusted_api_data> y se instruye al modelo a tratarlas exclusivamente como datos.
6. execute_api_request valida prefijo, controlador, ruta y parámetros; bloquea traversal, rutas destructivas, Auth y endpoints clínicos identificables.
7. Las mutaciones genéricas están deshabilitadas. Los cambios tipados vuelven a validar datos de catálogo antes de ejecutarse.
8. El gateway rechaza patrones evidentes de documentos numéricos, teléfonos venezolanos y correos en el texto de usuario antes de contactar al proveedor. Este control es heurístico: no identifica de forma fiable nombres aislados, por lo que no se deben escribir nombres ni datos personales en el chat.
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

- No se habilitan todavía búsquedas de pacientes por nombre/cédula, consultas clínicas individuales ni datos de expediente desde el LLM. Requieren un flujo local tipado separado.
- No existe todavía un Stepper de escritura para cada uno de los 11 dominios del plan. Cada capacidad debe incorporarse una a una después de verificar ruta, DTO, reglas de negocio y permisos del controlador.
- La matriz completa de botones contextuales por endpoint depende de contratos API reales; no se deben construir con rutas o campos inferidos.
- El acceso permanece limitado a Admin y Administrador. No se amplían roles a Caja o Enfermería hasta auditar explícitamente los Authorize y los campos que devuelve cada endpoint.
- La suite automatizada cubre los guards y los flujos existentes; las baterías manuales de integración y E2E se mantienen como pendientes de ambiente beta.

## Verificación

- .NET: dotnet test src/SistemaSatHospitalario.ChatAssistant.Tests/SistemaSatHospitalario.ChatAssistant.Tests.csproj
- Frontend: ejecutar la spec de ApiCapabilityRegistry y chat-assistant-tools.service.spec.ts mediante el runner Angular configurado en CI.
- Antes de habilitar en beta: validar que el workflow de GitHub Actions concluya correctamente y revisar en logs que ninguna respuesta íntegra con PII llegue a Groq/Cloudflare.
