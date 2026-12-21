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
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.WebAPI.Controllers.Inventario
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class CuentasPorPagarController : ControllerBase
    {
        private readonly IMediator _mediator;
 
        public CuentasPorPagarController(IMediator mediator)
        {
            _mediator = mediator;
        }

        [HttpGet("ordenes")]
        public async Task<ActionResult<List<OrdenCompraInventarioDto>>> GetOrdenes(
            [FromQuery] string? estado,
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] bool soloAnuladas = false)
        {
            var query = new GetOrdenesCompraQuery
            {
                Estado = estado,
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SoloAnuladas = soloAnuladas
            };

            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpGet("ordenes-anuladas")]
        public async Task<ActionResult<List<OrdenCompraInventarioDto>>> GetOrdenesAnuladas(
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta)
        {
            var query = new GetOrdenesCompraQuery
            {
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SoloAnuladas = true
            };

            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpGet("ordenes/{id:guid}/entradas-inventario")]
        public async Task<ActionResult<TrazabilidadOrdenCompraDto>> GetEntradasInventarioPorOrden(Guid id)
        {
            var result = await _mediator.Send(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = id });
            if (result == null)
            {
                return NotFound(new { message = "Cuenta por pagar no encontrada." });
            }
            return Ok(result);
        }

        [HttpPost("ordenes/{id:guid}/anular")]
        public async Task<IActionResult> AnularOrden(
            Guid id,
            [FromBody] AnularOrdenCompraRequest? request)
        {
            try
            {
                var command = new AnularOrdenCompraCommand
                {
                    OrdenCompraId = id,
                    Motivo = request?.Motivo ?? "Anulación administrativa de factura de compra"
                };

                var result = await _mediator.Send(command);
                return Ok(new { success = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPost("ordenes/{id:guid}/restaurar")]
        public async Task<IActionResult> RestaurarOrden(Guid id)
        {
            try
            {
                var command = new RestaurarOrdenCompraCommand
                {
                    OrdenCompraId = id
                };

                var result = await _mediator.Send(command);
                return Ok(new { success = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPut("ordenes/{id:guid}/proveedor")]
        public async Task<IActionResult> ModificarProveedor(
            Guid id,
            [FromBody] ModificarProveedorOrdenCompraRequest request)
        {
            try
            {
                var command = new ModificarProveedorOrdenCompraCommand
                {
                    OrdenCompraId = id,
                    NuevoProveedorId = request.NuevoProveedorId,
                    Motivo = request.Motivo,
                    UsuarioNombre = User?.Identity?.Name ?? "Administrador"
                };

                var result = await _mediator.Send(command);
                if (!result) return NotFound(new { message = "Orden de compra no encontrada." });
                return Ok(new { success = true });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPost("registrar-pago")]
        [Idempotent]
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
            catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpGet("historial-pagos")]
        public async Task<ActionResult<List<PagoProveedorDto>>> GetHistorialPagos(
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] bool soloAnulados = false,
            [FromQuery] bool soloPosiblesDuplicados = false)
        {
            var query = new GetHistorialPagosQuery
            {
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SoloAnulados = soloAnulados,
                SoloPosiblesDuplicados = soloPosiblesDuplicados
            };

            var result = await _mediator.Send(query);
            return Ok(result);
        }

        [HttpPost("pagos/{id:guid}/anular")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<IActionResult> AnularPagoProveedor(
            Guid id,
            [FromBody] AnularOrdenCompraRequest? request)
        {
            try
            {
                var result = await _mediator.Send(new AnularPagoProveedorCommand
                {
                    PagoId = id,
                    Motivo = request?.Motivo ?? string.Empty
                });
                return Ok(new { success = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPost("pagos/{id:guid}/restaurar")]
        [Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]
        public async Task<IActionResult> RestaurarPagoProveedor(Guid id)
        {
            try
            {
                var result = await _mediator.Send(new RestaurarPagoProveedorCommand
                {
                    PagoId = id
                });
                return Ok(new { success = result });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (DbUpdateException ex)
            {
                return StatusCode(500, new { message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpGet("exportar-excel")]
        public async Task<IActionResult> ExportarExcel(
            [FromQuery] string? estado,
            [FromQuery] string? busqueda,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] bool soloAnuladas = false)
        {
            var bytes = await _mediator.Send(new ExportCuentasPorPagarQuery
            {
                Estado = estado,
                Busqueda = busqueda,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SoloAnuladas = soloAnuladas
            });

            var fileName = $"Cuentas_Por_Pagar_{DateTime.Now:yyyyMMdd}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
    }
}
