using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;

namespace SistemaSatHospitalario.WebAPI.Controllers.Inventario
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class CuentasPorPagarController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ILogger<CuentasPorPagarController> _logger;

        public CuentasPorPagarController(IMediator mediator, ILogger<CuentasPorPagarController> logger)
        {
            _mediator = mediator;
            _logger = logger;
        }

        [HttpGet("ordenes")]
        public async Task<ActionResult<List<OrdenCompraInventarioDto>>> GetOrdenes(
            [FromQuery] string? estado,
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta)
        {
            var query = new GetOrdenesCompraQuery
            {
                Estado = estado,
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta
            };

            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpPost("registrar-pago")]
        public async Task<ActionResult<PagoProveedorDto>> RegistrarPago([FromBody] RegistrarPagoProveedorRequest request)
        {
            if (request == null) return BadRequest(new { message = "La solicitud de pago es requerida." });

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = request.OrdenCompraId,
                MontoAbonadoUSD = request.MontoAbonadoUSD,
                TasaCambio = request.TasaCambio,
                MetodoPago = request.MetodoPago,
                Referencia = request.Referencia,
                Observaciones = request.Observaciones
            };

            try
            {
                var result = await _mediator.Send(command);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                var details = ex.InnerException?.Message ?? ex.Message;
                _logger.LogError(ex, "Error de base de datos al registrar pago a proveedor: {Details}", details);
                return StatusCode(500, new { message = $"Error de base de datos al procesar el pago: {details}" });
            }
            catch (Exception ex)
            {
                var details = ex.InnerException?.Message ?? ex.Message;
                _logger.LogError(ex, "Error interno inesperado al registrar pago a proveedor: {Message}", details);
                return StatusCode(500, new { message = $"Error interno al procesar el pago: {details}" });
            }
        }

        [HttpGet("historial-pagos")]
        public async Task<ActionResult<List<PagoProveedorDto>>> GetHistorialPagos(
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta)
        {
            var query = new GetHistorialPagosQuery
            {
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta
            };

            var result = await _mediator.Send(query);
            return Ok(result);
        }
    }
}
