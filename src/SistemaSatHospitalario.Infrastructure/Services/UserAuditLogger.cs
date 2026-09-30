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
        private const string AppFolderName = "SistemaSatHospitalario";
        private const string LogsFolderName = "Logs";
        private const string UserAuditsFolderName = "UserAudits";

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
            // 1. Intentar carpeta estándar de la aplicación (BaseDirectory/Logs/UserAudits)
            var preferredPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, LogsFolderName, UserAuditsFolderName);
            if (IsDirectoryWritable(preferredPath))
            {
                return preferredPath;
            }
            _logger?.LogWarning("[UserAuditLogger] Sin permisos de escritura en {PreferredPath}. Probando alternativas seguras no públicas...", preferredPath);

            // 2. Intentar carpeta en perfil local de usuario (LocalApplicationData: ~/.local/share o %LOCALAPPDATA%)
            try
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(localAppData))
                {
                    var userPath = Path.Combine(localAppData, AppFolderName, LogsFolderName, UserAuditsFolderName);
                    if (IsDirectoryWritable(userPath))
                    {
                        return userPath;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo verificar LocalApplicationData.");
            }

            // 3. Intentar carpeta en datos de aplicación de usuario (ApplicationData: ~/.config o %APPDATA%)
            try
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrWhiteSpace(appData))
                {
                    var appDataPath = Path.Combine(appData, AppFolderName, LogsFolderName, UserAuditsFolderName);
                    if (IsDirectoryWritable(appDataPath))
                    {
                        return appDataPath;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo verificar ApplicationData.");
            }

            // 4. Intentar carpeta privada en el directorio de usuario (UserProfile: /home/app o %USERPROFILE%)
            try
            {
                var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(userProfile))
                {
                    var userProfilePath = Path.Combine(userProfile, $".{AppFolderName.ToLowerInvariant()}", LogsFolderName.ToLowerInvariant(), UserAuditsFolderName.ToLowerInvariant());
                    if (IsDirectoryWritable(userProfilePath))
                    {
                        return userProfilePath;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo verificar UserProfile.");
            }

            // 5. Fallback a directorio de trabajo actual del proceso
            try
            {
                var workingDirPath = Path.Combine(Directory.GetCurrentDirectory(), LogsFolderName, UserAuditsFolderName);
                if (IsDirectoryWritable(workingDirPath))
                {
                    return workingDirPath;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "[UserAuditLogger] No se pudo verificar el directorio de trabajo actual.");
            }

            _logger?.LogError("[UserAuditLogger] No se encontró ningún directorio privado seguro con permisos de escritura. La auditoría en archivo plano se desactivará de forma no bloqueante.");
            return string.Empty;
        }

        private string? ResolveFallbackWritableDirectory()
        {
            // Intentar LocalApplicationData
            try
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(localAppData))
                {
                    var userPath = Path.Combine(localAppData, AppFolderName, LogsFolderName, UserAuditsFolderName);
                    if (IsDirectoryWritable(userPath))
                    {
                        return userPath;
                    }
                }
            }
            catch
            {
                // Fallback continuo
            }

            // Intentar UserProfile
            try
            {
                var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrWhiteSpace(userProfile))
                {
                    var userProfilePath = Path.Combine(userProfile, $".{AppFolderName.ToLowerInvariant()}", LogsFolderName.ToLowerInvariant(), UserAuditsFolderName.ToLowerInvariant());
                    if (IsDirectoryWritable(userProfilePath))
                    {
                        return userProfilePath;
                    }
                }
            }
            catch
            {
                // Fallback continuo
            }

            return null;
        }

        public async Task LogActionAsync(string usuario, string accion, Guid cuentaId, string descripcion)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_logsDirectory))
                {
                    return;
                }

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
                        // Fallback dinámico en tiempo de ejecución: si el directorio principal falló, usar perfil privado de usuario
                        var fallbackPath = ResolveFallbackWritableDirectory();
                        if (!string.IsNullOrWhiteSpace(fallbackPath))
                        {
                            if (!Directory.Exists(fallbackPath))
                            {
                                Directory.CreateDirectory(fallbackPath);
                            }
                            var fallbackFile = Path.Combine(fallbackPath, fileName);
                            await File.AppendAllTextAsync(fallbackFile, logEntry);
                        }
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
