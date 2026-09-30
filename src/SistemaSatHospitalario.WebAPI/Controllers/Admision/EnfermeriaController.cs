using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Hubs;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
    [ApiController]
    [Route("api/[controller]")]
    public class EnfermeriaController : ControllerBase
    {
        private const string EventReceiveCamaUpdate = "ReceiveCamaUpdate";
        private readonly IMediator _mediator;
        private readonly IHubContext<DashboardHub> _hubContext;
        private readonly ICurrentUserService _currentUserService;

        public EnfermeriaController(IMediator mediator, IHubContext<DashboardHub> hubContext, ICurrentUserService currentUserService)
        {
            _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
            _hubContext = hubContext;
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        }

        [HttpPost("Triage")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RegistrarTriage([FromBody] RegistrarTriageYValoracionCommand command)
        {
            command.UsuarioRegistro = User.GetUserName();
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        [HttpPut("Triage")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ModificarTriage([FromBody] ModificarTriageYValoracionCommand command)
        {
            command.UsuarioRegistro = User.GetUserName();
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        [HttpGet("TriageHistorial/{cuentaId}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetTriageHistorial(Guid cuentaId)
        {
            var query = new GetTriageYValoracionHistoryQuery { CuentaServicioId = cuentaId };
            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpPost("Traslado")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> TrasladarPaciente([FromBody] TrasladarPacienteCommand command)
        {
            command.UsuarioTraslado = User.GetUserName();
            var result = await _mediator.Send(command);

            // Difundir la actualización de camas con la nueva versión del estado
            await _hubContext.Clients.All.SendAsync(EventReceiveCamaUpdate, new
            {
                VersionEstado = GlobalStateVersion.Increment()
            });

            return Ok(result);
        }

        [HttpPost("CambioCama")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RegistrarCambioCama([FromBody] RegistrarCambioCamaCommand command)
        {
            command.UsuarioCarga = _currentUserService.UserId;
            var result = await _mediator.Send(command);

            await _hubContext.Clients.All.SendAsync(EventReceiveCamaUpdate, new
            {
                VersionEstado = GlobalStateVersion.Increment()
            });

            return Ok(result);
        }

        [HttpPost("TrasladoArea")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RegistrarTrasladoArea([FromBody] RegistrarTrasladoAreaCommand command)
        {
            command.UsuarioTraslado = User.GetUserName();
            var result = await _mediator.Send(command);

            await _hubContext.Clients.All.SendAsync(EventReceiveCamaUpdate, new
            {
                VersionEstado = GlobalStateVersion.Increment()
            });

            return Ok(result);
        }

        [HttpPost("Alta")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RegistrarAltaPaciente([FromBody] RegistrarAltaPacienteCommand command)
        {
            command.UsuarioAlta = User.GetUserName();
            command.IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var result = await _mediator.Send(command);

            await _hubContext.Clients.All.SendAsync(EventReceiveCamaUpdate, new
            {
                VersionEstado = GlobalStateVersion.Increment()
            });

            return Ok(result);
        }
    }
}
