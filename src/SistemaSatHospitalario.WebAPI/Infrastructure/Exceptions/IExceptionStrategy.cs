using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions
{
    /// <summary>
    /// Contrato para estrategias de manejo de excepciones en la capa WebAPI.
    /// Cumple con ISP (Interface Segregation) y OCP (Open/Closed), permitiendo extender
    /// el manejo de nuevos tipos de error sin modificar la infraestructura existente.
    /// </summary>
    public interface IExceptionStrategy
    {
        /// <summary>
        /// Prioridad de evaluación (menor valor = mayor precedencia en la cadena de responsabilidad).
        /// </summary>
        int Priority { get; }

        /// <summary>
        /// Determina si esta estrategia es capaz de procesar la excepción especificada.
        /// </summary>
        bool CanHandle(Exception exception);

        /// <summary>
        /// Ejecuta el tratamiento, registro y serialización de la respuesta HTTP correspondiente.
        /// </summary>
        Task HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken);
    }
}
