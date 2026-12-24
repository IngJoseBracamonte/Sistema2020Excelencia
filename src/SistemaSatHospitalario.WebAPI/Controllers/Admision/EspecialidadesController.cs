using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class EspecialidadesController : ControllerBase
    {
        private readonly IMediator _mediator;

        public EspecialidadesController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var result = await _mediator.Send(new GetEspecialidadesQuery());
            return Ok(result);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateEspecialidadCommand command)
        {
            var id = await _mediator.Send(command);
            return Ok(id);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEspecialidadCommand command)
        {
            if (id != command.Id) return BadRequest();
            await _mediator.Send(command);
            return NoContent();
        }

        [HttpPatch("{id:guid}/consulta-default")]
        public async Task<IActionResult> SetConsultaDefault(Guid id, [FromBody] SetEspecialidadConsultaDefaultRequest request)
        {
            if (request == null || request.ServicioId == Guid.Empty)
                return BadRequest(new { message = "Debe indicar el servicio de consulta que desea vincular." });
            var result = await _mediator.Send(new SetEspecialidadConsultaDefaultCommand { EspecialidadId = id, ServicioId = request.ServicioId });
            if (result.Success) return NoContent();
            var response = new { code = result.ErrorCode.ToString(), message = result.Message };
            return result.ErrorCode switch
            {
                SetEspecialidadConsultaDefaultErrorCode.EspecialidadNotFound or
                SetEspecialidadConsultaDefaultErrorCode.ServicioNotFound => NotFound(response),
                SetEspecialidadConsultaDefaultErrorCode.ServicioAssignedToAnotherEspecialidad or
                SetEspecialidadConsultaDefaultErrorCode.ServicioAlreadyDefaultForAnotherEspecialidad => Conflict(response),
                _ => BadRequest(response)
            };
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            await _mediator.Send(new DeleteEspecialidadCommand { Id = id });
            return NoContent();
        }
    }

    public sealed class SetEspecialidadConsultaDefaultRequest
    {
        public Guid ServicioId { get; set; }
    }
}
