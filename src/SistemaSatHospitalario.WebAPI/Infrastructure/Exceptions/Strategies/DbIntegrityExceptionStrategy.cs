using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia para procesar violaciones de integridad referencial o restricciones únicas de base de datos (SRP - HTTP 400 Bad Request).
    /// </summary>
    public class DbIntegrityExceptionStrategy : IExceptionStrategy
    {
        private readonly ILogger<DbIntegrityExceptionStrategy> _logger;

        public DbIntegrityExceptionStrategy(ILogger<DbIntegrityExceptionStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public int Priority => 50;

        public bool CanHandle(Exception exception) => exception is DbUpdateException;

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var dbEx = (DbUpdateException)exception;
            var innerDetail = dbEx.InnerException?.Message ?? dbEx.Message;
            _logger.LogError(dbEx, "Violación de integridad referencial o clave única en base de datos en {Path}: {Details}", httpContext.Request.Path, innerDetail);
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                message = "Error de integridad de datos en la base de datos. Verifique que los identificadores y restricciones sean válidos.",
                error = innerDetail,
                tipoError = "IntegridadBaseDatos"
            }, cancellationToken);
        }
    }
}
