using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize(Roles = AuthorizationConstants.AdminRoles + "," + AuthorizationConstants.Cajero + "," + AuthorizationConstants.Supervisor + "," + AuthorizationConstants.AsistenteDeSeguros + "," + AuthorizationConstants.Medico + "," + AuthorizationConstants.AsistenteRX + "," + AuthorizationConstants.AsistenteTomografia + "," + AuthorizationConstants.AsistenteHospitalario + "," + AuthorizationConstants.AsistenteEmergencia)]
    [ApiController]
    [Route("api/[controller]")]
    public class MedicosController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IPdfService _pdfService;

        public MedicosController(IMediator mediator, IPdfService pdfService)
        {
            _mediator = mediator;
            _pdfService = pdfService;
        }

        [HttpGet]
        public async Task<ActionResult<List<MedicoDto>>> GetAll()
        {
            return Ok(await _mediator.Send(new GetAllMedicosQuery()));
        }

        [HttpPost]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<ActionResult<Guid>> Create([FromBody] CreateMedicoCommand command)
        {
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        [HttpPut]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<ActionResult<bool>> Update([FromBody] UpdateMedicoCommand command)
        {
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<ActionResult<bool>> Delete(Guid id)
        {
            var result = await _mediator.Send(new DeleteMedicoCommand { Id = id });
            return Ok(result);
        }

        [HttpGet("reporte/honorarios")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<ActionResult<List<DoctorHonorariaDto>>> GetHonorariaReport()
        {
            return Ok(await _mediator.Send(new GetDoctorHonorariaReportQuery()));
        }

        [HttpGet("reporte/calculo-honorarios")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<ActionResult<List<DoctorHonorariumSummaryDto>>> GetHonorariumSummary(
            [FromQuery] DateTime startDate,
            [FromQuery] DateTime endDate,
            [FromQuery] Guid? medicoId = null,
            [FromQuery] TimeSpan? startTime = null,
            [FromQuery] TimeSpan? endTime = null)
        {
            var query = new GetDoctorHonorariumSummaryQuery
            {
                StartDate = startDate,
                EndDate = endDate,
                MedicoId = medicoId,
                StartTime = startTime,
                EndTime = endTime
            };
            return Ok(await _mediator.Send(query));
        }

        [HttpGet("reporte/calculo-honorarios/pdf")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<IActionResult> DescargarReporteHonorariosPdf(
            [FromQuery] DateTime startDate,
            [FromQuery] DateTime endDate,
            [FromQuery] Guid? medicoId = null,
            [FromQuery] TimeSpan? startTime = null,
            [FromQuery] TimeSpan? endTime = null)
        {
            var medicos = await _mediator.Send(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = startDate,
                EndDate = endDate,
                MedicoId = medicoId,
                StartTime = startTime,
                EndTime = endTime
            });

            var dto = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = startDate.Date + (startTime ?? TimeSpan.Zero),
                PeriodoHasta = endDate.Date
                    + (endTime ?? new TimeSpan(23, 59, 0))
                    + TimeSpan.FromMinutes(1)
                    - TimeSpan.FromTicks(1),
                FechaEmision = VenezuelaTimeHelper.Now(),
                GeneradoPor = User?.Identity?.Name ?? "Administración",
                EsIndividual = medicoId.HasValue,
                MedicoNombreFiltro = medicoId.HasValue ? medicos?.FirstOrDefault()?.MedicoNombre : null,
                Medicos = medicos ?? new List<DoctorHonorariumSummaryDto>()
            };

            var pdfBytes = _pdfService.GenerarReporteHonorariosMedicosPdf(dto);
            var fileName = medicoId.HasValue
                ? $"Reporte_Honorarios_Individual_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf"
                : $"Reporte_Honorarios_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf";
            return File(pdfBytes, "application/pdf", fileName);
        }
    }
}
