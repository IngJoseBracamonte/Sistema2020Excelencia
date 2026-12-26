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
