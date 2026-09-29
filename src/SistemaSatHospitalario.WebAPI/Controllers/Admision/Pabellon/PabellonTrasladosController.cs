using System;
using System.Security.Claims;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.WebAPI.DTOs.Pabellon;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision.Pabellon
{
    /// <summary>
    /// Controlador cohesivo para la gestión de camas, ingresos a quirófano y traslados postquirúrgicos (UCI / Hosp).
    /// Aplica SRP aislando la administración de ubicación y capacidad instalada de pacientes quirúrgicos.
    /// </summary>
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/Pabellon")]
    public class PabellonTrasladosController : ControllerBase
    {
        private readonly IMediator _mediator;

        public PabellonTrasladosController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema";

        /// <summary>
        /// Realiza el traslado de ubicación de un paciente quirúrgico a un Área y Cama/Quirófano seleccionados.
        /// </summary>
        [HttpPost("Ordenes/{id:guid}/Traslado")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> TrasladarPaciente(Guid id, [FromBody] TrasladarPacienteCirugiaRequest request)
        {
            var command = new TrasladarPacienteCirugiaCommand
            {
                OrdenCirugiaId = id,
                SedeDestinoId = request.SedeDestinoId,
                AreaClinicaCamaId = request.AreaClinicaCamaId,
                Observacion = request.Observacion,
                UsuarioId = CurrentUser,
                MontoEstanciaUsd = request.MontoEstanciaUsd
            };
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }
    }
}
