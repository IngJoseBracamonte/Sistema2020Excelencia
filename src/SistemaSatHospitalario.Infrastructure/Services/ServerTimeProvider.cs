using System;
using System.Data;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    /// <summary>
    /// Uses the local clock configured in the container by default.
    /// When ServerTime:UseDatabaseClock=true, SELECT NOW(6) is preferred so deployments
    /// using native MySQL on a Windows host can use that host's clock if WSL2 is out of sync.
    /// </summary>
    public sealed class ServerTimeProvider : IServerTimeProvider
    {
        private readonly IApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ServerTimeProvider> _logger;

        public ServerTimeProvider(
            IApplicationDbContext context,
            IConfiguration configuration,
            ILogger<ServerTimeProvider> logger)
        {
            _context = context;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<DateTime> GetNowAsync(CancellationToken cancellationToken = default)
        {
            if (!_configuration.GetValue<bool>("ServerTime:UseDatabaseClock"))
                return VenezuelaTimeHelper.Now();

            var connection = _context.Database.GetDbConnection();
            var closeConnectionAfterRead = connection.State != ConnectionState.Open;

            try
            {
                if (closeConnectionAfterRead)
                    await connection.OpenAsync(cancellationToken);

                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT NOW(6)";
                command.CommandTimeout = 3;

                var result = await command.ExecuteScalarAsync(cancellationToken);
                var databaseTime = result switch
                {
                    DateTime dateTime => dateTime,
                    DateTimeOffset dateTimeOffset => dateTimeOffset.DateTime,
                    string dateText => DateTime.Parse(dateText, CultureInfo.InvariantCulture),
                    _ => throw new InvalidOperationException("MySQL no devolvió una fecha/hora válida.")
                };

                return DateTime.SpecifyKind(databaseTime, DateTimeKind.Unspecified);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "No se pudo consultar SELECT NOW(6) en MySQL. Se utilizará el reloj local del contenedor.");
                return VenezuelaTimeHelper.Now();
            }
            finally
            {
                if (closeConnectionAfterRead && connection.State == ConnectionState.Open)
                {
                    try
                    {
                        await connection.CloseAsync();
                    }
                    catch (Exception exception)
                    {
                        _logger.LogDebug(exception, "No se pudo cerrar la conexión después de consultar la hora de MySQL.");
                    }
                }
            }
        }
    }
}
