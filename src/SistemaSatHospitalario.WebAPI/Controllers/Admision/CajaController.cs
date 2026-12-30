using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class CajaController : ControllerBase
    {
        private readonly IMediator _mediator;

        public CajaController(IMediator mediator)
        {
            _mediator = mediator;
        }

        /// <summary>
        /// Abre la Caja Diaria para el usuario actual. (Uso manual restringido a Administradores).
        /// </summary>
        [HttpPost("Abrir")]
        [Authorize(Roles = "Cajero,Supervisor,Admin,Administrador")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> AbrirCaja([FromBody] AbrirCajaCommand command)
        {
            command.UsuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? string.Empty;
            command.NombreUsuario = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue(JwtRegisteredClaimNames.Email) ?? "Usuario";

            var idCaja = await _mediator.Send(command);
            return Ok(new { Message = "Caja abierta con éxito.", CajaId = idCaja });
        }

        /// <summary>
        /// Cierra la caja activa del usuario actual con su declaración.
        /// </summary>
        [HttpPost("Cerrar")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> CerrarCaja([FromBody] JsonElement payload)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            CerrarCajaCommand command;

            if (payload.ValueKind == JsonValueKind.Array)
            {
                // Compatibilidad con el formulario anterior, que enviaba directamente una lista.
                var legacy = JsonSerializer.Deserialize<List<MetodoDeclaradoDto>>(payload.GetRawText(), options) ?? new List<MetodoDeclaradoDto>();
                command = new CerrarCajaCommand
                {
                    Declaraciones = legacy,
                    Observaciones = "Arqueo registrado mediante formato compatible."
                };
            }
            else
            {
                command = JsonSerializer.Deserialize<CerrarCajaCommand>(payload.GetRawText(), options)
                    ?? throw new BadHttpRequestException("El cuerpo del cierre de caja no es válido.");
            }

            command.UsuarioId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? string.Empty;
            var result = await _mediator.Send(command);
            return Ok(result);
        }

        /// <summary>
        /// Realiza el cierre total consolidado de todas las cajas del día (Fase 2).
        /// </summary>
        [HttpPost("Consolidar")]
        [Authorize(Roles = AuthorizationConstants.AdminRoles)]
        public async Task<IActionResult> ConsolidarCajas()
        {
            var result = await _mediator.Send(new ConsolidarCajasCommand());
            return Ok(result);
        }

        /// <summary>
        /// Fuerza el cierre de la caja abierta de un usuario. (Acceso Administrador).
        /// </summary>
        [HttpPost("ForzarCierre")]
        [Authorize(Roles = AuthorizationConstants.AdminRoles)]
        public async Task<IActionResult> ForzarCierre([FromBody] ForzarCierreCajaCommand command)
        {
            var result = await _mediator.Send(command);
            return Ok(new { Message = "Cierre de caja forzado con éxito.", CajaId = result });
        }

        [HttpGet("{cajaId:guid}/ActaPdf")]
        public async Task<IActionResult> DescargarActaCierreCaja(Guid cajaId)
        {
            var bytes = await _mediator.Send(new GetActaCierreCajaPdfQuery { CajaId = cajaId });
            return File(bytes, "application/pdf", $"Acta_Cierre_Caja_{cajaId}.pdf");
        }

        [HttpPost("{cajaId:guid}/Consolidar")]
        [Authorize(Roles = "Admin,Administrador,Supervisor")]
        public async Task<IActionResult> ConsolidarCajaIndividual(Guid cajaId)
        {
            var id = await _mediator.Send(new ConsolidarCajaIndividualCommand { CajaId = cajaId });
            return Ok(new { CajaId = id, Message = "Turno consolidado en bóveda." });
        }

        [HttpGet("{cajaId:guid}/Transacciones")]
        public async Task<IActionResult> ObtenerTransacciones(Guid cajaId)
        {
            var result = await _mediator.Send(new GetCajaTransaccionesQuery { CajaId = cajaId });
            return Ok(result);
        }

        /// <summary>
        /// Obtiene el historial de cierres para administración (Totales y por Usuario).
        /// </summary>
        [HttpGet("Historial")]
        [Authorize(Roles = AuthorizationConstants.AdminRoles)]
        public async Task<IActionResult> ObtenerHistorial([FromQuery] DateTime? desde, [FromQuery] DateTime? hasta, [FromQuery] string? usuarioId)
        {
            var query = new GetCajaSummariesQuery 
            { 
                Desde = desde ?? DateTime.UtcNow.AddDays(-7),
                Hasta = hasta ?? DateTime.UtcNow,
                UsuarioId = usuarioId
            };
            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpGet("MiTurno")]
        public async Task<IActionResult> ObtenerMiTurno()
        {
            var result = await _mediator.Send(new GetMiTurnoCajaQuery());
            return Ok(result);
        }

        [HttpGet("TableroAdmin")]
        [Authorize(Roles = "Admin,Administrador,Supervisor")]
        public async Task<IActionResult> ObtenerTableroAdmin(
            [FromQuery] DateTime? desde,
            [FromQuery] DateTime? hasta,
            [FromQuery] Guid? usuarioId,
            [FromQuery] Guid? sedeId,
            [FromQuery] int? estadoId)
        {
            var desdeValor = desde ?? SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper.Today();
            var hastaValor = hasta ?? desdeValor;
            var result = await _mediator.Send(new GetTableroAdminCajaQuery
            {
                Desde = desdeValor,
                Hasta = hastaValor,
                UsuarioId = usuarioId,
                SedeId = sedeId,
                EstadoId = estadoId
            });
            return Ok(result);
        }

        [HttpGet("Resumen")]
        [Authorize(Roles = AuthorizationConstants.AdminRoles)]
        public async Task<IActionResult> ObtenerResumen()
        {
            var resumen = await _mediator.Send(new ObtenerResumenCajasQuery());
            return Ok(resumen);
        }

        [HttpGet("PersonalReport")]
        public async Task<ActionResult<DailyClosingDto>> GetPersonalReport([FromQuery] string? userId)
        {
            var autenticado = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? string.Empty;
            var puedeConsultarOtro = User.IsInRole("Admin") || User.IsInRole("Administrador") || User.IsInRole("Supervisor");
            var target = puedeConsultarOtro && Guid.TryParse(userId, out _) ? userId! : autenticado;
            var result = await _mediator.Send(new GetDailyClosingQuery
            {
                UserId = target,
                Fecha = SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper.Today()
            });
            return Ok(result);
        }
    }
}
