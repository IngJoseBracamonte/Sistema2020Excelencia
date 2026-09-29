using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia para procesar colisiones de concurrencia optimista (SRP - HTTP 409 Conflict).
    /// </summary>
    public class ConcurrencyExceptionStrategy : IExceptionStrategy
    {
        private readonly ILogger<ConcurrencyExceptionStrategy> _logger;

        public ConcurrencyExceptionStrategy(ILogger<ConcurrencyExceptionStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public int Priority => 40;

        public bool CanHandle(Exception exception) => exception is DbUpdateConcurrencyException;

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            _logger.LogWarning(exception, "Conflicto de concurrencia detectado en {Path}", httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                message = "Los datos fueron modificados por otra operación concurrente. Por favor recargue e intente de nuevo.",
                error = "DbUpdateConcurrencyConflict",
                tipoError = "Concurrencia"
            }, cancellationToken);
        }
    }
}
