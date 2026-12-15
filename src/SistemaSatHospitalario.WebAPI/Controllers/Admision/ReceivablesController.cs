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
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    public class AnularLoteRequest
    {
        public string Motivo { get; set; } = string.Empty;
    }

    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReceivablesController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUserService;
        private readonly IPdfService _pdfService;

        public ReceivablesController(
            IMediator mediator,
            ICurrentUserService currentUserService,
            IPdfService pdfService)
        {
            _mediator = mediator;
            _currentUserService = currentUserService;
            _pdfService = pdfService;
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

        [HttpPost("SettleBatch")]
        [Idempotent]
        public async Task<ActionResult<SettleBatchARResultDto>> SettleBatchAR([FromBody] SettleBatchARCommand command)
        {
            command.UsuarioCarga = _currentUserService.UserId;
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        [HttpPost("Batch/{loteId:guid}/Anular")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<IActionResult> AnularBatchAR(Guid loteId, [FromBody] AnularLoteRequest request)
        {
            var command = new AnularLiquidacionLoteCxCCommand
            {
                LiquidacionLoteId = loteId,
                Motivo = request?.Motivo ?? string.Empty
            };
            var success = await _mediator.Send(command);
            return Ok(new
            {
                Message = "Lote de liquidación anulado exitosamente. Todas las cuentas asociadas fueron revertidas.",
                Success = success
            });
        }

        [HttpGet("Batch/{loteId:guid}/Pdf")]
        public async Task<IActionResult> GetBatchPdf(Guid loteId)
        {
            var data = await _mediator.Send(new GetLiquidacionLotePdfQuery { LiquidacionLoteId = loteId });
            if (data == null)
            {
                return NotFound(new { Message = "Lote de liquidación no encontrado." });
            }

            var pdfBytes = _pdfService.GenerarLiquidacionLotePdf(data, data.LogoBase64);
            return File(pdfBytes, "application/pdf", $"Relacion_Pago_{data.CodigoLote}.pdf");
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
