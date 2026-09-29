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
    /// Controlador cohesivo para la gestión de insumos, kits quirúrgicos y devoluciones a farmacia/almacén central.
    /// Aplica SRP encapsulando la logística y trazabilidad de materiales quirúrgicos.
    /// </summary>
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/Pabellon")]
    public class PabellonInsumosController : ControllerBase
    {
        private readonly IMediator _mediator;

        public PabellonInsumosController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema";

        /// <summary>
        /// Asigna y despacha un kit de insumos quirúrgicos personalizados a la orden y cuenta del paciente.
        /// </summary>
        [HttpPost("AsignarKit")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AsignarKit([FromBody] AsignarKitCirugiaCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Registra la devolución de insumos sobrantes y actualiza stock.
        /// </summary>
        [HttpPost("DevolucionInsumo")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DevolucionInsumo([FromBody] ProcesarDevolucionInsumoCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Solicita insumos ad-hoc de urgencia desde quirófano a almacén central.
        /// </summary>
        [HttpPost("SolicitarInsumoExtra")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> SolicitarInsumoExtra([FromBody] SolicitarInsumosExtraCommand command)
        {
            command.UsuarioId = CurrentUser;
            var id = await _mediator.Send(command);
            return Ok(new { id });
        }

        /// <summary>
        /// Despacha una solicitud ad-hoc desde almacén central al quirófano.
        /// </summary>
        [HttpPost("DespacharSolicitudExtra")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DespacharSolicitudExtra([FromBody] DespacharSolicitudExtraCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Procesa la devolución masiva de insumos de cirugía retornándolos a la Sede Principal.
        /// </summary>
        [HttpPost("DevolucionMasiva")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DevolucionMasiva([FromBody] ProcesarDevolucionCirugiaMasivaCommand command)
        {
            command.UsuarioId = CurrentUser;
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }
    }
}
