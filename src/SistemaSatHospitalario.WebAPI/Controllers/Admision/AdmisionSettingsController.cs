using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admin;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using System;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/settings")]
    [Route("api/admision/settings")]
    public class AdmisionSettingsController : ControllerBase
    {
        protected readonly IMediator _mediator;

        public AdmisionSettingsController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet("config")]
        public async Task<IActionResult> GetConfig()
        {
            return Ok(await _mediator.Send(new GetConfiguracionQuery()));
        }

        [HttpPost("config")]
        public async Task<IActionResult> UpdateConfig([FromBody] UpdateConfiguracionCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [AllowAnonymous]
        [HttpGet("tasa")]
        public async Task<IActionResult> GetTasa()
        {
            var tasa = await _mediator.Send(new GetTasaCambioQuery());
            return Ok(new { monto = tasa });
        }

        [HttpPost("tasa")]
        public async Task<IActionResult> UpdateTasa([FromBody] UpdateTasaCambioCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            return Ok(await _mediator.Send(new GetUsersQuery()));
        }

        [HttpPost("users")]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("roles")]
        public async Task<IActionResult> GetRoles()
        {
            return Ok(await _mediator.Send(new GetRolesQuery()));
        }

        [HttpPost("users/roles")]
        public async Task<IActionResult> UpdateUserRoles([FromBody] UpdateUserRolesCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [HttpGet("medicos/horarios")]
        public async Task<IActionResult> GetMedicosHorarios()
        {
            return Ok(await _mediator.Send(new GetMedicosHorariosQuery()));
        }

        [HttpPost("medicos/horarios/sync")]
        public async Task<IActionResult> SyncMedicoSchedules([FromBody] SyncMedicoSchedulesCommand command)
        {
            return Ok(await _mediator.Send(command));
        }

        [Authorize(Roles = "Admin,Administrador")]
        [HttpGet("audit/precios")]
        public async Task<IActionResult> GetPriceAuditLogs([FromQuery] DateTime? desde, [FromQuery] DateTime? hasta)
        {
            return Ok(await _mediator.Send(new GetPriceAuditLogsQuery { FechaDesde = desde, FechaHasta = hasta }));
        }
    }
}
