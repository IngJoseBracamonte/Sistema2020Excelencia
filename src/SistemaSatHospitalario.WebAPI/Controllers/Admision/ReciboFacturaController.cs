using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReciboFacturaController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IPdfService _pdfService;
        private readonly ICurrentUserService _currentUserService;

        public ReciboFacturaController(IMediator mediator, IPdfService pdfService, ICurrentUserService currentUserService)
        {
            _mediator = mediator;
            _pdfService = pdfService;
            _currentUserService = currentUserService;
        }

        [HttpPost("RegistrarPagoMultidivisa")]
        [Idempotent]
        public async Task<IActionResult> RegistrarPago([FromBody] RegistrarReciboFacturaCommand command)
        {
            // Enriquecimiento de Auditoría (V15.0)
            command.CajeroUserId = User.Identity?.Name ?? "Sistama";
            
            var idRecibo = await _mediator.Send(command);
            return Ok(new 
            { 
                Message = "El pago multidivisa ha sido asimilado, los saldos se registraron a la Orden y Caja en sesión.", 
                ReciboId = idRecibo 
            });
        }

        [HttpPost("EmitirFactura")]
        [Authorize(Roles = "Admin,Administrador,Cajero")]
        public async Task<IActionResult> EmitirFactura([FromBody] EmitirFacturaFiscalCommand command)
        {
            command.UsuarioEmision = _currentUserService.UserId;
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Factura emitida formalmente." });
            return BadRequest(new { Error = "No se pudo emitir la factura." });
        }

        [HttpGet("{id}/Print")]
        public async Task<ActionResult<ReciboPdfDto>> GetPrintData(Guid id)
        {
            var result = await _mediator.Send(new GetReciboPdfQuery { ReciboId = id });
            if (result == null) return NotFound();
            return Ok(result);
        }

        [HttpGet("{id}/Download")]
        [AllowAnonymous] // Permitimos acceso directo para la pestaña de impresión (V12.4)
        public async Task<IActionResult> Download(Guid id)
        {
            // 1. Obtener datos serializados para el PDF
            var data = await _mediator.Send(new GetReciboPdfQuery { ReciboId = id });
            if (data == null) return NotFound("El recibo no existe.");
 
            // 2. Generar PDF vía QuestPDF
            var pdfBytes = _pdfService.GenerarReciboPdf(data);
 
            // 3. Retornar archivo para visualización en navegador
            return File(pdfBytes, "application/pdf", $"Recibo_{data.NumeroRecibo}.pdf");
        }

        [HttpPost("GeneratePdf")]
        public IActionResult GeneratePdf([FromBody] ReciboPdfDto data)
        {
            var pdfBytes = _pdfService.GenerarReciboPdf(data);
            return File(pdfBytes, "application/pdf", "Recibo_Prueba.pdf");
        }

        [HttpGet("MonitoringOrders")]
        public async Task<ActionResult<List<MonitoringOrderDto>>> GetMonitoringOrders()
        {
            return Ok(await _mediator.Send(new GetMonitoringOrdersQuery()));
        }

        [HttpGet("Worklist/{cuentaId}")]
        public async Task<ActionResult<WorklistDto>> GetWorklist(Guid cuentaId)
        {
            var result = await _mediator.Send(new GetWorklistQuery { CuentaId = cuentaId });
            if (result == null) return NotFound();
            return Ok(result);
        }

        [HttpPost("CompleteOrder/{cuentaId}")]
        public async Task<IActionResult> CompleteOrder(Guid cuentaId)
        {
            var user = User.Identity?.Name ?? "Bioanalista";
            var result = await _mediator.Send(new CompleteMonitoringOrderCommand { CuentaId = cuentaId, UsuarioCompleta = user });
            if (result) return Ok(new { Message = "Orden procesada con éxito." });
            return BadRequest(new { Error = "No se pudo marcar la orden como procesada." });
        }

        [HttpGet("PagosRegistrados")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<ActionResult<List<PagoPacienteAuditoriaDto>>> GetPagosRegistrados(
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] bool soloAnulados = false,
            [FromQuery] bool soloPosiblesDuplicados = false)
        {
            var result = await _mediator.Send(new GetPagosPacientesQuery
            {
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SoloAnulados = soloAnulados,
                SoloPosiblesDuplicados = soloPosiblesDuplicados
            });
            return Ok(result);
        }

        [HttpGet("LogsAnulaciones")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<ActionResult<List<LogAnulacionDto>>> GetLogsAnulaciones(
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] int limite = 300)
        {
            var result = await _mediator.Send(new GetLogsAnulacionesQuery
            {
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                Limite = limite
            });
            return Ok(result);
        }

        [HttpPost("Pagos/{id:guid}/Anular")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<IActionResult> AnularPagoPaciente(Guid id, [FromBody] AnularPagoPacienteRequest? request)
        {
            try
            {
                var result = await _mediator.Send(new AnularDetallePagoCommand
                {
                    DetallePagoId = id,
                    Motivo = request?.Motivo ?? string.Empty
                });
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPost("Pagos/{id:guid}/Restaurar")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<IActionResult> RestaurarPagoPaciente(Guid id)
        {
            try
            {
                var result = await _mediator.Send(new RestaurarDetallePagoCommand
                {
                    DetallePagoId = id
                });
                return Ok(new { success = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }
    }

    public class AnularPagoPacienteRequest
    {
        public string? Motivo { get; set; }
    }
}
