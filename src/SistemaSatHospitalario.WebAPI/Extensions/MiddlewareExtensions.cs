using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.Infrastructure.Identity.Contexts;
using SistemaSatHospitalario.Infrastructure.Persistence.Seeds;
using SistemaSatHospitalario.Infrastructure.Hubs;
using SistemaSatHospitalario.Infrastructure.Common.Helpers;
using System.Diagnostics;

namespace SistemaSatHospitalario.WebAPI.Extensions
{
    public static class MiddlewareExtensions
    {
        public static IApplicationBuilder UseCustomSecurityHeaders(this IApplicationBuilder app)
        {
            app.Use(async (context, next) =>
            {
                context.Response.Headers.Append("X-Frame-Options", "DENY");
                context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
                context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
                context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
                await next();
            });

            return app;
        }

        public static async Task UseDatabaseInitializationAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();
            var services = scope.ServiceProvider;
            var logger = services.GetRequiredService<ILogger<Program>>();
            var context = services.GetRequiredService<SatHospitalarioDbContext>();
            var configuration = services.GetRequiredService<IConfiguration>();

            try
            {
                logger.LogInformation("Iniciando secuencia de robustecimiento: verificando conexión a Base de Datos...");

                var canConnect = await WaitForDatabaseServerAsync(configuration, context, logger);
                if (!canConnect)
                {
                    throw new InvalidOperationException("No se pudo alcanzar el servidor de base de datos tras agotar los reintentos.");
                }

                await EnsureDatabasesExistAsync(configuration, logger);

                logger.LogInformation("Iniciando secuencia de inicialización de esquemas...");
                var initializers = services.GetServices<IDatabaseInitializer>();

                foreach (var initializer in initializers)
                {
                    logger.LogInformation("Ejecutando inicializador: {InitializerType}", initializer.GetType().Name);
                    await initializer.InitializeAsync();
                }

                logger.LogInformation("Secuencia de inicialización completada exitosamente.");
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "ERROR CRÍTICO durante la inicialización de bases de datos. La aplicación iniciará en modo degradado.");
            }
        }

        private static async Task<bool> WaitForDatabaseServerAsync(
            IConfiguration configuration,
            SatHospitalarioDbContext context,
            ILogger logger)
        {
            int retries = configuration.GetValue("DatabaseInitialization:MaxRetries", 15);
            int delaySeconds = configuration.GetValue("DatabaseInitialization:DelaySeconds", 4);

            var rawConStr = configuration.GetConnectionString("mysql-system")
                ?? context.Database.GetConnectionString()
                ?? string.Empty;

            for (int attempt = 1; attempt <= retries; attempt++)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(rawConStr))
                    {
                        var normalizedConnectionString =
                            ConnectionStringHelper.ConvertToMySqlConnectorConnectionString(rawConStr);
                        var serverBuilder = new MySqlConnectionStringBuilder(normalizedConnectionString) { Database = "" };
                        logger.LogDebug("Intento {Attempt}/{Total}: Probando conexión al servidor MySQL {Server}:{Port}...", attempt, retries, serverBuilder.Server, serverBuilder.Port);
                        using var serverConn = new MySqlConnection(serverBuilder.ConnectionString);
                        await serverConn.OpenAsync();
                    }
                    else
                    {
                        await context.Database.OpenConnectionAsync();
                        await context.Database.CloseConnectionAsync();
                    }

                    logger.LogInformation("Conexión al servidor de Base de Datos establecida correctamente en el intento {Attempt}.", attempt);
                    return true;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Intento {Attempt}/{Total} de conexión a BD en espera (recuperación post-apagado). Motivo: {ErrorMessage}", attempt, retries, ex.Message);
                    if (attempt < retries)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
                    }
                }
            }

            return false;
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "csharpsquid:S2077", Justification = "Database name is validated against strict alphanumeric regex; CREATE DATABASE DDL cannot be parameterized.")]
        private static async Task EnsureDatabasesExistAsync(IConfiguration configuration, ILogger logger)
        {
            var connStrings = new[] { "mysql-system", "mysql-identity", "LegacyConnection" };
            foreach (var connKey in connStrings)
            {
                var fullConStr = configuration.GetConnectionString(connKey);
                if (string.IsNullOrWhiteSpace(fullConStr))
                {
                    continue;
                }

                // Accept mysql:// URIs and conventional key/value strings uniformly.
                // Conversion errors are redacted by the helper to avoid logging credentials.
                var normalizedConnectionString =
                    ConnectionStringHelper.ConvertToMySqlConnectorConnectionString(fullConStr);
                var builder = new MySqlConnectionStringBuilder(normalizedConnectionString);
                var dbName = builder.Database;
                if (string.IsNullOrWhiteSpace(dbName) || !System.Text.RegularExpressions.Regex.IsMatch(dbName, @"^[a-zA-Z0-9_]+$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(250)))
                {
                    continue;
                }

                builder.Database = "";
                using var conn = new MySqlConnection(builder.ConnectionString);
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"CREATE DATABASE IF NOT EXISTS `{dbName}` CHARACTER SET utf8mb4;"; // NOSONAR csharpsquid:S2077
                await cmd.ExecuteNonQueryAsync();
                logger.LogInformation("Garantizada existencia de base de datos: {Database}", dbName);
            }
        }

        public static void MapCustomHubs(this WebApplication app)
        {
            app.MapHub<DashboardHub>("/hub/dashboard");
            app.MapHub<TasaHub>("/hub/tasa");
            app.MapHub<NotificationHub>("/hub/notifications");
        }
    }
}
