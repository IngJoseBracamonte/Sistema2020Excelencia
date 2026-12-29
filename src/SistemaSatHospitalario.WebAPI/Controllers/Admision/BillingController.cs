using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Commands;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize(Roles = AuthorizationConstants.AdminRoles + "," + AuthorizationConstants.AsistenteParticular + "," + AuthorizationConstants.AsistenteSeguro + "," + AuthorizationConstants.AsistenteDeSeguros + "," + AuthorizationConstants.AsistenteRX + "," + AuthorizationConstants.Medico + "," + AuthorizationConstants.Cajero + "," + AuthorizationConstants.AsistenteHospitalario + "," + AuthorizationConstants.AsistenteEmergencia)]
    [ApiController]
    [Route("api/[controller]")]
    public class BillingController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly IPdfService _pdfService;

        public BillingController(IMediator mediator, IPdfService pdfService)
        {
            _mediator = mediator;
            _pdfService = pdfService;
        }

        [HttpPost("CargarServicio")]
        [Idempotent]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CargarServicio([FromBody] CargarServicioACuentaCommand command)
        {
            // Enriquecimiento de Seguridad (V2.0 Core Extensions)
            command.IsPrivilegedUser = User.IsPrivileged();

            var result = await _mediator.Send(command);
            return Ok(new { 
                Message = "Servicio cargado exitosamente.", 
                CuentaId = result.CuentaId,
                DetalleId = result.DetalleId
            });
        }

        [HttpPost("CargarServiciosMasivo")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CargarServiciosMasivo([FromBody] CargarServiciosMasivoCommand command)
        {
            var result = await _mediator.Send(command);
            return Ok(new { 
                Message = "Servicios cargados masivamente con éxito.", 
                Resultados = result
            });
        }

        [HttpPost("AbrirCuenta")]
        [HttpPost("abrir-cuenta")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AbrirCuenta([FromBody] AbrirCuentaRequestDto dto)
        {
            if (dto == null)
            {
                return BadRequest(new { Error = "El cuerpo de la solicitud no puede estar vacío." });
            }

            Guid pacienteGuid = Guid.Empty;
            var pacIdStr = dto.PacienteId?.ToString()?.Trim();
            if (!string.IsNullOrEmpty(pacIdStr) && Guid.TryParse(pacIdStr, out var parsedGuid))
            {
                pacienteGuid = parsedGuid;
            }

            // Resolver AreaClinicaId / CamaId
            Guid? areaClinicaGuid = null;
            var areaStr = (dto.AreaClinicaId ?? dto.CamaId)?.ToString()?.Trim();
            if (!string.IsNullOrEmpty(areaStr) && Guid.TryParse(areaStr, out var parsedArea))
            {
                areaClinicaGuid = parsedArea;
            }

            // Resolver MedicoId
            Guid? medicoGuid = null;
            var medicoStr = dto.MedicoId?.ToString()?.Trim();
            if (!string.IsNullOrEmpty(medicoStr) && Guid.TryParse(medicoStr, out var parsedMedico))
            {
                medicoGuid = parsedMedico;
            }

            var command = new AbrirCuentaClinicaCommand
            {
                PacienteId = pacienteGuid,
                RawPacienteId = pacIdStr,
                TipoIngreso = dto.TipoIngreso ?? "Emergencia",
                ConvenioId = dto.ConvenioId,
                MedicoId = medicoGuid,
                AreaClinicaId = areaClinicaGuid,
                PermitirBypassExcepcionMedica = dto.PermitirBypassExcepcionMedica,
                Responsable = dto.Responsable
            };

            var accountId = await _mediator.Send(command);
            return Ok(new { 
                Message = "Cuenta clínica abierta exitosamente.", 
                CuentaId = accountId
            });
        }
        
        [HttpPost("SincronizarCarrito")]
        [Idempotent]
        [ActionName("SincronizarCarrito")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> SincronizarCarrito([FromBody] SyncCarritoCommand command)
        {
            // Enriquecimiento de Seguridad (V2.0 Core Extensions)
            command.UsuarioCarga = User.GetUserName();
            command.IsPrivilegedUser = User.IsPrivileged();

            var result = await _mediator.Send(command);
            return Ok(new { 
                Message = "Carrito sincronizado exitosamente.", 
                CuentaId = result.CuentaId,
                Detalles = result.Detalles
            });
        }

        [HttpPost("CloseAccount")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CloseAccount([FromBody] CloseAccountCommand command)
        {
            // Auto-poblar identidad del cajero (V2.0 Core Extensions)
            command.UsuarioId = User.GetUserId();
            command.UsuarioCajero = User.GetCajeroName();

            var result = await _mediator.Send(command);
            return Ok(new { 
                Message = "Cuenta cerrada y facturada exitosamente.", 
                ReciboId = result.ReciboId,
                CuentaPorCobrarId = result.CuentaPorCobrarId
            });
        }

        [HttpDelete("RemoveServicio")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RemoveServicio([FromQuery] Guid cuentaId, [FromQuery] Guid detalleId, [FromQuery] Guid? medicoId = null, [FromQuery] DateTime? horaCita = null)
        {
            var command = new RemoveServicioDeCuentaCommand 
            { 
                CuentaId = cuentaId, 
                DetalleId = detalleId,
                MedicoId = medicoId,
                HoraCita = horaCita
            };
            await _mediator.Send(command);
            return Ok(new { Message = "Servicio removido exitosamente de la cuenta." });
        }

        [HttpPost("CancelAppointment/{appointmentId}")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<IActionResult> CancelAppointment(Guid appointmentId)
        {
            var command = new AdminCancelAppointmentCommand { AppointmentId = appointmentId };
            await _mediator.Send(command);
            return Ok(new { Message = "Cita anulada administrativamente exitosamente." });
        }

        [HttpGet("Appointments")]
        [Authorize(Roles = "Admin,Administrador")]
        public async Task<IActionResult> GetAppointments([FromQuery] DateTime? fecha, [FromQuery] Guid? medicoId)
        {
            var query = new GetActiveAppointmentsQuery { Fecha = fecha, MedicoId = medicoId };
            var results = await _mediator.Send(query);
            return Ok(results);
        }

        [HttpGet("DailyBilledPatients")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetDailyBilledPatients([FromQuery] DateTime? fecha)
        {
            // Normalización de Fecha (V11.10): Si no se provee, usamos el día actual del servidor.
            // Usamos .Date para asegurar que el query reciba el inicio del día.
            var targetDate = fecha?.Date ?? DateTime.Today; 
            var query = new GetDailyBilledPatientsQuery { Fecha = targetDate };
            var results = await _mediator.Send(query);
            return Ok(results);
        }

        [HttpGet("nurse-audit-report")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetNurseAuditReport([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] string? nurseUsername)
        {
            var query = new GetNurseAuditReportQuery 
            { 
                StartDate = startDate, 
                EndDate = endDate, 
                NurseUsername = nurseUsername 
            };
            var results = await _mediator.Send(query);
            return Ok(results);
        }

        [HttpPost("ReservarTurno")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ReservarTurno([FromBody] ReservarTurnoTemporalCommand command)
        {
            command.UsuarioId = User.GetUserId();
            await _mediator.Send(command);
            return Ok(new { Message = "Turno reservado temporalmente." });
        }

        [HttpDelete("LiberarTurno")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> LiberarTurno([FromQuery] Guid medicoId, [FromQuery] DateTime horaPautada)
        {
            var command = new LiberarTurnoCommand 
            { 
                MedicoId = medicoId, 
                HoraPautada = horaPautada,
                UsuarioId = User.GetUserId()
            };
            await _mediator.Send(command);
            return Ok(new { Message = "Turno liberado." });
        }

        [HttpPost("BloquearHorario")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [Authorize] // Permite a cualquier usuario autenticado (Cajero, Asistente, etc.)
        public async Task<IActionResult> BloquearHorario([FromBody] BloquearHorarioCommand command)
        {
            var exito = await _mediator.Send(command);
            if (exito) return Ok(new { Message = "Horario bloqueado administrativamente." });
            return BadRequest(new { Error = "No se pudo bloquear el horario (podría tener una cita activa)." });
        }

        [HttpPost("ValidarCuenta")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Seguro,Asistente de Seguros")]
        public async Task<IActionResult> ValidarCuenta([FromBody] ValidarCuentaCommand command)
        {
            command.UsuarioValidador = User.GetUserName();
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Cuenta validada exitosamente." });
            return BadRequest(new { Error = "No se pudo validar la cuenta." });
        }

        [HttpPost("AuditarCuenta")]
        [Authorize(Roles = "Admin,Administrador,Supervisor")]
        public async Task<IActionResult> AuditarCuenta([FromBody] AuditarCuentaCommand command)
        {
            command.UsuarioAuditor = User.GetUserName();
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Cuenta marcada como auditada." });
            return BadRequest(new { Error = "No se pudo auditar la cuenta." });
        }

        [HttpPost("UpdateARMetadata")]
        public async Task<IActionResult> UpdateARMetadata([FromBody] UpdateARMetadataCommand command)
        {
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Metadata de documentos actualizada exitosamente." });
            return BadRequest(new { Error = "No se pudo actualizar la metadata de documentos." });
        }

        [HttpGet("OpenAccount/{pacienteId}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> GetOpenAccount(Guid pacienteId, [FromQuery] string? tipoIngreso)
        {
            var query = new GetOpenAccountQuery { PacienteId = pacienteId, TipoIngreso = tipoIngreso };
            var result = await _mediator.Send(query);
            if (result == null) return NoContent();
            return Ok(result);
        }

        [HttpGet("cuentas-administrativas")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Particular,Asistente Seguro,Asistente de Seguros,Asistente Hospitalario,Asistente de Emergencia,Enfermera,Enfermero,Enfermeria")]
        public async Task<IActionResult> GetCuentasAdministrativas(
            [FromQuery] string? searchTerm,
            [FromQuery] string? tipoIngreso,
            [FromQuery] string? estado,
            [FromQuery] Guid? sedeId = null)
        {
            var query = new GetCuentasAdministrativasQuery
            {
                SearchTerm = searchTerm,
                TipoIngreso = tipoIngreso,
                Estado = estado,
                SedeId = sedeId
            };
            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpPost("update-cuenta-administrativa")]
        [Authorize(Roles = "Admin,Administrador,Supervisor")]
        public async Task<IActionResult> UpdateCuentaAdministrativa([FromBody] UpdateCuentaAdministrativaCommand command)
        {
            command.UsuarioModificacion = User.GetUserName();
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Cuenta modificada administrativamente con éxito." });
            return BadRequest(new { Error = "No se pudo realizar la modificación de la cuenta." });
        }

        [HttpGet("cuenta-historial/{cuentaId}")]
        [Authorize(Roles = "Admin,Administrador,Supervisor")]
        public async Task<IActionResult> GetHistorialModificaciones(Guid cuentaId)
        {
            var query = new GetHistorialModificacionesQuery { CuentaServicioId = cuentaId };
            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpPost("actualizar-cortesia-detalle")]
        public async Task<IActionResult> ActualizarCortesiaDetalle([FromBody] ActualizarCortesiaDetalleCommand command)
        {
            var usuario = User.GetUserName() ?? User.Identity?.Name;
            if (string.IsNullOrWhiteSpace(usuario))
            {
                return Unauthorized(new { Message = "Sesión inválida o usuario no autenticado para modificar el estado de cortesía." });
            }

            command.UsuarioModificacion = usuario;
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Estado de cortesía del detalle actualizado con éxito." });
            return BadRequest(new { Error = "No se pudo actualizar el estado de cortesía." });
        }

        [HttpPost("revertir-checkout")]
        public async Task<IActionResult> RevertirCheckOut([FromBody] RevertirCheckOutCommand command)
        {
            var usuario = User.GetUserName() ?? User.Identity?.Name;
            if (string.IsNullOrWhiteSpace(usuario))
            {
                return Unauthorized(new { Message = "Sesión inválida o usuario no autenticado para revertir el check-out." });
            }

            command.UsuarioReversion = usuario;
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Check-Out revertido con éxito. La cuenta ha sido reabierta." });
            return BadRequest(new { Error = "No se pudo revertir el check-out." });
        }

        [HttpPost("devolver-insumo-cirugia")]
        public async Task<IActionResult> DevolverInsumoCirugia([FromBody] DevolverInsumoCirugiaCommand command)
        {
            var result = await _mediator.Send(command);
            if (result) return Ok(new { Message = "Devolución de insumo/medicamento de Quirófano procesada con éxito." });
            return BadRequest(new { Error = "No se pudo procesar la devolución." });
        }

        [HttpGet("cuentas/{cuentaId:guid}/responsable")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> ObtenerResponsableCuenta(Guid cuentaId)
        {
            var result = await _mediator.Send(new GetResponsablePorCuentaQuery { CuentaId = cuentaId });
            return Ok(result);
        }

        [HttpPost("cuentas/{cuentaId:guid}/responsable")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> RegistrarOActualizarResponsableCuenta(Guid cuentaId, [FromBody] SistemaSatHospitalario.Core.Application.DTOs.Admision.ResponsableIngresoDto dto)
        {
            if (dto == null)
            {
                return BadRequest(new { Error = "Los datos del responsable no pueden ser nulos." });
            }

            var result = await _mediator.Send(new RegistrarOActualizarResponsableCuentaCommand
            {
                CuentaId = cuentaId,
                Responsable = dto
            });

            return Ok(new {
                Message = "Responsable de cuenta guardado exitosamente.",
                Responsable = result
            });
        }

        [HttpPut("cuentas-administrativas/{cuentaId:guid}/medico-tratante")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Particular,Asistente Seguro,Asistente de Seguros,Asistente Hospitalario,Asistente de Emergencia,Enfermera,Enfermero,Enfermeria,Cajero")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> ActualizarMedicoTratanteCuenta(
            Guid cuentaId,
            [FromBody] ActualizarMedicoTratanteCuentaRequest request)
        {
            if (request == null)
                return BadRequest(new { Message = "La solicitud de médico tratante es obligatoria." });

            var result = await _mediator.Send(new ActualizarMedicoTratanteCuentaCommand
            {
                CuentaId = cuentaId,
                MedicoId = request.MedicoId,
                UsuarioModificacion = User.FindFirstValue(ClaimTypes.Name) ?? User.Identity?.Name ?? "Sistema"
            });

            if (!result)
                return NotFound(new { Message = "La cuenta clínica solicitada no existe." });

            return Ok(new { Success = true, MedicoId = request.MedicoId });
        }

        [HttpGet("cuentas-administrativas/{cuentaId:guid}/corte-pdf")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Particular,Asistente Seguro,Asistente de Seguros,Asistente Hospitalario,Asistente de Emergencia,Enfermera,Enfermero,Enfermeria,Cajero")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DescargarCorteCuentaPdf(Guid cuentaId, [FromQuery] string? diagnostico = null)
        {
            var data = await _mediator.Send(new GetCorteCuentaPdfQuery
            {
                CuentaId = cuentaId,
                Diagnostico = diagnostico
            });
            if (data == null)
            {
                return NotFound(new { Message = "La cuenta clínica solicitada no existe." });
            }

            var pdfBytes = _pdfService.GenerarCorteCuentaPdf(data);
            var cedulaLimpia = string.IsNullOrWhiteSpace(data.PacienteCedula) ? "PACIENTE" : data.PacienteCedula.Trim();
            var fileName = $"Corte_Cuenta_{cedulaLimpia}_{DateTime.Now:yyyyMMdd_HHmm}.pdf";
            return File(pdfBytes, "application/pdf", fileName);
        }
    }

    public class ActualizarMedicoTratanteCuentaRequest
    {
        public Guid? MedicoId { get; set; }
    }

    public class AbrirCuentaRequestDto
    {
        public object? PacienteId { get; set; }
        public string? TipoIngreso { get; set; }
        public int? ConvenioId { get; set; }
        public object? MedicoId { get; set; }
        public object? AreaClinicaId { get; set; }
        public object? CamaId { get; set; }
        public bool PermitirBypassExcepcionMedica { get; set; }
        public SistemaSatHospitalario.Core.Application.DTOs.Admision.ResponsableIngresoDto? Responsable { get; set; }
    }
}
