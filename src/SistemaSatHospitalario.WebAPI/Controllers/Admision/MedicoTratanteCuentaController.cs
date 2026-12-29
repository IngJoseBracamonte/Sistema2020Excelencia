using System;
using System.Security.Claims;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize(Roles = "Admin,Administrador,Supervisor,Cajero,Asistente Particular,Asistente Seguro,Asistente de Seguros,Asistente Hospitalario,Asistente de Emergencia,Enfermera,Enfermero,Enfermeria")]
    [ApiController]
    [Route("api/Billing")]
    public class MedicoTratanteCuentaController : ControllerBase
    {
        private readonly IMediator _mediator;

        public MedicoTratanteCuentaController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        [HttpPut("cuentas-administrativas/{cuentaId:guid}/medico-tratante")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> ActualizarMedicoTratanteCuenta(
            Guid cuentaId,
            [FromBody] ActualizarMedicoTratanteCuentaRequest request)
        {
            if (request == null)
                return BadRequest(new { Message = "La solicitud de médico tratante es obligatoria." });

            var result = await _mediator.Send(new ActualizarMedicoTratanteCuentaCommand
            {
                CuentaId = cuentaId,
                MedicoId = request.MedicoId,
                UsuarioModificacion = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema"
            });

            if (!result)
                return NotFound(new { Message = "La cuenta clínica solicitada no existe." });

            return Ok(new { Success = true, MedicoId = request.MedicoId });
        }
    }

    public class ActualizarMedicoTratanteCuentaRequest
    {
        public Guid? MedicoId { get; set; }
    }
}
