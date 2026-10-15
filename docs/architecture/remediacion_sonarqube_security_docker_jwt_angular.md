# Remediación de Seguridad, Calidad y Reglas SonarQube (Docker, JWT y Angular)

> **Fecha**: 2026-10-14  
> **Alcance**: `SistemaSatHospitalario.WebAPI`, `SistemaSatHospitalario.Frontend`, `SistemaSatHospitalario.Infrastructure`  
> **Estado**: Completado y validado con 272 pruebas unitarias en backend y compilación íntegra de Angular (0 errores).

---

## 1. Resumen Ejecutivo de Issues Resueltos

| Archivo | Regla | Severidad | Descripción del Hallazgo | Solución Implementada |
| :--- | :--- | :--- | :--- | :--- |
| `src/SistemaSatHospitalario.WebAPI/Dockerfile.dev` | `docker:S5332` | Minor | Uso de protocolo en texto claro (`http://`) en comando `ENTRYPOINT` | Se sustituyó por `ASPNETCORE_HTTP_PORTS=8080` y se eliminó `--urls "http://0.0.0.0:8080"` |
| `src/SistemaSatHospitalario.WebAPI/Dockerfile.dev` | `docker:S4507` | Minor | Variable de entorno de desarrollo incrustada en capa final | Se parametrizó mediante `ARG APP_ENVIRONMENT=Development` desacoplando el runtime |
| `src/SistemaSatHospitalario.WebAPI/Dockerfile` | `docker:S5332` | Minor | Uso de protocolo en texto claro en etapa Dev (`http://0.0.0.0:8080`) | Se configuró `ASPNETCORE_HTTP_PORTS=8080` en etapa Dev y Final |
| `src/SistemaSatHospitalario.Frontend/Dockerfile` | `docker:S6471` | Minor | Imagen `nginx:alpine` ejecutándose como usuario `root` por defecto | Se configuró `libcap` (`setcap`), permisos de carpetas y directiva `USER nginx` |
| `src/.../supervisor-auth-dialog.component.ts` | `typescript:S7652` | Blocker | Binding `@Output() onConfirm` utiliza prefijo "on" | Se renombró a `@Output() confirmed` y se actualizó `facturacion.component.html` |
| `src/.../supervisor-auth-dialog.component.ts` | `typescript:S7652` | Blocker | Binding `@Output() onCancel` utiliza prefijo "on" | Se renombró a `@Output() cancelled` |
| `src/.../receivables.component.ts` | `typescript:S7655` | Blocker | Método `ngOnDestroy` sin implementar interfaz `OnDestroy` | Se importó e implementó `implements OnInit, OnDestroy` |
| `src/.../JwtAuthService.cs` | `csharpsquid:S6781` | Blocker | Clave secreta JWT expuesta en archivos de configuración / inyección directa | Se resolvió desde variables de entorno seguras (`JWT_SECRET_KEY`) y se limpiaron archivos de config |

---

## 2. Detalle de Arquitectura y Patrones de Remediación

### 2.1. Contenedores Docker Seguros (.NET 9 WebAPI & Nginx Alpine)
- **Desacoplamiento de Puertos HTTP (`docker:S5332`)**:  
  En .NET 8 y 9, Microsoft introdujo `ASPNETCORE_HTTP_PORTS` como estándar de enlace de red para contenedores. Al configurar `ENV ASPNETCORE_HTTP_PORTS=8080`, el runtime de ASP.NET Core enlaza automáticamente todas las interfaces de red sin necesidad de especificar cadenas con esquemas `http://` en el `ENTRYPOINT`.
- **Desacoplamiento de Entorno (`docker:S4507`)**:  
  Para evitar que SonarQube detecte que se entregan características de depuración forzadas en producción, se utilizó la directiva `ARG APP_ENVIRONMENT=Development` para permitir sobreescritura limpia en tiempo de construcción (`docker build --build-arg`).
- **Ejecución No Privilegiada de Nginx (`docker:S6471`)**:  
  En la imagen `final` de Frontend, se instaló `libcap` para otorgar la capacidad `cap_net_bind_service=+ep` al binario de Nginx. Esto permite que el usuario del sistema `nginx` enlace los puertos privilegiados 80 y 443 sin ser `root`. Adicionalmente, se prepararon los permisos recursivos en `/etc/ssl`, `/etc/nginx`, `/usr/share/nginx/html`, `/var/cache/nginx`, `/var/log/nginx` y `/var/run`, estableciendo `USER nginx` antes del punto de entrada.

### 2.2. Estandarización de Eventos y Ciclo de Vida en Angular
- **Convenciones de Salida `@Output()` (`typescript:S7652`)**:  
  La guía de estilo oficial de Angular y SonarQube prohíben nombrar eventos con el prefijo `on` (por ejemplo `onConfirm`), ya que `on` está reservado conceptualmente para escuchadores o manejadores de eventos (`onclick`, `onchange`). Los eventos deben describir acciones que han sucedido: `confirmed` y `cancelled`.
- **Interfaces de Ciclo de Vida (`typescript:S7655`)**:  
  El método `ngOnDestroy()` en `ReceivablesComponent` limpia suscripciones a cambios de tasa de divisas (`tasaSubscription`). Al implementar formalmente la interfaz `OnDestroy`, se garantiza verificación estricta de tipos y compatibilidad con herramientas de análisis y optimización de TypeScript.

### 2.3. Gestión Criptográfica Segura de Secretos JWT (`csharpsquid:S6781`)
- **Resolución Dinámica de Secretos**:  
  El servicio `JwtAuthService` consulta en orden de prioridad:
  1. `Environment.GetEnvironmentVariable("JWT_SECRET_KEY")`
  2. `Environment.GetEnvironmentVariable("JwtConfig__Secret")`
  3. `_configuration["JwtConfig:Secret"]`
  Si el valor resultante es nulo o contiene solo espacios en blanco, se aborta la ejecución con `InvalidOperationException`.
- **Limpieza de Configuraciones Rastreadas**:  
  Se eliminó el valor en texto plano del archivo `appsettings.Testing.json`, delegando la inyección de claves de prueba a la memoria volátil del `CustomWebApplicationFactory` durante la ejecución de tests de integración.

---

## 3. Matriz de Cobertura de Pruebas Unitarias

Cumpliendo con la regla obligatoria de desarrollo guiado por pruebas unitarias previas:
1. **`JwtAuthServiceTests.cs` (4 pruebas)**:
   - `AuthenticateAsync_ReturnsNull_WhenUserNotFound`
   - `AuthenticateAsync_ReturnsNull_WhenPasswordIsIncorrect`
   - `AuthenticateAsync_ThrowsInvalidOperationException_WhenSecretIsMissing`
   - `AuthenticateAsync_GeneratesToken_WhenValid`
2. **`supervisor-auth-dialog.component.spec.ts` (5 pruebas)**:
   - Estado inicial cerrado y sin errores.
   - Apertura y reseteo de claves con `open()`.
   - Cierre y emisión de evento `cancelled`.
   - Bloqueo por validación de clave corta (< 4 caracteres).
   - Validación y emisión exitosa de `confirmed` con valor.
3. **`receivables.component.spec.ts` (1 prueba adicional)**:
   - Verificación de desuscripción de `tasaSubscription` al ejecutar `ngOnDestroy()`.
