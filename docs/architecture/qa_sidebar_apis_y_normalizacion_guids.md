# Memoria de Arquitectura: Verificación QA Integral, Normalización GUIDs y Resiliencia de Enrutamiento

**Fecha:** 12 de Septiembre de 2026  
**Versión del Sistema:** v4.0.12  
**Autor:** Senior Full-Stack Architect & Lead Developer (.NET 9 + Angular 19+)

---

## 1. Resumen Ejecutivo
Se completó una auditoría y verificación exhaustiva de Calidad de Software (QA) sobre el 100% de la superficie activa del **Sistema Sat Hospitalario**, abarcando:
1. **Verificación de APIs Activas**: Cobertura de 25 endpoints REST principales en backend con autenticación JWT, arrojando **100% de respuestas HTTP 200 OK**.
2. **Navegación QA Automatizada del Frontend (Playwright)**: Verificación de los **45 componentes y rutas del Sidebar**, confirmando carga exitosa, sin errores de consola, sin redirecciones anómalas y con renderizado íntegro bajo ChangeDetection OnPush y Signals.
3. **Normalización de Tipado Relacional en Base de Datos (3FN)**: Erradicación de datos legacy no normalizados (enteros en columnas `CHAR(36)` GUID) que provocaban `System.FormatException` en el catálogo unificado.
4. **Resiliencia de Nginx y Enrutamiento HTTP/HTTPS**: Configuración de bloque dual unificado (puertos 80 y 443) para permitir tráfico transparente sin causar rupturas de CORS ni fallos en peticiones POST por redirección 301.
5. **Protección del Interceptor de Errores Angular**: Desacoplamiento de errores controlados (401 de login, 404 de recursos vacíos) para evitar secuestro de pantalla hacia `/error/404`.

---

## 2. Diagnóstico y Correcciones Técnicas

### 2.1. Normalización de GUIDs en `ServiciosClinicos` (Backend / MySQL)
- **Problema Detectado**: Al consultar `/api/Catalog/unified`, el backend arrojaba `500 Internal Server Error`:
  ```text
  System.FormatException: Could not parse CHAR(36) value as Guid: 5
     at MySqlConnector.ColumnReaders.GuidChar36ColumnReader.ReadValue
     at SistemaSatHospitalario.Core.Application.Queries.Admision.GetUnifiedCatalogQueryHandler.Handle
  ```
- **Causa Raíz**: Durante migraciones históricas, 118 registros en la tabla `ServiciosClinicos` almacenaban strings enteros (`'1'`, `'3'`, `'5'`) en el campo `EspecialidadId` (definido como `CHAR(36)` nullable para relacionarse con `Especialidades.Id`). Al mapear mediante EF Core a `Guid?`, el conector fallaba en el parseo estricto.
- **Resolución**:
  - `EspecialidadId = '1'` (Consulta Cardiología) fue normalizado al GUID real de Cardiología (`db38d97f-2c5f-4a69-8cbe-298119953c68`).
  - `EspecialidadId = '3'` (RX Tórax) fue normalizado al GUID real de Imagenología (`ab6b4ca8-7ab7-4196-8f07-1e333c37809d`).
  - `EspecialidadId = '5'` (Insumos y medicamentos hospitalarios sin especialidad médica asociada) fue normalizado a `NULL`.
  - Se verificaron todas las columnas `CHAR(36)` de las tablas del esquema `SatHospitalario`, confirmando **0 inconsistencias de longitud o formato**.

### 2.2. Arquitectura de Nginx: Soporte Dual HTTP (80) y HTTPS (443)
- **Problema**: `nginx.conf` mantenía una regla `return 301 https://$host$request_uri;` en el puerto 80. En entornos de red hospitalaria local (LAN) o clientes sin certificados de CA raíz instalados, las llamadas AJAX `POST /api/Auth/login` eran rechazadas por el navegador o redirigidas a HTTPS sin completar el handshake, provocando errores 504 o fallos de conexión.
- **Resolución**: Se configuró el bloque principal de Nginx con escucha dual:
  ```nginx
  server {
      listen 80;
      listen 443 ssl;
      server_name _;
      # Configuración unificada de SPA routing, API proxy y WebSockets SignalR
  ```
  Esto permite que tanto clientes HTTP en intranet como conexiones seguras HTTPS operen sin fricción y sin desfase de tokens.

### 2.3. Estabilidad del Interceptor de Errores Frontend (`logging.interceptor.ts`)
- **Problema**: El interceptor contenía una regla agresiva que redirigía cualquier petición con status 401, 403, 404 o 0 directamente a `router.navigate(['/error', err.status])`.
  - Un error de credenciales en `/login` (401) borraba el formulario y navegaba a `/error/401`.
  - Una consulta de historial vacía (404) sacaba a la enfermera de su pantalla de trabajo.
- **Resolución**: Se refinó el interceptor para restringir las redirecciones globales únicamente a caídas de infraestructura no recuperables (502 Bad Gateway, 503 Service Unavailable), preservando el manejo local de formularios y respuestas clínicas.

### 2.4. Corrección de Sintaxis en `playwright-runner.js`
- Se corrigió un error sintáctico (`Unexpected token ';'`) en el payload de alerta del bot Playwright containerizado (`JSON.stringify({ ... })`), restaurando la capacidad de pruebas automatizadas autónomas.

---

## 3. Matriz de Resultados QA

### 3.1. APIs Backend Activas (25/25 Aprobadas - 100%)
| Categoría | Endpoint | Estado | Duración |
|---|---|:---:|:---:|
| Catálogo | `api/Catalog/unified` | 200 OK | 647ms |
| Sedes & Áreas | `api/Sede` | 200 OK | 28ms |
| Sedes & Áreas | `api/AreaClinica` | 200 OK | 29ms |
| Sedes & Áreas | `api/AreaClinica/monitoreo` | 200 OK | 53ms |
| Facturación | `api/Convenios` | 200 OK | 21ms |
| Personal Médico | `api/Especialidades` | 200 OK | 23ms |
| Personal Médico | `api/Medicos` | 200 OK | 23ms |
| Dashboard | `api/Dashboard/Insights` | 200 OK | 94ms |
| Caja | `api/Caja/Resumen` | 200 OK | 51ms |
| Caja | `api/Caja/Historial` | 200 OK | 69ms |
| Facturación | `api/Billing/cuentas-administrativas?estado=Abierta` | 200 OK | 1325ms |
| Cuentas por Cobrar | `api/Receivables/Pending` | 200 OK | 44ms |
| Pabellón Quirúrgico | `api/Pabellon/Ordenes` | 200 OK | 115ms |
| Pabellón Quirúrgico | `api/Pabellon/Calendario` | 200 OK | 58ms |
| Inventario | `api/Inventory/insumos` | 200 OK | 94ms |
| Inventario | `api/Inventory/categorias` | 200 OK | 24ms |
| Inventario | `api/Inventory/principios-activos` | 200 OK | 21ms |
| Inventario | `api/Inventario/Reposicion/Historial` | 200 OK | 20ms |
| Inventario | `api/CuentasPorPagar/ordenes` | 200 OK | 22ms |
| Seguros | `api/Seguros/ingresados` | 200 OK | 91ms |
| Seguros | `api/Seguros/consolidado-gerencia` | 200 OK | 21ms |
| Imagenología | `api/Imaging/history` | 200 OK | 38ms |
| Imagenología | `api/Imaging/services?type=RX` | 200 OK | 23ms |
| Imagenología | `api/Imaging/pending-validation` | 200 OK | 21ms |
| Imagenología | `api/Imaging/unprocessed-reports` | 200 OK | 24ms |
| Facturación | `api/ReciboFactura/MonitoringOrders` | 200 OK | 22ms |

### 3.2. Navegación Total del Sidebar (45/45 Aprobadas - 100%)
Todas las secciones del sidebar fueron clickeadas secuencialmente mediante Playwright Chromium automatizado:
1. **Panel de Control**: `/dashboard` (PASS)
2. **Enfermería**: `Paciente` (`/enfermeria`), `Solicitud a Inventario` (`/enfermeria?tab=pedidos`), `Inventario Actual` (`/enfermeria?tab=stock`) (PASS)
3. **Gestión de Órdenes**: `Particular` (`/facturacion?type=Particular`), `Seguros` (`/facturacion?type=Seguro`), `Hospitalaria` (`/cierre-cuenta/Hospitalizacion`), `Emergencia` (`/cierre-cuenta/Emergencia`) (PASS)
4. **Servicios Clínicos**: `Órdenes RX` (`/rx-orders`), `Órdenes Tomografía` (`/tomo-orders`), `Monitor de Laboratorio` (`/processing-monitor`), `Garantías` (`/seguros`) (PASS)
5. **Cirugía**: `Tablero de Pacientes` (`/pabellon/tablero`), `Calendario Total` (`/pabellon/calendario`) (PASS)
6. **Inventario**: `Stock por Sedes/Áreas` (`/inventario/stock`), `Reposición de Insumos` (`/inventario/reposicion`), `Compras & Entradas` (`/inventario/compras`), `Cuentas por Pagar` (`/inventario/cuentas-por-pagar`), `Envíos y Recepciones` (`/inventario/envios-recepciones`), `Historiales` (`/inventario/historiales`), `Catálogo & Principios Activos` (`/inventario/catalogo`), `Descarte & Bajas` (`/inventario/descarte`), `Sedes & Áreas Clínicas` (`/inventario/sedes-areas`) (PASS)
7. **Caja y Catálogos**: `Gestión de Cajas` (`/cajas`), `Maestro de Servicios` (`/catalog`) (PASS)
8. **Reportes Operativos**: `Control de Citas` (`/control-citas`), `Cuentas por Cobrar` (`/cxc`), `Expediente de Facturación` (`/expediente-facturacion`), `Cuentas por Auditar` (`/admin/audit/cuentas`), `Modificación de Ingresos` (`/admin/audit/modificar-cuenta`), `Consolidado de Seguros` (`/admin/seguros/gerencia`), `Consolidado de Imagenología` (`/admin/imaging-monitor`) (PASS)
9. **Gestión Médica**: `Médicos Nominal` (`/medicos`), `Especialidades` (`/especialidades`), `Cálculo de Honorarios` (`/admin/reportes/calculo-honorarios`), `Panel de Asignaciones` (`/admin/honorarios/asignaciones`), `Config. Honorarios` (`/admin/honorarios/config`), `Monitor de Agenda` (`/settings?tab=citas`) (PASS)
10. **Configuración**: `General & Finanzas` (`/settings?tab=general`), `Habitaciones` (`/admision/hospitalizacion`), `Convenios` (`/settings?tab=convenios`), `Usuarios y Roles` (`/settings?tab=usuarios`), `Solicitudes de Reset` (`/admin/reset-requests`), `Tickets de Error` (`/tickets`) (PASS)
11. **Sistema**: `Estado del Sistema` (`/github-test`) (PASS)

---

## 4. Estado de Validación y Compilación
- **Compilación Backend**: `dotnet build -c Release` -> **0 errores, 0 advertencias**.
- **Pruebas Unitarias Backend**: `dotnet test` -> **61/61 pruebas superadas (100%)**.
- **Compilación Frontend**: `npm run build` -> **Bundle generado con éxito, 0 errores**.
