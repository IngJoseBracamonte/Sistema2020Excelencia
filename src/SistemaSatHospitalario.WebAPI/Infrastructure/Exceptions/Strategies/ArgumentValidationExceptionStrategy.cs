using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia para procesar parámetros de entrada o argumentos inválidos/nulos (SRP).
    /// </summary>
    public class ArgumentValidationExceptionStrategy : IExceptionStrategy
    {
        private readonly ILogger<ArgumentValidationExceptionStrategy> _logger;

        public ArgumentValidationExceptionStrategy(ILogger<ArgumentValidationExceptionStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public int Priority => 20;

        public bool CanHandle(Exception exception) => exception is ArgumentException;

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            _logger.LogWarning(exception, "Argumento o parámetro inválido en {Path}: {Message}", httpContext.Request.Path, exception.Message);
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                message = exception.Message,
                error = exception.Message,
                tipoError = "ParametroInvalido"
            }, cancellationToken);
        }
    }
}
