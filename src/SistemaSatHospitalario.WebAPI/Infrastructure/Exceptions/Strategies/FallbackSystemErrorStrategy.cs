using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Commands.System;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions.Strategies
{
    /// <summary>
    /// Estrategia de contingencia para errores internos no controlados del sistema (SRP - HTTP 500 Internal Server Error).
    /// Encapsula el registro detallado, la persistencia atómica de Error Tickets y el enmascaramiento de PII.
    /// </summary>
    public class FallbackSystemErrorStrategy : IFallbackSystemErrorStrategy
    {
        private readonly ILogger<FallbackSystemErrorStrategy> _logger;
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(500);

        public FallbackSystemErrorStrategy(ILogger<FallbackSystemErrorStrategy> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            _logger.LogError(exception, "Unhandled exception captured by FallbackSystemErrorStrategy at {RequestPath}", httpContext.Request.Path);

            var scrubbedMessage = ScrubPii(exception.Message);
            var scrubbedStack = ScrubPii(exception.StackTrace ?? string.Empty);

            var command = new CreateErrorTicketCommand
            {
                RequestPath = httpContext.Request.Path,
                MetodoHTTP = httpContext.Request.Method,
                MensajeExcepcion = scrubbedMessage,
                StackTrace = scrubbedStack,
                UsuarioAsociado = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Anonymous"
            };

            // Crear un scope DI fresco para persistir el ErrorTicket sin reusar DbContexts sucios
            try
            {
                using var scope = httpContext.RequestServices.CreateScope();
                var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
                var ticketId = await mediator.Send(command, cancellationToken);
                _logger.LogInformation("Generated Error Ticket {TicketId}", ticketId);
            }
            catch (Exception ex)
            {
                _logger.LogCritical(ex, "Failed to persist Error Ticket to database.");
            }

            httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await httpContext.Response.WriteAsJsonAsync(new
            {
                error = "Ha ocurrido un error inesperado en el sistema interno.",
                ticketId = "Verifique sus notificaciones o contacte a soporte si persiste.",
                devError = scrubbedMessage,
                devStack = scrubbedStack
            }, cancellationToken);
        }

        private static string ScrubPii(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            // Enmascarar números de 7+ dígitos (posibles IDs o Teléfonos)
            var scrubbed = System.Text.RegularExpressions.Regex.Replace(input, @"\d{7,}", "[MASKED_ID]", System.Text.RegularExpressions.RegexOptions.None, RegexTimeout);

            // Enmascarar PII común en mensajes de MySQL "entry '...' for key"
            scrubbed = System.Text.RegularExpressions.Regex.Replace(scrubbed, @"entry '([^']+)' for key", "entry '[MASKED_DATA]' for key", System.Text.RegularExpressions.RegexOptions.None, RegexTimeout);

            return scrubbed;
        }
    }
}
