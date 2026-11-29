using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReceivablesController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUserService;

        public ReceivablesController(IMediator mediator, ICurrentUserService currentUserService)
        {
            _mediator = mediator;
            _currentUserService = currentUserService;
        }

        [HttpGet("Pending")]
        public async Task<ActionResult<List<PendingARDto>>> GetPendingAR(
            [FromQuery] string? searchTerm, 
            [FromQuery] string? estado,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] bool? soloCompromiso,
            [FromQuery] string? tipoCartera = null,
            [FromQuery] bool? soloGarantia = null,
            [FromQuery] bool? soloTasaFija = null)
        {
            // Senior Fix: Si el parámetro es nulo, blanco o "Todas", no filtramos por estado en el handler.
            string? filterEstado = string.IsNullOrWhiteSpace(estado) || estado.Equals("Todas", StringComparison.OrdinalIgnoreCase)
                                   ? null 
                                   : estado;
            
            var query = new GetPendingARQuery 
            { 
                SearchTerm = searchTerm, 
                Estado = filterEstado,
                StartDate = startDate,
                EndDate = endDate,
                SoloCompromiso = soloCompromiso,
                TipoCartera = tipoCartera,
                SoloGarantia = soloGarantia,
                SoloTasaFija = soloTasaFija
            };
            var results = await _mediator.Send(query);
            return Ok(results);
        }

        [HttpPost("Settle")]
        [Idempotent]
        public async Task<IActionResult> SettleAR([FromBody] SettleARCommand command)
        {
            command.UsuarioCarga = _currentUserService.UserId;
            var success = await _mediator.Send(command);
            return Ok(new { Message = "Cobro procesado exitosamente.", Success = success });
        }

        [HttpPost("Audit")]
        public async Task<IActionResult> AuditAR([FromBody] AuditARCommand command)
        {
            command.UsuarioAuditor = User.Identity?.Name ?? "Sistama";
            var success = await _mediator.Send(command);
            return Ok(new { Message = "Auditoría procesada exitosamente.", Success = success });
        }
    }
}
