using System;
using System.Security.Claims;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision.Pabellon
{
    /// <summary>
    /// Controlador cohesivo para la gestión financiera quirúrgica: honorarios médicos, derecho de sala y cargos extras.
    /// Aplica SRP encapsulando la imputación de costos y honorarios de cirugías.
    /// </summary>
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/Pabellon")]
    public class PabellonFinanzasController : ControllerBase
    {
        private readonly IMediator _mediator;

        public PabellonFinanzasController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema";

        /// <summary>
        /// Actualiza honorarios de N médicos, derecho de sala y flag de alquiler de pabellón.
        /// </summary>
        [HttpPost("ActualizarHonorariosYPrecios")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ActualizarHonorariosYPrecios([FromBody] ActualizarHonorariosYPreciosCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Anexa un cargo extra (procedimiento, medicamento, insumo) a la cuenta durante una cirugía.
        /// </summary>
        [HttpPost("CargoExtra")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CargoExtra([FromBody] AnexarCargoExtraCirugiaCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }
    }
}
