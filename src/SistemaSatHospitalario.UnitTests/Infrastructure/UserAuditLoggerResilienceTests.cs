using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class UserAuditLoggerResilienceTests
    {
        [Fact]
        public async Task UserAuditLogger_Should_Initialize_And_Log_Action_Without_Throwing_Exception()
        {
            // Arrange
            var logger = new UserAuditLogger(NullLogger<UserAuditLogger>.Instance);
            var cuentaId = Guid.NewGuid();

            // Act & Assert (Should not throw UnauthorizedAccessException or IOException)
            var exception = await Record.ExceptionAsync(async () =>
            {
                await logger.LogActionAsync("admin", "MODIFICACION_PRUEBA", cuentaId, "Prueba de resiliencia Docker");
            });

            Assert.Null(exception);
        }

        [Fact]
        public void UserAuditLogger_Should_Not_Use_Publicly_Writable_Temp_Directory()
        {
            // Arrange
            var logger = new UserAuditLogger(NullLogger<UserAuditLogger>.Instance);

            // Act
            var activeDir = logger.LogsDirectory;

            // Assert: SonarQube csharpsquid:S5443 compliance - No usar directorios temporalmente compartidos
            var tempRoot = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var currentDir = activeDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            Assert.False(string.Equals(currentDir, tempRoot, StringComparison.OrdinalIgnoreCase),
                "El directorio de auditoría no debe ser la raíz temporal compartida del sistema (csharpsquid:S5443).");
            Assert.False(currentDir.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase),
                "El directorio de auditoría NUNCA debe residir dentro de subdirectorios temporales de Path.GetTempPath() (csharpsquid:S5443).");
            Assert.True(Directory.Exists(activeDir), "El directorio de auditoría debe existir.");
        }

        [Fact]
        public void UserAuditLogger_Should_Resolve_Secure_Dedicated_Directory_In_Application_Or_UserProfile()
        {
            // Arrange & Act
            var logger = new UserAuditLogger(NullLogger<UserAuditLogger>.Instance);
            var activeDir = logger.LogsDirectory;

            // Assert: Verificar que la ruta pertenece a la aplicación o al perfil seguro del usuario
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            bool isUnderValidSecurePath = activeDir.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) ||
                                          (!string.IsNullOrEmpty(localAppData) && activeDir.StartsWith(localAppData, StringComparison.OrdinalIgnoreCase)) ||
                                          (!string.IsNullOrEmpty(appData) && activeDir.StartsWith(appData, StringComparison.OrdinalIgnoreCase)) ||
                                          (!string.IsNullOrEmpty(userProfile) && activeDir.StartsWith(userProfile, StringComparison.OrdinalIgnoreCase)) ||
                                          activeDir.StartsWith(Directory.GetCurrentDirectory(), StringComparison.OrdinalIgnoreCase);

            Assert.True(isUnderValidSecurePath, "El directorio de logs debe pertenecer a un ámbito privado seguro (BaseDirectory, LocalAppData, AppData, UserProfile o CurrentDirectory).");
        }

        [Fact]
        public async Task UserAuditLogger_Should_Handle_Null_Or_Special_Character_Usernames_Safely()
        {
            // Arrange
            var logger = new UserAuditLogger(NullLogger<UserAuditLogger>.Instance);
            var cuentaId = Guid.NewGuid();

            // Act & Assert
            var ex1 = await Record.ExceptionAsync(async () =>
            {
                await logger.LogActionAsync(string.Empty, "TEST_EMPTY", cuentaId, "Detalle");
            });

            var ex2 = await Record.ExceptionAsync(async () =>
            {
                await logger.LogActionAsync("user/with\\special chars", "TEST_SPECIAL", cuentaId, "Detalle");
            });

            Assert.Null(ex1);
            Assert.Null(ex2);
        }

        [Fact]
        public async Task UserAuditLogger_Should_Handle_Concurrent_Writes_Safely()
        {
            // Arrange
            var logger = new UserAuditLogger(NullLogger<UserAuditLogger>.Instance);
            var cuentaId = Guid.NewGuid();

            // Act: Run 10 parallel log writes
            var tasks = new Task[10];
            for (int i = 0; i < 10; i++)
            {
                int index = i;
                tasks[i] = logger.LogActionAsync($"user_{index % 3}", "CONCURRENT_TEST", cuentaId, $"Log item {index}");
            }

            var exception = await Record.ExceptionAsync(async () => await Task.WhenAll(tasks));

            // Assert
            Assert.Null(exception);
        }

        [Fact]
        public void LegacyErrorReportingService_Should_LogTrace_And_LogError_Without_Throwing()
        {
            // Arrange
            var legacyReporting = new LegacyErrorReportingService();

            // Act & Assert
            var traceEx = Record.Exception(() => legacyReporting.LogTrace("Trace test"));
            var errorEx = Record.Exception(() => legacyReporting.LogError("Error test", new InvalidOperationException("Test ex")));

            Assert.Null(traceEx);
            Assert.Null(errorEx);
        }
    }
}
