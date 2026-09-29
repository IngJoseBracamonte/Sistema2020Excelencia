using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions;

namespace SistemaSatHospitalario.WebAPI.Infrastructure
{
    /// <summary>
    /// Despachador de estrategias de excepción para la canalización HTTP de ASP.NET Core (IExceptionHandler).
    /// Cumple estrictamente con SOLID:
    /// - SRP: Su única responsabilidad es orquestar la resolución y ejecución de la estrategia correspondiente.
    /// - OCP: Nuevos tipos de excepciones se incorporan añadiendo implementaciones de IExceptionStrategy sin modificar esta clase.
    /// - DIP: Depende exclusivamente de abstracciones (IEnumerable&lt;IExceptionStrategy&gt; e IFallbackSystemErrorStrategy).
    /// </summary>
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly List<IExceptionStrategy> _strategies;
        private readonly IFallbackSystemErrorStrategy _fallbackStrategy;

        public GlobalExceptionHandler(
            IEnumerable<IExceptionStrategy> strategies,
            IFallbackSystemErrorStrategy fallbackStrategy)
        {
            if (strategies == null) throw new ArgumentNullException(nameof(strategies));
            _strategies = strategies.OrderBy(s => s.Priority).ToList();
            _fallbackStrategy = fallbackStrategy ?? throw new ArgumentNullException(nameof(fallbackStrategy));
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            var strategy = _strategies.FirstOrDefault(s => s.CanHandle(exception));

            if (strategy != null)
            {
                await strategy.HandleAsync(httpContext, exception, cancellationToken);
                return true;
            }

            await _fallbackStrategy.HandleAsync(httpContext, exception, cancellationToken);
            return true;
        }
    }
}
