using System;
using System.Security.Claims;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision.Pabellon
{
    /// <summary>
    /// Controlador cohesivo para la gestión, programación y agenda de Órdenes Quirúrgicas.
    /// Aplica SRP aislando el subdominio de órdenes del resto de la operativa hospitalaria.
    /// </summary>
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/Pabellon")]
    public class PabellonOrdenesController : ControllerBase
    {
        private readonly IMediator _mediator;

        public PabellonOrdenesController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema";

        /// <summary>
        /// Obtiene el listado de órdenes de cirugía filtradas por rango de fechas o estado.
        /// </summary>
        [HttpGet("Ordenes")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetOrdenes([FromQuery] DateTime? fechaInicio, [FromQuery] DateTime? fechaFin, [FromQuery] string? estado)
        {
            var result = await _mediator.Send(new GetOrdenesCirugiaQuery
            {
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                Estado = estado
            });
            return Ok(result);
        }

        /// <summary>
        /// Obtiene el cronograma para el Calendario Quirúrgico Total.
        /// </summary>
        [HttpGet("Calendario")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCalendario([FromQuery] DateTime? fechaInicio, [FromQuery] DateTime? fechaFin, [FromQuery] string? salaQuirofano, [FromQuery] string? estado)
        {
            var result = await _mediator.Send(new GetPabellonCalendarioQuery
            {
                FechaInicio = fechaInicio,
                FechaFin = fechaFin,
                SalaQuirofano = salaQuirofano,
                Estado = estado
            });
            return Ok(result);
        }

        /// <summary>
        /// Obtiene la lista maestra de pacientes quirúrgicos y su estado para el tablero y panel contextual.
        /// </summary>
        [HttpGet("Pacientes")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPacientes([FromQuery] string? busqueda, [FromQuery] string? estado)
        {
            var result = await _mediator.Send(new GetPacientesQuirurgicosListaQuery
            {
                Busqueda = busqueda,
                Estado = estado
            });
            return Ok(result);
        }

        /// <summary>
        /// Obtiene el detalle completo de una orden de cirugía, incluyendo sus logs de auditoría e insumos consumidos.
        /// </summary>
        [HttpGet("Ordenes/{id:guid}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetOrdenDetalle(Guid id)
        {
            var result = await _mediator.Send(new GetOrdenCirugiaDetalleQuery { OrdenCirugiaId = id });
            if (result == null) return NotFound(new { message = "Orden de cirugía no encontrada." });
            return Ok(result);
        }

        /// <summary>
        /// Crea y agenda una nueva orden de cirugía.
        /// </summary>
        [HttpPost("Ordenes")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CrearOrden([FromBody] CrearOrdenCirugiaCommand command)
        {
            command.UsuarioCreacion = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { id = result });
        }

        /// <summary>
        /// Cambia el estado de una orden de cirugía (Iniciar, Completar, Cancelar).
        /// </summary>
        [HttpPost("Ordenes/Estado")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CambiarEstado([FromBody] CambiarEstadoCirugiaCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Reprograma una cirugía requiriendo una nueva fecha/hora y motivo/observación obligatorios.
        /// </summary>
        [HttpPost("Reprogramar")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Reprogramar([FromBody] ReprogramarCirugiaCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }
    }
}
