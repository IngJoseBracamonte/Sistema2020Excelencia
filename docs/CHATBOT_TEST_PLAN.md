# Plan de pruebas automatizadas — Asistente administrativo

Este plan cubre la pasarela del modelo y el registro de herramientas que invoca las APIs existentes. Las pruebas usan proveedores HTTP simulados; no consumen cuota de Groq/Cloudflare, no requieren credenciales reales y no ejecutan cambios contra una base de datos.

## Pruebas de la API (.NET)

| Caso | Verificación esperada |
|---|---|
| Autorización del controlador | Solo aparecen los roles Admin y Administrador en el atributo de autorización. |
| Función desactivada | GET/POST no inicia una llamada al proveedor y POST responde 404. |
| Historial excesivo | Más de 24 mensajes se rechazan con 400. |
| Rol no permitido | Mensajes system/developer u otros roles no se aceptan desde el navegador. |
| Privacidad | Indicadores clínicos/de pacientes comunes se rechazan antes de contactar al proveedor. |
| Tool no registrada | El gateway rechaza nombres de herramientas que no estén en la lista permitida. |
| Groq disponible | Se devuelve el cuerpo de la respuesta y se identifica el proveedor Groq. |
| Límite de Groq | HTTP 429 activa el fallback a Cloudflare y la respuesta identifica el proveedor de respaldo. |
| Error de autenticación Groq | HTTP 401 no genera una conmutación automática a Cloudflare. |
| Sin proveedores | La pasarela informa indisponibilidad con HTTP 503. |

## Pruebas de herramientas Angular

| Caso | Verificación esperada |
|---|---|
| Listar camas | Filtra por clasificación cama y devuelve solo activas por defecto. |
| Incluir desactivadas | Incluye camas inactivas únicamente cuando el argumento lo pide. |
| Preparar desactivación | Devuelve una acción pendiente; no llama DELETE. |
| Confirmar desactivación | Revalida el estado y luego llama al método existente deleteAreaClinica. |
| Cambio de estado concurrente | No llama DELETE si la cama ya no está activa al confirmar. |
| Preparar médico | Valida nombre/especialidad/honorario y no llama POST antes de confirmar. |
| Confirmar médico | Vuelve a validar que la especialidad siga activa y recién entonces llama POST. |
| Especialidad inactiva | Rechaza la acción y no llama POST. |
| Catálogo de especialidades | El bot solo recibe especialidades activas. |
| Catálogo de médicos | Consulta el servicio existente MedicoService.getAll. |

## Ejecución en CI

La rama feature/chatbot-admin-groq-cloudflare también dispara este workflow mediante push; el hook de Render queda limitado a main/master y no se ejecuta en esta rama.

El workflow .github/workflows/master_deploy.yml compila Angular y la WebAPI, ejecuta el proyecto xUnit src/SistemaSatHospitalario.UnitTests y ejecuta la spec Jasmine del servicio chat-assistant-tools.service.spec.ts.

## Fuera del alcance de estas pruebas

- Llamadas reales autenticadas a Groq o Cloudflare, porque requieren secretos configurados en un entorno de pruebas.
- Verificación de cuotas reales, ventanas diarias o agotamiento de saldo de proveedores.
- Pruebas end-to-end de navegador con una sesión real y datos reales del hospital.
- Acceso a datos de pacientes o pruebas de operaciones contra la base de datos productiva.

Las pruebas simuladas verifican el encaminamiento y el contrato del fallback; no prueban que una cuenta externa tenga cuota o que sus credenciales sean válidas.
