# Diagnóstico Forense de Logs Docker y Resiliencia en Connection Strings

## 1. Resumen Ejecutivo
Análisis forense y diagnóstico integral de los registros de ejecución (Docker logs) emitidos por los contenedores `redis`, `api` (WebAPI .NET 9) y `frontend` (Nginx + Angular PWA) durante una sesión operativa continua de más de 7 horas en el Sistema Sat Hospitalario v4.0.13.

## 2. Hallazgos y Análisis Forense por Componente

### 2.1 Redis (In-Memory Cache & Message Broker)
- **Estado**: Totalmente operativo (`Redis version=7.4.11`, `port=6379`, `Ready to accept connections tcp`).
- Carga de RDB instantánea en 0.000 segundos sin pérdidas ni expiración anómala de llaves.

### 2.2 Backend WebAPI (`api`)
- **Inicialización de Esquemas**: 
  - Verificación y garantía de existencia de esquemas `SatHospitalario`, `SatHospitalarioIdentity` y `sistema2020` completada en 1.5 segundos.
  - Conciliación DDL y remediación automática de columnas legacy (`PagosProveedores.MontoAbonadoBs` a NULL default para cumplimiento de 3FN).
  - Inicializadores de identidad (`IdentityDbInitializer`) y esquemas relacionales (`SystemDbInitializer`, `LegacyDbInitializer`) ejecutados con éxito.
- **Servicios de Segundo Plano**:
  - `Monitor de Limpieza de Reservas Temporales`: Activo.
  - `Monitoreo Legacy ('sistema2020')`: Heartbeats periódicos regulares cada 15-30 minutos con estado exitoso.
  - `System Optimization Service (Edge Cleanup)`: Ejecución programada horaria completada sin fallos.
- **Análisis de `[CONFIG-ERROR]` en Startup**:
  - **Mensaje**: `ResolveConnectionStringWithAppConfig failed: Format of the initialization string does not conform to specification starting at index 0.`
  - **Causa Raíz**: El archivo `docker-compose.yml` declara la variable de entorno `ConnectionStrings__Redis=redis:6379`. El ciclo de inicialización en `Program.cs` recorría todas las claves bajo la sección `ConnectionStrings` e intentaba parsearlas mediante `MySqlConnectionStringBuilder`. Debido a que un endpoint de Redis no contiene el formato clave-valor relacional (`key=value`), el builder lanzaba una excepción de formato.
  - **Remediación Aplicada**:
    1. En `Program.cs`: Se excluye explícitamente la clave `Redis` del ciclo de sobreescritura de MySQL desde `App.config`.
    2. En `ConnectionStringHelper.cs`: Se añade guardia estricta `if (!connectionString.Contains('=')) return connectionString;` para proteger tanto `ResolveConnectionStringWithAppConfig` como `NormalizeMySqlConnectionString`.
    3. Pruebas unitarias en `ConnectionStringHelperTests.cs`: Cobertura completa mediante `[Theory]` para strings sin formato MySQL (`redis:6379`, `localhost:6379`, etc.).

### 2.3 Frontend Nginx y Angular PWA (`frontend`)
- **Seguridad SSL**: Certificados SSL corporativos montados y aplicados correctamente en `/etc/nginx/ssl`.
- **Advertencia `nginx: [warn] the "user" directive makes sense only if the master process runs with super-user privileges`**:
  - Advertencia inocua esperada originada por la ejecución de Nginx bajo un usuario sin privilegios root en el contenedor Docker de producción (Multi-stage build con `USER non-root` para cumplimiento de directrices de seguridad y SonarQube).
- **Operaciones de Descarte en Inventario (`/inventario/descarte`)**:
  - Entre las 21:56:17 y las 22:08:40 se registraron 18 peticiones consecutivas `POST /api/inventory/descarte`, todas resueltas con código `HTTP 200 OK` (47 bytes).
  - Tras cada confirmación se recargó reactivamente el catálogo de insumos (`GET /api/inventory/insumos?excludeHidden=true`, ~27 KB) y el historial de movimientos (`GET /api/inventory/movimientos`, ~385 KB).
- **Tráfico Masivo de Healthchecks (`GET / HTTP/1.1 200 3756 "-" "curl/8.22.0"`)**:
  - Miles de líneas de peticiones `GET /` con intervalo de 30 segundos.
  - Corresponden al **Healthcheck nativo del orquestador Docker** (`HEALTHCHECK --interval=30s --timeout=5s --retries=3 CMD curl -f http://localhost:80/ || exit 1`), confirmando que el contenedor web se mantuvo 100% disponible e ininterrumpido durante toda la noche (7+ horas consecutivas).

### 2.4 Análisis Forense de Excepción de Socket MySQL (`BufferedByteReader.ReadBytesAsync`)
- **Stack Trace Observado**:
  ```text
     at MySqlConnector.Protocol.Serialization.BufferedByteReader+<ReadBytesAsync>d__2.MoveNext()
     at System.Threading.ExecutionContext.RunInternal(...)
     at System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1+AsyncStateMachineBox`1...MoveNext(...)
     at System.Threading.Tasks.AwaitTaskContinuation.RunOrScheduleAction(...)
     at System.Threading.Tasks.Task.RunContinuations(...)
     at MySqlConnector.Protocol.Serialization.SocketByteHandler+<DoReadBytesAsync>d__8.MoveNext()
     at System.Threading.ExecutionContext.RunInternal(...)
     at System.Threading.Tasks.Sources.ManualResetValueTaskSourceCore`1...SignalCompletion()
     at System.Net.Sockets.SocketAsyncEventArgs.TransferCompletionCallbackCore(...)
     at System.Net.Sockets.SocketAsyncEngine.System.Threading.IThreadPoolWorkItem.Execute()
     at System.Threading.ThreadPoolWorkQueue.Dispatch()
     at System.Threading.PortableThreadPool+WorkerThread.WorkerThreadStart()
  ```
- **Causa Raíz**:
  1. **Idle Socket Timeout en Red Docker / MySQL Server**: Las conexiones inactivas que reposan en el connection pool del cliente ADO.NET (`MySqlConnector`) están sujetas a desconexión unilateral por parte del motor MySQL (`wait_timeout`) o por la tabla de seguimiento de conexiones (`conntrack`) del bridge de red de Docker cuando transcurren minutos sin paquetes de datos.
  2. **Ausencia de TCP Keepalive**: Por defecto en `MySqlConnector`, `Keepalive = 0` (deshabilitado). El kernel de Linux/Windows no envía sondeos TCP periódicos, por lo que el socket se cierra de forma remota sin que el cliente lo advierta hasta que el motor asíncrono de E/S (`SocketAsyncEngine`) recibe un EOF (0 bytes) inesperado en `SocketByteHandler.DoReadBytesAsync`.
  3. **Conexiones Huérfanas en Workers**: En `LegacyLabMonitoringWorker`, el método `CheckConnectivityAsync` abría explícitamente una conexión con `await connection.OpenAsync(ct)` cada 15 minutos sin ejecutar `connection.CloseAsync()` en un bloque `finally`. Al ser una apertura manual, EF Core no cerraba la conexión al desechar el `scope`, dejando el socket expuesto a envejecimiento y cierre por timeout de MySQL.
- **Remediación Aplicada**:
  1. **Políticas Globales de Resiliencia en Connection Strings (`ConnectionStringHelper.ApplyResilienceDefaults`)**:
     - `builder.Keepalive = 30`: Habilita sondas TCP Keepalive a nivel de socket cada 30 segundos, manteniendo vivos los túneles TCP a través de cortafuegos y el bridge de Docker.
     - `builder.ConnectionIdleTimeout = 60`: Purga y retira del connection pool local cualquier conexión ociosa a los 60 segundos, renovándola proactivamente antes de que el servidor MySQL o Docker la cierre abruptamente.
     - `builder.ConnectionReset = true`: Limpia variables de sesión y estado al reutilizar conexiones del pool.
  2. **Ciclo de Vida Seguro en `LegacyLabMonitoringWorker`**:
     - Se envuelve la verificación `CheckConnectivityAsync` en un bloque `try ... finally` que invoca `await connection.CloseAsync()`, garantizando que la conexión regrese de inmediato al pool tras el `SELECT 1`.
  3. **Pruebas Unitarias TDD**:
     - Se añadieron y validaron pruebas en `ConnectionStringHelperTests` verificando que `NormalizeMySqlConnectionString`, `EnhanceForCloud` y `ResolveConnectionStringWithAppConfig` configuren incondicionalmente `Keepalive = 30` y `ConnectionIdleTimeout = 60`.

## 3. Matriz de Validación
1. **Pruebas Unitarias Backend**: 315/315 pruebas superadas con éxito (9/9 en `ConnectionStringHelperTests`).
2. **Compilación Release .NET 9**: 0 advertencias, 0 errores.
3. **Frontend TypeScript (`tsc --noEmit`)**: 0 errores de tipos en componentes, servicios y especificaciones.
4. **Bundle de Producción Angular (`npm run build`)**: Empaquetado Docker exitoso.

