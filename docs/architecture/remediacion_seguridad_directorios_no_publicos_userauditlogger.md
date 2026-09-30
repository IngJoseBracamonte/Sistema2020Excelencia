# Remediación de Seguridad: Prohibición de Directorios Públicamente Escribibles (csharpsquid:S5443)

## 1. Executive Summary
Esta remediación resuelve la vulnerabilidad crítica detectada por SonarQube / SonarCloud bajo la regla **csharpsquid:S5443** (*"Use a directory that is not publicly writable"*) en [UserAuditLogger.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Services/UserAuditLogger.cs). La vulnerabilidad se originaba por el uso de `Path.GetTempPath()` como mecanismo de contingencia para almacenar archivos de auditoría de usuarios (`audit_{usuario}.log`). La solución elimina de raíz cualquier dependencia de directorios temporales compartidos del sistema operativo, estableciendo una jerarquía de resolución de 5 niveles restringida a ámbitos privados y autenticados de la aplicación y del perfil del usuario en ejecución.

---

## 2. Diagnóstico del Problema y Riesgo de Seguridad

### A. Regla SonarQube csharpsquid:S5443 (CWE-377, CWE-379, OWASP A01:2021)
Los sistemas operativos proveen directorios temporales de escritura global (tales como `/tmp` en Linux con permisos `1777` o `%TEMP%` en Windows). Cuando una aplicación genera o persiste archivos en estos directorios utilizando nombres determinísticos o predecibles (`audit_{usuario}.log`):
1. **Condición de Carrera (Race Condition / TOCTOU):** Un atacante o proceso local sin privilegios puede pre-crear un archivo o enlace simbólico (*symlink*) con el mismo nombre antes de que la aplicación lo haga.
2. **Divulgación de Información (Information Disclosure):** Al residir en una carpeta accesible por otros procesos o usuarios del host, los registros de auditoría que contienen acciones de usuarios y GUIDs de cuentas clínicas hospitalarias quedan expuestos a lectura no autorizada.
3. **Manipulación o Denegación de Servicio (Data Tampering / DoS):** Un actor malicioso puede bloquear el archivo, corromper el contenido o redirigir la escritura a archivos críticos del sistema operativo mediante enlaces duros o simbólicos.

---

## 3. Solución Arquitectónica: Jerarquía de Directorios Privados

Se reemplaza todo uso de `Path.GetTempPath()` por una estrategia multi-nivel defensiva de resolución que garantiza que los logs **únicamente** se almacenen en directorios protegidos por el control de acceso del proceso:

```mermaid
flowchart TD
    Start([Inicio Resolución]) --> Tier1[Nivel 1: AppDomain BaseDirectory/Logs/UserAudits]
    Tier1 -->|Escribible?| Yes1[Retornar Ruta Primaria de la App]
    Tier1 -->|No| Tier2[Nivel 2: LocalApplicationData ~/.local/share o AppData/Local]
    Tier2 -->|Escribible?| Yes2[Retornar Ruta de Perfil Local]
    Tier2 -->|No| Tier3[Nivel 3: ApplicationData ~/.config o AppData/Roaming]
    Tier3 -->|Escribible?| Yes3[Retornar Ruta de Configuración de Usuario]
    Tier3 -->|No| Tier4[Nivel 4: UserProfile /home/app o %USERPROFILE%]
    Tier4 -->|Escribible?| Yes4[Retornar Carpeta Oculta .sistemasathospitalario]
    Tier4 -->|No| Tier5[Nivel 5: Working Directory /Logs/UserAudits]
    Tier5 -->|Escribible?| Yes5[Retornar Directorio de Trabajo Actual]
    Tier5 -->|No| SafeDisable[Desactivación Segura No Bloqueante en Disco]
    SafeDisable --> DBOnly[Auditoría Garantizada en MySQL HistorialModificacionCuentas]
```

### Invariantes de Seguridad Garantizados:
- **Cero Directorios Públicos:** No se invoca `Path.GetTempPath()`, ni variables de entorno públicas (`TEMP`, `TMP`, `TMPDIR`), ni rutas como `/tmp` o `\Windows\Temp`.
- **Constantes Centralizadas (csharpsquid:S1192):** Los literales `"SistemaSatHospitalario"`, `"Logs"` y `"UserAudits"` están declarados como constantes privadas inmutables (`AppFolderName`, `LogsFolderName`, `UserAuditsFolderName`).
- **Resiliencia Operativa Hospitalaria:** La auditoría primaria persiste transaccionalmente en la base de datos MySQL (`HistorialModificacionCuentas`). Los archivos en disco son un respaldo secundario; si ningún directorio privado es escribible, la aplicación registra un error estructurado mediante `ILogger` y continúa sin abortar la operación clínica.

---

## 4. Pruebas Unitarias de Verificación (TDD)
Se diseñaron e integraron pruebas automatizadas en [UserAuditLoggerResilienceTests.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Infrastructure/UserAuditLoggerResilienceTests.cs):
1. `UserAuditLogger_Should_Not_Use_Publicly_Writable_Temp_Directory`: Valida que `logger.LogsDirectory` no sea igual ni resida dentro de `Path.GetTempPath()`.
2. `UserAuditLogger_Should_Resolve_Secure_Dedicated_Directory_In_Application_Or_UserProfile`: Valida que el directorio activo pertenezca inequívocamente a los ámbitos seguros de la aplicación o del usuario.
3. `UserAuditLogger_Should_Handle_Concurrent_Writes_Safely`: Valida que múltiples hilos de auditoría concurrentes operen bajo semáforos asíncronos sin bloqueos ni excepciones.
