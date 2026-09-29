using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions
{
    /// <summary>
    /// Contrato para la estrategia de contingencia del sistema ante excepciones no controladas (HTTP 500).
    /// </summary>
    public interface IFallbackSystemErrorStrategy
    {
        Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken);
    }
}
