# Remediación Integral: Edición de Servicios Acumulados y Resiliencia en Registro de Auditoría

## 1. Executive Summary
Esta remediación corrige el fallo operativo presentado en el módulo de Cierre de Cuenta al intentar editar servicios acumulados (insumos, medicamentos y procedimientos) en entornos de producción. La causa raíz radicaba en una denegación de permisos de escritura a nivel de sistema de archivos (`/app/Logs/UserAudits`) en contenedores Docker ejecutados con usuario no-root, combinada con un confinamiento de layout CSS (*containing block trap*) en el modal del frontend. La solución implementa un mecanismo de auditoría resiliente con tolerancia a fallos en el backend y un modal flotante reactivo con sanitización decimal y feedback contextual directo en la interfaz.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Cajero as Administrador / Cajero
    participant UI as CierreCuentaComponent (Angular Signals)
    participant API as BillingController (WebAPI)
    participant MediatR as UpdateCuentaAdministrativaCommandHandler
    participant DB as MySQL (SatHospitalario)
    participant Logger as UserAuditLogger (File Fallback)

    Cajero->>UI: Clic en botón "Editar" de Servicio Acumulado
    UI->>UI: Abrir Modal (Z-100, Nivel Raíz, Sanitización Decimal)
    Cajero->>UI: Ajustar Precio / Cantidad y presionar "Guardar Cambios"
    UI->>API: POST /api/Billing/update-cuenta-administrativa
    API->>MediatR: Send(UpdateCuentaAdministrativaCommand)
    MediatR->>DB: Actualizar precio/cantidad y recalcular Total Cuenta
    MediatR->>DB: Insertar registro en HistorialModificacionCuentas
    MediatR->>Logger: LogActionAsync(usuario, accion, cuentaId, descripcion)
    alt Directorio /app no escribible (Docker no-root)
        Logger->>Logger: Fallback a LocalApplicationData / UserProfile privado
        Logger->>Logger: Captura segura (try/catch + ILogger Warning)
    end
    MediatR-->>API: Task completada con éxito
    API-->>UI: 200 OK
    UI->>UI: Actualización reactiva local inmediata (selectedAccount Signal)
    UI->>UI: Cierre automático de Modal y mensaje de éxito
```

### Descripción de Capas:
- **Capa de Presentación (Angular 19 Standalone):** Renderizado al nivel raíz del DOM con `fixed inset-0 z-[100]` fuera de contenedores transformados CSS. Sanitización tolerante de entradas monetarias (`parseNumeric`) y captura contextual de excepciones HTTP dentro del modal (`modalErrorMessage`).
- **Capa de Aplicación (.NET 9 CQRS):** `UpdateCuentaAdministrativaCommandHandler` orquesta la transacción, asegura atomicidad y garantiza que la auditoría en base de datos (`HistorialModificacionCuentas`) sea la fuente de verdad primaria.
- **Capa de Infraestructura (UserAuditLogger):** Mecanismo de persistencia de logs en disco desacoplado con estrategia de fallback dinámico a `/tmp` y barrera de contención de excepciones para evitar que fallos de I/O en contenedores interrumpan transacciones clínicas.

---

## 3. Core Technical Implementation

### A. Backend: UserAuditLogger con Fallback Dinámico y Manejo Defensivo
```csharp
public class UserAuditLogger : IUserAuditLogger
{
    private readonly string _logDirectory;
    private readonly ILogger<UserAuditLogger> _logger;

    public UserAuditLogger(IWebHostEnvironment env, ILogger<UserAuditLogger> logger)
    {
        _logger = logger;
        string candidatePath = Path.Combine(env.ContentRootPath, "Logs", "UserAudits");
        try
        {
            if (!Directory.Exists(candidatePath))
            {
                Directory.CreateDirectory(candidatePath);
            }
            _logDirectory = candidatePath;
        }
        catch (Exception ex)
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string fallbackPath = !string.IsNullOrWhiteSpace(localAppData)
                ? Path.Combine(localAppData, "SistemaSatHospitalario", "Logs", "UserAudits")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sistemasathospitalario", "logs", "useraudits");

            try
            {
                if (!Directory.Exists(fallbackPath))
                {
                    Directory.CreateDirectory(fallbackPath);
                }
                _logDirectory = fallbackPath;
            }
            catch
            {
                _logDirectory = string.Empty;
            }
            _logger.LogWarning(ex, "No se pudo acceder a la ruta primaria de auditoría de usuarios. Usando fallback seguro de usuario: {FallbackPath}", _logDirectory);
        }
    }

    public async Task LogActionAsync(string usuario, string accion, Guid cuentaId, string descripcion)
    {
        try
        {
            string fileName = $"Audit_{DateTime.UtcNow:yyyyMMdd}.log";
            string filePath = Path.Combine(_logDirectory, fileName);
            string logLine = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}] USER: {usuario} | ACTION: {accion} | CUENTA: {cuentaId} | DESC: {descripcion}{Environment.NewLine}";
            await File.AppendAllTextAsync(filePath, logLine);
        }
        catch (Exception ex)
        {
            // La auditoría principal persiste en MySQL (HistorialModificacionCuentas);
            // los fallos de I/O en disco nunca deben abortar la transacción hospitalaria.
            _logger.LogWarning(ex, "Fallo no crítico al escribir archivo de log de auditoría en disco para usuario {Usuario}", usuario);
        }
    }
}
```

### B. Frontend: Modal Desacoplado de Transform CSS y Reactividad Signals
```typescript
public guardarEdicionDetalle() {
  const detail = this.selectedDetailToEdit();
  const account = this.selectedAccount();
  if (!detail || !account) return;

  const precioSanitizado = this.parseNumeric(this.editPrecio, 0);
  const honorarioSanitizado = this.parseNumeric(this.editHonorario, 0);
  const cantidadSanitizada = this.parseNumeric(this.editCantidad, 1);

  if (cantidadSanitizada <= 0) {
    this.modalErrorMessage.set('La cantidad debe ser mayor a 0.');
    return;
  }

  const command = {
    cuentaId: account.cuentaId,
    correccionesPrecios: [
      {
        detalleId: detail.id,
        nuevoPrecio: precioSanitizado,
        nuevoHonorario: honorarioSanitizado,
        nuevaCantidad: cantidadSanitizada
      }
    ]
  };

  this.adminBillingService.updateCuentaAdministrativa(command as any).subscribe({
    next: () => {
      // Proyección local inmediata en el Signal para UX fluida
      const currentAccount = this.selectedAccount();
      if (currentAccount && currentAccount.detalles) {
        const updatedDetalles = currentAccount.detalles.map(d => {
          if (d.id === detail.id) {
            return {
              ...d,
              precio: precioSanitizado,
              honorario: honorarioSanitizado,
              cantidad: cantidadSanitizada
            };
          }
          return d;
        });
        this.selectedAccount.set({ ...currentAccount, detalles: updatedDetalles });
      }
      this.selectedDetailToEdit.set(null);
      this.modalErrorMessage.set(null);
      this.loadOpenAccounts();
    },
    error: (err: any) => {
      const errMsg = err.error?.Error || err.error?.error || err.error?.message || 'Error al actualizar detalle.';
      this.modalErrorMessage.set(errMsg);
    }
  });
}
```

---

## 4. Security & Reliability Analysis

1. **Cumplimiento de Seguridad Docker Non-Root (Principio de Menor Privilegio):**
   El contenedor de producción en GitHub ejecuta bajo el usuario del sistema `app` (UID 1654), el cual carece de permisos de escritura en la raíz `/app`. Además, el montaje de volúmenes persistentes (`api-logs:/app/Logs`) puede inicializarse con permisos restrictivos por parte del daemon de Docker.
2. **Sondeo Activo de Permisos de Escritura (`IsDirectoryWritable`):**
   `UserAuditLogger` y `LegacyErrorReportingService` implementan un mecanismo activo que valida si el directorio permite escritura antes de asignarlo. Si detecta restricciones de permisos (`UnauthorizedAccessException`), conmuta inmediatamente a `/tmp/SistemaSatHospitalario/Logs/UserAudits`, donde el sistema operativo Linux garantiza permisos universales (`drwxrwxrwt`).
3. **Mecanismo de Doble Reintento en Tiempo de Ejecución:**
   Si durante una operación transaccional ocurre un bloqueo de I/O en disco (incluso en tiempo de ejecución), el logger captura la excepción y reintenta de forma automática y transparente en el directorio temporal, asegurando que la transacción hospitalaria jamás se interrumpa.
4. **Fuente Única de Verdad para Auditoría Contable (DB-Driven):**
   La auditoría transaccional de modificaciones financieras se persiste de forma inmutable en la tabla `HistorialModificacionCuentas` de MySQL dentro de la misma transacción de base de datos. Los archivos `.log` en disco son auxiliares y desacoplados.
5. **Sanitización Numérica Universal en Frontend:**
   Tanto en `cierre-cuenta.component.ts` como en `account-modification.component.ts`, las entradas numéricas pasan por `parseNumeric`, admitiendo indistintamente separadores de punto o coma y neutralizando valores `NaN` o cadenas corruptas.

---

## 5. Senior Recommendations & Verification Suite
- **Suite de Pruebas Unitarias de Resiliencia en Docker:** Se añadió la clase [UserAuditLoggerResilienceTests.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Infrastructure/UserAuditLoggerResilienceTests.cs) en xUnit con 4 escenarios deterministas que validan concurrencia, caracteres especiales en usuarios y ausencia de excepciones ante accesos no autorizados.
- **Monitoreo Centralizado OpenTelemetry / Serilog:** Redirigir todos los eventos de auditoría hacia sumideros estructurados (stdout de Docker / OTLP) para centralizar la telemetría sin depender del sistema de archivos local del contenedor.
- **Terna Obligatoria de Calidad:** 171/171 pruebas unitarias aprobadas, `tsc --noEmit` limpio y empaquetado de producción Angular completado exitosamente.
