using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia que procesa excepciones de reglas de negocio y validación de dominio (SRP).
    /// </summary>
    public class DomainValidationExceptionStrategy : IExceptionStrategy
    {
        private readonly ILogger<DomainValidationExceptionStrategy> _logger;

        public DomainValidationExceptionStrategy(ILogger<DomainValidationExceptionStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public int Priority => 10;

        public bool CanHandle(Exception exception) =>
            exception is InvalidOperationException invEx && !invEx.Message.Contains("Sequence contains");

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            _logger.LogWarning(exception, "Regla de negocio no satisfecha en {Path}: {Message}", httpContext.Request.Path, exception.Message);
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                message = exception.Message,
                error = exception.Message,
                tipoError = "ReglaNegocio"
            }, cancellationToken);
        }
    }
}
