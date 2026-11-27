using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Features.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ConveniosController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService? _currentUserService;

        public ConveniosController(IMediator mediator, ICurrentUserService? currentUserService = null)
        {
            _mediator = mediator;
            _currentUserService = currentUserService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            return Ok(await _mediator.Send(new GetConveniosQuery()));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateConvenioCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpPut]
        public async Task<IActionResult> Update([FromBody] UpdateConvenioCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            return Ok(await _mediator.Send(new DeleteConvenioCommand { Id = id }));
        }

        [HttpGet("{id}/precios")]
        public async Task<IActionResult> GetPrecios(int id)
        {
            return Ok(await _mediator.Send(new GetPreciosPorConvenioQuery(id)));
        }

        [HttpPost("precios")]
        public async Task<IActionResult> UpdatePrecio([FromBody] UpdateConvenioPerfilPrecioCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("tasa-fija")]
        public async Task<IActionResult> GetTasasFijas()
        {
            return Ok(await _mediator.Send(new GetConveniosTasaFijaQuery()));
        }

        [HttpPost("tasa-fija/batch")]
        public async Task<IActionResult> SaveTasasFijasBatch([FromBody] SaveConveniosTasaFijaBatchCommand command)
        {
            command.UsuarioConfiguroId = _currentUserService?.UserId;
            var count = await _mediator.Send(command);
            return Ok(new { Count = count, Message = "Configuración de convenios con tasa fija guardada exitosamente." });
        }

        [HttpDelete("tasa-fija/{convenioId:int}")]
        public async Task<IActionResult> RemoveTasaFija(int convenioId)
        {
            return Ok(await _mediator.Send(new RemoveConvenioTasaFijaCommand { ConvenioId = convenioId }));
        }
    }
}
