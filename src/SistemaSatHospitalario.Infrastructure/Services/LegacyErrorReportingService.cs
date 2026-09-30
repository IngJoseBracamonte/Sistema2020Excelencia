using System;
using System.IO;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    public class LegacyErrorReportingService : ILegacyErrorReportingService
    {
        private readonly string _logPath;

        public LegacyErrorReportingService()
        {
            var preferredDir = Environment.GetEnvironmentVariable("LEGACY_SYNC_LOG_DIR") ?? AppContext.BaseDirectory;
            if (IsDirectoryWritable(preferredDir))
            {
                _logPath = Path.Combine(preferredDir, "legacy_sync_log.txt");
            }
            else
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var userDir = !string.IsNullOrWhiteSpace(localAppData) ? Path.Combine(localAppData, "SistemaSatHospitalario", "Logs") : null;
                if (!string.IsNullOrWhiteSpace(userDir) && IsDirectoryWritable(userDir))
                {
                    _logPath = Path.Combine(userDir, "legacy_sync_log.txt");
                }
                else
                {
                    _logPath = Path.Combine(AppContext.BaseDirectory, "legacy_sync_log.txt");
                }
            }
        }

        private static bool IsDirectoryWritable(string directoryPath)
        {
            try
            {
                if (!Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }
                var testFile = Path.Combine(directoryPath, $".probe_{Guid.NewGuid():N}.tmp");
                File.WriteAllText(testFile, "probe");
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void LogTrace(string message)
        {
            try
            {
                var logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [TRACE] {message}{Environment.NewLine}";
                File.AppendAllText(_logPath, logEntry);
            }
            catch (Exception)
            {
                // Non-blocking fallback: logging failure must not interrupt business flow
            }
        }

        public void LogError(string message, Exception? ex = null)
        {
            try
            {
                var logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] {message}";
                if (ex != null)
                {
                    logEntry += $" | Exception: {ex.Message} | StackTrace: {ex.StackTrace}";
                }
                logEntry += Environment.NewLine;
                File.AppendAllText(_logPath, logEntry);
            }
            catch (Exception)
            {
                // Non-blocking fallback: logging failure must not interrupt business flow
            }
        }
    }
}
