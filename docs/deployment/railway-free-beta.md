# Beta gratuita: Render + Railway MySQL

Esta configuración pertenece exclusivamente a la rama `infra/railway-free-beta`.
No modificar `main`, `beta/supabase-render`, las variables del API principal ni sus conexiones actuales a Aiven.

## Topología

- Frontend Angular y API .NET: Render (servicios beta independientes).
- Persistencia beta: una instancia MySQL independiente en Railway.
- No copiar bases de datos de producción ni información de pacientes.
- No configurar auto-deploy de la rama beta sobre los servicios principales.

## Railway: política de consumo

Antes de crear el servicio MySQL:
1. Verificar en Railway que el workspace tenga realmente habilitado el plan Free y su crédito mensual. El último estado observado desde la integración fue `plan=trial`, crédito `$0`; no desplegar mientras siga así.
2. Mantener un solo servicio MySQL y una sola réplica.
3. Limitar el servicio a 512 MB RAM, 1 vCPU y un volumen persistente máximo de 512 MB (si el plan Free vigente permite esos límites).
4. No habilitar HA, réplicas, backups de pago, VMs, workers, cron ni servicios adicionales.
5. Revisar Usage/Bill después de pruebas. Si el límite gratuito no cubre el servicio encendido, suspenderlo cuando no se use.

## Compatibilidad MySQL

El proyecto usa Pomelo.EntityFrameworkCore.MySql 9.0.0 y configura `MySqlServerVersion(8.0.21)`.
El template verificado de Railway actualmente publica `mysql:9`. Antes de usarlo con migraciones EF Core, validar compatibilidad en la rama beta. No cambiar la versión del motor ni ejecutar migraciones contra datos reales sin pruebas.

## Bases de datos requeridas

La API registra tres DbContext/conexiones diferentes:

| Variable de entorno | Base lógica sugerida | Contexto |
|---|---|---|
| `ConnectionStrings__mysql-system` | `sathospitalario_system` | `SatHospitalarioDbContext` |
| `ConnectionStrings__mysql-identity` | `sathospitalario_identity` | `SatHospitalarioIdentityDbContext` |
| `ConnectionStrings__LegacyConnection` | `sistema2020_legacy` | `Sistema2020LegacyDbContext` |

Pueden compartir el mismo servidor MySQL de beta, pero deben utilizar bases lógicas separadas. `LegacyDbInitializer` crea la base Legacy si no existe y requiere permisos DDL. No apuntar ninguna de estas variables a Aiven ni a producción.

Las tres cadenas deben usar el endpoint TCP público de Railway (host y puerto asignados por TCP Proxy), usuario, contraseña y el nombre de su base correspondiente. La API debe conectarse con TLS cuando el endpoint lo soporte. Nunca guardar cadenas reales, passwords ni tokens en Git.

## Variables de entorno del API beta en Render

Configurar solamente en el servicio beta de Render:

- `ASPNETCORE_ENVIRONMENT=Production`
- `DatabaseProvider=MySql`
- `DeploymentSettings__Mode=Cloud`
- `DeploymentSettings__SkipMigrations=false` (solo cuando el esquema vacío y las migraciones ya hayan sido revisados)
- `AllowedOrigins` con el origen exacto del frontend beta.
- `ConnectionStrings__mysql-system`
- `ConnectionStrings__mysql-identity`
- `ConnectionStrings__LegacyConnection`
- `JwtConfig__Secret`: secreto aleatorio nuevo y exclusivo para beta. No reutilizar el JWT secret de producción.
- `JwtConfig__Issuer=SistemaSatHospitalarioAPI`
- `JwtConfig__Audience=SistemaSatHospitalario_PWA`

Mantener las credenciales como variables secretas de Render/Railway, nunca como GitHub Actions secrets salvo que un workflow realmente las necesite. El pipeline de esta rama no necesita tokens de Railway, Render, ni credenciales de bases de datos.

## Variables que NO hay que rotar ahora

- No cambiar `JwtConfig__Secret`, connection strings ni SMTP del servicio principal.
- No cambiar `RENDER_DEPLOY_HOOK_URL` ni secretos de producción en GitHub.
- El JWT secret de beta se generará por separado cuando se cree el servicio beta.
- Las contraseñas de MySQL se generarán en Railway al desplegar el template; no se escriben en este repositorio.

## Inicialización y pruebas

La API ejecuta inicializadores para Identity, System y Legacy al arrancar, salvo que `DeploymentSettings:SkipMigrations=true`.
No desplegar antes de tener las tres bases aisladas y verificar que se pueden crear tablas. La primera inicialización puede ejecutar migraciones y seeders. El inicializador Legacy también ejecuta SQL de sincronización de convenios; por eso debe apuntar exclusivamente a la base beta vacía.

Secuencia:
1. Confirmar elegibilidad Free en Railway.
2. Crear la instancia MySQL beta única y su volumen persistente.
3. Crear el endpoint TCP Proxy; protegerlo con password fuerte y TLS cuando corresponda.
4. Crear los tres esquemas lógicos y credenciales con permisos limitados.
5. Crear servicios beta separados en Render desde esta rama.
6. Configurar secretos solo en Render.
7. Ejecutar migraciones y smoke tests con datos sintéticos.
8. Verificar logs, conexión, autenticación, CORS y consumo.
9. No reemplazar Aiven ni promover cambios a producción hasta aprobación explícita.

## Seguridad

- No incluir secretos, dumps ni datos de pacientes en GitHub.
- No publicar el puerto de MySQL sin password fuerte y reglas de acceso revisadas.
- No utilizar el usuario root en conexiones de aplicación una vez creada la cuenta de servicio con permisos limitados.
- El servicio beta y su JWT deben ser independientes de producción.
- Si Railway no garantiza el crédito gratuito o el servicio excede el límite mensual, detener las pruebas y no permitir cargos.

## CI de esta rama

`.github/workflows/railway-beta-validation.yml` compila API, ejecuta pruebas automatizadas y compila Angular.
No publica imágenes, no despliega servicios y no lee secretos.
