using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    public class UserAuditLogger : IUserAuditLogger
    {
        private readonly ILogger<UserAuditLogger>? _logger;
        private readonly string _logsDirectory;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _userSemaphores = new();

        public string LogsDirectory => _logsDirectory;

        public UserAuditLogger(ILogger<UserAuditLogger>? logger = null)
        {
            _logger = logger;
            _logsDirectory = ResolveWritableLogsDirectory();
        }

        private static bool IsDirectoryWritable(string directoryPath)
        {
            try
            {
                if (!Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }

                var testFile = Path.Combine(directoryPath, $".probe_write_{Guid.NewGuid():N}.tmp");
                File.WriteAllText(testFile, "probe");
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private string ResolveWritableLogsDirectory()
        {
            // 1. Intentar carpeta estándar de la aplicación
            var preferredPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs", "UserAudits");
            if (IsDirectoryWritable(preferredPath))
            {
                return preferredPath;
            }
            _logger?.LogWarning("[UserAuditLogger] Sin permisos de escritura en {PreferredPath}. Probando alternativas...", preferredPath);

            // 2. Intentar carpeta en perfil local de usuario (LocalApplicationData)
            try
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(localAppData))
                {
                    var userPath = Path.Combine(localAppData, "SistemaSatHospitalario", "Logs", "UserAudits");
                    if (IsDirectoryWritable(userPath))
                    {
                        return userPath;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo verificar el perfil local de usuario.");
            }

            // 3. Fallback a subdirectorio dedicado y aislado en directorio temporal (prevención csharpsquid:S5443)
            var dedicatedTempPath = Path.Combine(Path.GetTempPath(), "SistemaSatHospitalario", "Logs", "UserAudits");
            try
            {
                if (!Directory.Exists(dedicatedTempPath))
                {
                    Directory.CreateDirectory(dedicatedTempPath);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo crear el subdirectorio dedicado primario en Temp. Intentando subdirectorio con ámbito de usuario.");
                var userScopedTemp = Path.Combine(Path.GetTempPath(), $"sat_{Environment.UserName}", "Logs", "UserAudits");
                try
                {
                    if (!Directory.Exists(userScopedTemp))
                    {
                        Directory.CreateDirectory(userScopedTemp);
                    }
                    dedicatedTempPath = userScopedTemp;
                }
                catch
                {
                    // Mantener la ruta del subdirectorio dedicado sin exponer la raíz pública
                }
            }

            _logger?.LogInformation("[UserAuditLogger] Directorio de auditoría activo: {ActivePath}", dedicatedTempPath);
            return dedicatedTempPath;
        }

        public async Task LogActionAsync(string usuario, string accion, Guid cuentaId, string descripcion)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(usuario))
                {
                    usuario = "sistema";
                }

                var cleanUsername = usuario.Trim().Replace(" ", "_").Replace("/", "_").Replace("\\", "_");
                var fileName = $"audit_{cleanUsername.ToLowerInvariant()}.log";
                var filePath = Path.Combine(_logsDirectory, fileName);

                var semaphore = _userSemaphores.GetOrAdd(cleanUsername.ToLowerInvariant(), _ => new SemaphoreSlim(1, 1));

                await semaphore.WaitAsync();
                try
                {
                    if (!Directory.Exists(_logsDirectory))
                    {
                        Directory.CreateDirectory(_logsDirectory);
                    }

                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                    var logEntry = $"[{timestamp}] Accion: {accion.ToUpperInvariant()} | Cuenta: {cuentaId} | Detalles: {descripcion}{Environment.NewLine}";

                    try
                    {
                        await File.AppendAllTextAsync(filePath, logEntry);
                    }
                    catch (Exception writeEx) when (writeEx is UnauthorizedAccessException or IOException)
                    {
                        // Fallback dinámico en tiempo de ejecución: si el directorio principal falló, usar subdirectorio dedicado aislado
                        var fallbackPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SistemaSatHospitalario", "Logs", "UserAudits");
                        if (string.IsNullOrWhiteSpace(fallbackPath) || !IsDirectoryWritable(fallbackPath))
                        {
                            fallbackPath = Path.Combine(Path.GetTempPath(), "SistemaSatHospitalario", "Logs", "UserAudits");
                        }

                        if (!Directory.Exists(fallbackPath))
                        {
                            Directory.CreateDirectory(fallbackPath);
                        }
                        var fallbackFile = Path.Combine(fallbackPath, fileName);
                        await File.AppendAllTextAsync(fallbackFile, logEntry);
                    }
                }
                finally
                {
                    semaphore.Release();
                }
            }
            catch (Exception ex)
            {
                // La auditoría en archivo plano es complementaria (la base transaccional ya persiste en HistorialModificacionCuenta)
                // NUNCA debe abortar una operación clínica/administrativa del hospital por fallos de I/O de disco.
                _logger?.LogError(ex, "[UserAuditLogger] Fallo no bloqueante al registrar auditoría en archivo para el usuario '{Usuario}', Acción '{Accion}'.", usuario, accion);
            }
        }
    }
}
