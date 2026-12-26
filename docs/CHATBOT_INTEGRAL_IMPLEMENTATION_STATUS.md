# Implementación integral del asistente — seguimiento

## Rama de trabajo

- Rama: feature/chatbot-integral-full-api
- Base: feature/chatbot-admin-groq-cloudflare
- Rama principal main: no modificar directamente.

## Estado de fases

| Fase del plan | Estado | Resultado |
|---|---|---|
| Consolidación de rama | Hecha | Rama dedicada creada desde la rama estable del chatbot. |
| Blindaje backend | Implementada en esta entrega | Correlación de tool calls, allowlist de herramientas, validación de respuesta del proveedor, PathGuard, BodyGuard y delimitación de datos no confiables. |
| Registro de capacidades API | Base de lectura implementada | 35 controladores con lectura genérica registrada. No implica que sus rutas específicas o DTOs de escritura estén tipados. |
| Motor UI | Parcial implementado | Accesos rápidos, tarjetas de datos locales y Stepper de tres pasos para alta de médico. |
| Suite automatizada | Ampliada | Nuevas pruebas unitarias de guardias backend y registry Angular; pendiente ejecución CI. |
| Documentación | Actualizada | Alcance real, límites, pruebas y pendientes registrados aquí y en las guías del asistente. |

## Decisiones de seguridad

- Se mantiene el acceso limitado a Admin y Administrador.
- La herramienta genérica ejecuta solo GET; las escrituras genéricas quedan bloqueadas.
- Las únicas acciones de escritura del asistente en esta fase son herramientas tipadas existentes (registro de médico y reactivación de cama), ambas confirmadas desde la interfaz.
- Los controladores Patient, Validation, Triage y Expediente no se consultan mediante el modelo. Se necesita un flujo local para evitar transmitir criterios personales o clínicos a los proveedores.
- Las respuestas de API se guardan completas solo en el estado local de la UI. Al LLM se le envía una proyección reducida, sin campos personales, clínicos, texto libre ni secretos.
- El gateway bloquea formatos evidentes de documentos numéricos, teléfonos venezolanos y correos en mensajes del usuario. Es un filtro heurístico y no puede reconocer con seguridad nombres aislados.
- Los mensajes de assistant planos aportados por el navegador se omiten del historial enviado al modelo porque el gateway no puede verificar su autenticidad.

## Pendientes para completar el plan

1. Documentar contratos HTTP reales (método, ruta, query, DTO, roles, sede y proyección segura) de cada endpoint que se quiera exponer.
2. Crear flujos locales para búsqueda administrativa de pacientes y consultas clínicas autorizadas; nunca enviar cédulas, nombres, teléfonos o historia clínica a Groq/Cloudflare.
3. Incorporar capacidades tipadas de lectura por endpoint en vez de depender de una ruta arbitraria dentro de un controlador.
4. Agregar Steppers por dominio: agenda, facturación, caja, CxC, honorarios, enfermería, pabellón, inventario/CxP, multi-sede, reportes y tickets.
5. Añadir botones contextuales únicamente cuando exista un ID real y una acción tipada compatible en la API.
6. Completar pruebas xUnit, Jasmine y Playwright/integración para inyección, aislamiento por sede/rol, PII, tarjetas y confirmación de escrituras.
7. Ejecutar CI y revisar payloads salientes simulados antes de preparar el PR para integración.

## Criterio para habilitar una nueva escritura

No habilitar un endpoint de escritura hasta confirmar: ruta real, verbo, DTO real, validaciones del backend, roles Authorize, alcance de sede, side effects, política anti-soft-delete, revalidación de catálogo y prueba que garantice que cancelar no produce escritura.


## Addendum — APIs específicas Zero-PII (26-12-2026)

### Estado de la nueva fase

| Entregable | Estado actual | Evidencia en código |
|---|---|---|
| API facturación paciente/cédula/día | Implementación en endpoint local | \`ChatAssistantDataController.facturacion-paciente\` |
| API producto/Kardex/día/sede | Implementación en endpoint local | \`ChatAssistantDataController.inventario-producto-dia\` |
| API factura/recibo paciente y compra CxP | Implementación en endpoint local | \`ChatAssistantDataController.items-factura\` |
| API consultas/honorarios por médico | Implementación en endpoint local | \`ChatAssistantDataController.consultas-medico\` |
| Buscadores locales de insumo y médico | Implementación | \`buscar-insumos\`, \`medicos\` |
| Fecha operativa del servidor | Implementación | \`server-date\` usa \`IDateTimeProvider.HospitalNow\` |
| Preflight local | Implementación | \`ChatAssistantLocalIntentInterceptor\` y \`ChatAssistantComponent.tryHandleLocalIntent\` |
| Bloqueo backend de referencias de factura | Implementación | \`InvoiceReferencePattern\` en \`ChatAssistantController\` |
| Auditoría persistente | Implementación | \`ChatAssistantAuditService\` escribe la tabla existente \`AuditLogs\` |
| Protección de auditoría | Implementación | GUID autenticado, recurso(s) GUID, fechas, conteo, tipo y IP; fallo cerrado |
| Tarjetas Angular | Implementación | Resultados específicos con tarjetas por secciones y enlaces de navegación |
| Pruebas automatizadas añadidas | Código añadido; ejecución pendiente | Specs Angular de intención local, tests .NET de auditoría/guard y test de dirección de Kardex |

### Garantías de privacidad

1. Los Steppers consultan el API local directamente con el JWT del administrador. Las respuestas específicas solo se agregan a \`displayItems\`, no a \`modelMessages\`.
2. El preflight se ejecuta antes del envío al gateway. Una cédula o factura reconocida completa la búsqueda local; un identificador sin intención reconocida se bloquea en el navegador.
3. El gateway rechaza de nuevo referencias personales y números de factura/recibo antes de contactar a cualquiera de los proveedores.
4. La tabla de auditoría registra metadatos estructurados sin cédulas, nombres, teléfonos, montos, diagnósticos, texto de búsqueda ni descripciones.
5. Si la identidad no contiene un GUID válido o falla la persistencia de auditoría, la API no devuelve el resultado sensible y responde 503.
6. Todos los endpoints específicos son de lectura, están protegidos para Admin/Administrador y llevan \`Cache-Control: no-store\`.

### Diferencias / limitaciones frente al plan

- La lógica de las cuatro consultas está implementada con proyecciones EF Core \`AsNoTracking()\` en \`ChatAssistantDataController\`. No se han extraído aún cuatro clases CQRS \`IRequest\`/Handlers ni DTOs nombrados en Core.Application; es una refactorización pendiente si se exige separar completamente el controlador del acceso a datos.
- Kardex y consulta diaria comparten el método \`MovimientoInsumo.EsEntrada()\`: ingreso, transferencia entrada y devolución suman; el ajuste de cierre usa el signo de \`CantidadBase\`.
- La factura de compra se reconstruye desde movimientos ligados a \`OrdenCompraId\`. El esquema no guarda costo histórico por movimiento; se muestra el costo vigente del catálogo como referencia y se informa en la tarjeta.
- Los detalles de paciente corresponden a la cuenta asociada al recibo, porque el dominio no relaciona una línea individual con cada recibo.
- El saldo inicial de inventario se estima con stock actual menos variación de movimientos registrados desde la fecha consultada; los cambios físicos no registrados no pueden recuperarse.
- La sede de los consumos de paciente se determina desde el área clínica de la cuenta. Los consumos sin área/sede se omiten cuando se selecciona una sede concreta.
- El preflight local es un servicio/componente del compositor, no un \`HttpInterceptor\` Angular global. Además, los patrones de PII en texto libre son heurísticos; no se puede prometer detectar con certeza nombres aislados.

### Siguiente verificación

1. Ejecutar build Angular y specs de \`chat-assistant-local-intent.interceptor\`, \`chat-assistant-api-capability-registry\` y \`chat-assistant-tools\`.
2. Ejecutar \`dotnet build\` de WebAPI y \`dotnet test\` de ChatAssistant.Tests y UnitTests.
3. Verificar queries sobre datos semilla y casos reales anonimizados en el ambiente de pruebas, en especial saldo inicial, estados, convenio y honorarios multi-médico.
4. Inspeccionar payloads salientes simulados para demostrar que ninguna consulta específica llega a Groq/Cloudflare.
5. No marcar CI como satisfactorio hasta que GitHub Actions ejecute los pasos y muestre logs de build/test.
