using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia para procesar recursos solicitados inexistentes (SRP - HTTP 404 Not Found).
    /// </summary>
    public class NotFoundExceptionStrategy : IExceptionStrategy
    {
        private readonly ILogger<NotFoundExceptionStrategy> _logger;

        public NotFoundExceptionStrategy(ILogger<NotFoundExceptionStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public int Priority => 30;

        public bool CanHandle(Exception exception) => exception is KeyNotFoundException;

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            _logger.LogWarning(exception, "Recurso no encontrado en {Path}: {Message}", httpContext.Request.Path, exception.Message);
            httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                message = exception.Message,
                error = exception.Message,
                tipoError = "NoEncontrado"
            }, cancellationToken);
        }
    }
}
