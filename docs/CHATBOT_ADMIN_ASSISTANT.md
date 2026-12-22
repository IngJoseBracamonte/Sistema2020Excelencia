# Asistente administrativo IA — Sistema2020Excelencia

## Objetivo
Función opcional y aislada para que administradores consulten y realicen determinadas tareas administrativas mediante lenguaje natural. No sustituye los módulos ni modifica los casos de uso de negocio existentes.

## Diseño
- Frontend: componente Angular flotante dentro del UserLayout.
- Autorización: el componente se presenta a usuarios administradores; la nueva API ChatAssistantController requiere los roles Admin o Administrador.
- Proveedor IA: Groq como principal y Cloudflare Workers AI como alternativa automática.
- Ejecución de acciones: únicamente mediante un registro fijo de herramientas Angular que llama a los servicios/APIs actuales (MultiSedeService, MedicoService y SpecialtyService).
- La API de pasarela no ejecuta operaciones del negocio. Agrega el prompt del servidor, define las herramientas permitidas y devuelve la respuesta/tool call del modelo.
- Las claves de proveedor permanecen en el servidor y nunca se entregan al navegador.
- Las operaciones de escritura se presentan para confirmación explícita y solo se ejecutan después de esa confirmación.

## Operaciones iniciales
1. list_beds: consulta GET /api/AreaClinica?includeInactive=true y filtra áreas clasificadas como cama/habitación.
2. deactivate_bed: confirma y llama DELETE /api/AreaClinica/{id}. La validación de cama libre/cuenta abierta permanece en DeleteAreaClinicaCommandHandler.
3. reactivate_bed: confirma y llama PATCH /api/AreaClinica/{id}/activar.
4. list_specialties: consulta GET /api/Especialidades.
5. list_doctors: consulta GET /api/Medicos.
6. create_doctor: confirma y llama POST /api/Medicos con nombre, especialidadId y honorarioBase.

Las funciones fuera de esta lista no son invocables. Se agregarán una por una después de verificar endpoint, DTO, permisos y validaciones.

## Configuración
Configurar exclusivamente en el entorno del backend. No escribir claves en appsettings.json, Angular, el repositorio ni archivos versionados.

Variables de entorno:
- ChatAssistant__Enabled=true
- ChatAssistant__Groq__ApiKey=...
- ChatAssistant__Groq__Model=openai/gpt-oss-20b (opcional)
- ChatAssistant__Cloudflare__AccountId=...
- ChatAssistant__Cloudflare__ApiToken=...
- ChatAssistant__Cloudflare__Model=@cf/openai/gpt-oss-20b (opcional)

El token de Cloudflare debe tener permisos mínimos para ejecutar Workers AI en la cuenta correspondiente. Las claves solo se configuran al habilitar la función.

Cuando Groq devuelve HTTP 429, la pasarela conmuta a Cloudflare. Si la respuesta indica cuota diaria, se evita llamar nuevamente a Groq hasta el siguiente reinicio UTC; los límites por minuto utilizan una pausa temporal. También se intenta Cloudflare ante fallos transitorios de Groq (HTTP 408/5xx o timeout). Si Cloudflare devuelve un 429 o un error transitorio, la pasarela aplica un segundo circuito de pausa para no insistir con un proveedor que ya no está disponible. Si Cloudflare no está configurado o también agota su cuota gratuita, el asistente informa que no está disponible; no se realizan reintentos continuos.

## Límites y seguridad
- La función permanece desactivada por defecto: ChatAssistant__Enabled debe activarse explícitamente.
- Solo Admin y Administrador pueden consultar el estado o usar la pasarela.
- La interfaz advierte no ingresar datos de pacientes y la pasarela bloquea términos clínicos evidentes en mensajes de usuario. Este filtro es heurístico, no garantiza detectar nombres o todos los datos personales; la instrucción operativa sigue siendo no introducir información de pacientes.
- El historial se limita a 24 mensajes; cada mensaje tiene un máximo aproximado de 12.000 caracteres.
- La respuesta se limita a 700 tokens.
- Las tool calls se validan contra una lista fija de seis nombres en el backend; Angular vuelve a validarlas antes de ejecutarlas.
- El filtro de privacidad bloquea términos explícitos comunes, pero no sustituye un sistema DLP ni garantiza reconocer cualquier dato personal.
- No hay ejecución automática de acciones de escritura. La confirmación de la interfaz es obligatoria.
- Las operaciones continúan sujetas a la autenticación y validaciones de las APIs actuales.
- Revisión de permisos pendiente: AreaClinicaController tiene [Authorize] a nivel de controlador, pero DELETE y PATCH no exigen explícitamente Admin/Administrador. La pasarela del chatbot sí exige esos roles; no se modificó la política de los endpoints existentes para no alterar permisos de otros perfiles. Antes de producción, validar qué roles deben conservar acceso directo a esas operaciones.
- No se persisten conversaciones en MySQL en esta primera versión.
- Los límites gratuitos no son un SLA y pueden cambiar.

## Verificación antes de producción
1. Configurar variables en un entorno de pruebas.
2. Compilar WebAPI y Angular.
3. Probar Groq, simular un 429 y comprobar el fallback a Cloudflare.
4. Probar desactivación de cama libre, ocupada y retenida.
5. Probar creación de médico con especialidad válida y rechazar IDs inexistentes.
6. Confirmar que usuarios no administradores no pueden usar ChatAssistantController.
7. Revisar las cuotas gratuitas vigentes en las consolas de ambos proveedores.

## Estado comercial
La función se desarrolla en una rama aislada de main, permanece desactivada por defecto y no se presenta en la interfaz hasta que el servidor confirme que está habilitada y tiene un proveedor configurado.
