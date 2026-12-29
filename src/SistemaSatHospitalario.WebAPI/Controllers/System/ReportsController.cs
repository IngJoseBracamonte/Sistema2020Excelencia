using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using System;
using System.Threading.Tasks;
using System.Security.Claims;

namespace SistemaSatHospitalario.WebAPI.Controllers.System
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ReportsController : ControllerBase
    {
        private readonly IMediator _mediator;

        public ReportsController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet("financial")]
        public async Task<IActionResult> ExportFinancial(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] bool auditMode = false,
            [FromQuery] string? tipoCartera = null,
            [FromQuery] bool? soloCompromiso = null,
            [FromQuery] bool? soloGarantia = null,
            [FromQuery] string? estado = null,
            [FromQuery] string? searchTerm = null,
            [FromQuery] bool? soloTasaFija = null)
        {
            // Solo Administradores pueden ver el modo auditoría
            bool canSeeAudit = User.IsInRole(AuthorizationConstants.Admin) || User.IsInRole(AuthorizationConstants.Administrador);
            bool finalAuditMode = auditMode && canSeeAudit;

            var query = new ExportFinancialReportQuery 
            { 
                StartDate = startDate, 
                EndDate = endDate, 
                IsAuditMode = finalAuditMode,
                TipoCartera = tipoCartera,
                SoloCompromiso = soloCompromiso,
                SoloGarantia = soloGarantia,
                Estado = estado,
                SearchTerm = searchTerm,
                SoloTasaFija = soloTasaFija
            };

            var fileBytes = await _mediator.Send(query);
            string prefijo = soloTasaFija == true ? "Reporte_CxC_TasaFija" : "Reporte_Financiero";
            string fileName = $"{prefijo}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";

            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        [HttpGet("cash-closing")]
        public async Task<IActionResult> ExportCashClosing([FromQuery] string? userId, [FromQuery] DateTime? date, [FromQuery] bool auditMode = false)
        {
            // Un cajero solo puede ver su propia caja a menos que sea Admin
            string? targetUserId = userId;
            bool isAdmin = User.IsInRole(AuthorizationConstants.Admin) || User.IsInRole(AuthorizationConstants.Administrador);
            
            if (!isAdmin)
            {
                targetUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                auditMode = false; // Forzar modo personal para no-admins
            }

            var query = new ExportCashierAuditQuery 
            { 
                UserId = targetUserId, 
                Date = date ?? DateTime.Today,
                IsAuditMode = auditMode && isAdmin
            };

            var fileBytes = await _mediator.Send(query);
            string userLabel = string.IsNullOrEmpty(targetUserId) ? "Global" : "Cajero";
            string fileName = $"Cierre_Caja_{userLabel}_{DateTime.Now:yyyyMMdd}.xlsx";

            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        [HttpGet("cierre-guardia")]
        public async Task<IActionResult> ExportCierreGuardia(
            [FromQuery] Guid? cajaId = null,
            [FromQuery] DateTime? fechaDesde = null,
            [FromQuery] TimeSpan? horaDesde = null,
            [FromQuery] DateTime? fechaHasta = null,
            [FromQuery] TimeSpan? horaHasta = null,
            [FromQuery] Guid? usuarioId = null,
            [FromQuery] string? responsableGuardia = null)
        {
            var puedeConsultarGlobal = User.IsInRole(AuthorizationConstants.Admin) ||
                                      User.IsInRole(AuthorizationConstants.Administrador) ||
                                      User.IsInRole("Supervisor");

            Guid? usuarioEfectivo = usuarioId;
            if (!puedeConsultarGlobal)
            {
                var claimUsuario = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!Guid.TryParse(claimUsuario, out var usuarioAutenticado))
                    return Unauthorized(new { Message = "No se pudo identificar el usuario autenticado." });

                // Un cajero nunca puede sustituir su identidad por un usuario enviado en query string.
                usuarioEfectivo = usuarioAutenticado;
            }

            try
            {
                var bytes = await _mediator.Send(new ExportCierreGuardiaQuery
                {
                    CajaId = cajaId,
                    FechaDesde = fechaDesde,
                    HoraDesde = horaDesde,
                    FechaHasta = fechaHasta,
                    HoraHasta = horaHasta,
                    UsuarioId = usuarioEfectivo,
                    ResponsableGuardia = responsableGuardia
                });

                var etiqueta = cajaId.HasValue ? cajaId.Value.ToString("N")[..8] : "Rango";
                var nombreArchivo = $"Cierre_Guardia_{etiqueta}_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx";
                return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", nombreArchivo);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new { Message = ex.Message });
            }
            catch (global::System.Collections.Generic.KeyNotFoundException ex)
            {
                return NotFound(new { Message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { Message = ex.Message });
            }
        }

        [HttpGet("appointments")]
        public async Task<IActionResult> ExportAppointments([FromQuery] DateTime? date, [FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(ReportType.Appointments, date, date, auditMode, "Reporte_Citas");
        }

        [HttpGet("diagnostics")]
        public async Task<IActionResult> ExportDiagnostics([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] string? tipo = null, [FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(ReportType.Diagnostics, startDate, endDate, auditMode, "Reporte_Estudios", null, tipo);
        }

        [HttpGet("billing-audit")]
        public async Task<IActionResult> ExportBilling([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] string? filterType = null, [FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(ReportType.Billing, startDate, endDate, auditMode, "Reporte_Ventas", null, filterType);
        }

        [HttpGet("guarantees")]
        public async Task<IActionResult> ExportGuarantees([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(ReportType.Guarantees, startDate, endDate, auditMode, "Reporte_Garantias");
        }

        [HttpGet("honorariums")]
        public async Task<IActionResult> ExportHonorariums(
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] Guid? medicoId = null,
            [FromQuery] TimeSpan? startTime = null,
            [FromQuery] TimeSpan? endTime = null,
            [FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(
                ReportType.Honorariums,
                startDate,
                endDate,
                auditMode,
                "Reporte_Honorarios",
                medicoId,
                null,
                startTime,
                endTime);
        }

        [HttpGet("patients")]
        public async Task<IActionResult> ExportPatients([FromQuery] bool auditMode = false)
        {
            return await ExportGeneric(ReportType.Patients, null, null, auditMode, "Reporte_Pacientes");
        }

        private async Task<IActionResult> ExportGeneric(
            ReportType type,
            DateTime? start,
            DateTime? end,
            bool auditMode,
            string baseName,
            Guid? medicoId = null,
            string? filterType = null,
            TimeSpan? startTime = null,
            TimeSpan? endTime = null)
        {
            bool canSeeAudit = User.IsInRole(AuthorizationConstants.Admin) || User.IsInRole(AuthorizationConstants.Administrador);
            var query = new ExportGenericListQuery 
            { 
                Type = type, 
                StartDate = start, 
                EndDate = end, 
                StartTime = startTime,
                EndTime = endTime,
                MedicoId = medicoId,
                FilterType = filterType,
                IsAuditMode = auditMode && canSeeAudit 
            };

            var fileBytes = await _mediator.Send(query);
            string fileName = $"{baseName}_{DateTime.Now:yyyyMMdd}.xlsx";

            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
    }
}
