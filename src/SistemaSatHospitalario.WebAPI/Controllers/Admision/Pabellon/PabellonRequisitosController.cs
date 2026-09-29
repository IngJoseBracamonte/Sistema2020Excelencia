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
using SistemaSatHospitalario.WebAPI.DTOs.Pabellon;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision.Pabellon
{
    /// <summary>
    /// Controlador cohesivo para la gestión de requisitos preoperatorios y checklists quirúrgicos.
    /// Aplica SRP aislando la configuración y validación de protocolos de seguridad del paciente.
    /// </summary>
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/Pabellon")]
    public class PabellonRequisitosController : ControllerBase
    {
        private readonly IMediator _mediator;

        public PabellonRequisitosController(IMediator mediator)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
        }

        private string CurrentUser => User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema";

        /// <summary>
        /// Obtiene el catálogo maestro de requisitos quirúrgicos DB-Driven.
        /// </summary>
        [HttpGet("RequisitosCatalogo")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetRequisitosCatalogo([FromQuery] bool soloActivos = true)
        {
            var result = await _mediator.Send(new GetRequisitosCirugiaQuery { SoloActivos = soloActivos });
            return Ok(result);
        }

        /// <summary>
        /// Crea un nuevo requisito maestro quirúrgico DB-Driven.
        /// </summary>
        [HttpPost("RequisitosCatalogo")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CrearRequisitoCatalogo([FromBody] CreateRequisitoCirugiaCommand command)
        {
            var id = await _mediator.Send(command);
            return Ok(new { id });
        }

        /// <summary>
        /// Anexa un requisito preoperatorio a una orden de cirugía específica.
        /// </summary>
        [HttpPost("Ordenes/{id:guid}/Requisitos")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AddRequisitoAOrden(Guid id, [FromBody] AddRequisitoToOrdenCirugiaRequest request)
        {
            var command = new AddRequisitoToOrdenCirugiaCommand
            {
                OrdenCirugiaId = id,
                Nombre = request.Nombre,
                Descripcion = request.Descripcion,
                UsuarioId = CurrentUser
            };
            var result = await _mediator.Send(command);
            return Ok(new { id = result });
        }

        /// <summary>
        /// Remueve un requisito preoperatorio de una orden de cirugía.
        /// </summary>
        [HttpDelete("Ordenes/{id:guid}/Requisitos/{requisitoId:guid}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RemoveRequisitoDeOrden(Guid id, Guid requisitoId)
        {
            var command = new RemoveRequisitoFromOrdenCirugiaCommand
            {
                OrdenCirugiaId = id,
                RequisitoCirugiaId = requisitoId,
                UsuarioId = CurrentUser
            };
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Remueve todos los requisitos preoperatorios de una orden de cirugía de forma masiva.
        /// </summary>
        [HttpDelete("Ordenes/{id:guid}/Requisitos")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ClearRequisitosDeOrden(Guid id)
        {
            var command = new ClearRequisitosOrdenCirugiaCommand
            {
                OrdenCirugiaId = id,
                UsuarioId = CurrentUser
            };
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }

        /// <summary>
        /// Marca o desmarca un requisito de checklist para una orden de cirugía.
        /// </summary>
        [HttpPatch("Ordenes/{id:guid}/Requisitos/{requisitoId:guid}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ToggleRequisito(Guid id, Guid requisitoId, [FromBody] ToggleRequisitoRequest request)
        {
            var command = new ToggleRequisitoCirugiaCommand
            {
                OrdenCirugiaId = id,
                RequisitoCirugiaId = requisitoId,
                Cumplido = request.Cumplido,
                UsuarioId = CurrentUser
            };
            var result = await _mediator.Send(command);
            return Ok(new { success = result });
        }
    }
}
