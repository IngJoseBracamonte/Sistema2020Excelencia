using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Commands.Inventario
{
    public class RestaurarOrdenCompraCommand : IRequest<bool>
    {
        public Guid OrdenCompraId { get; set; }
    }

    public class RestaurarOrdenCompraCommandHandler : IRequestHandler<RestaurarOrdenCompraCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger? _auditLogger;

        public RestaurarOrdenCompraCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            IUserAuditLogger? auditLogger = null)
        {
            _context = context;
            _currentUserService = currentUserService;
            _auditLogger = auditLogger;
        }

        public async Task<bool> Handle(RestaurarOrdenCompraCommand request, CancellationToken cancellationToken)
        {
            var orden = await _context.OrdenesCompraInventario
                .FirstOrDefaultAsync(o => o.Id == request.OrdenCompraId, cancellationToken);

            if (orden == null)
                throw new InvalidOperationException("La orden de compra solicitada no existe.");

            if (!orden.Anulada && orden.Estado != "Anulada")
                throw new InvalidOperationException("La orden de compra no se encuentra anulada.");

            // Anti-duplicidad: verificar que no exista ya otra orden activa con el mismo número de factura y proveedor
            var numFacturaLower = orden.NumeroFactura.ToLower();
            var existeActiva = await _context.OrdenesCompraInventario
                .AnyAsync(o => o.Id != orden.Id &&
                               !o.Anulada &&
                               o.Estado != "Anulada" &&
                               o.ProveedorId == orden.ProveedorId &&
                               o.NumeroFactura.ToLower() == numFacturaLower,
                          cancellationToken);

            if (existeActiva)
            {
                throw new InvalidOperationException(
                    $"No se puede restaurar la factura '{orden.NumeroFactura}' porque ya existe otra factura activa registrada con el mismo número para este proveedor.");
            }

            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;

            var motivoPrevio = orden.MotivoAnulacion ?? "Sin motivo previo";

            if (_context.MovimientosInsumo != null)
            {
                var movimientosIngreso = await _context.MovimientosInsumo
                    .Where(m => m.OrdenCompraId == orden.Id && m.TipoMovimiento == TipoMovimientoInsumo.Ingreso)
                    .ToListAsync(cancellationToken);

                foreach (var mov in movimientosIngreso)
                {
                    var insumo = _context.Insumos != null
                        ? await _context.Insumos.FirstOrDefaultAsync(i => i.Id == mov.InsumoId, cancellationToken)
                        : null;

                    StockSede? stockSede = null;
                    if (_context.StocksSedes != null)
                    {
                        stockSede = await _context.StocksSedes.FirstOrDefaultAsync(
                            s => s.InsumoId == mov.InsumoId && s.SedeId == mov.SedeId,
                            cancellationToken);

                        if (stockSede == null)
                        {
                            stockSede = new StockSede(mov.InsumoId, mov.SedeId, 0);
                            _context.StocksSedes.Add(stockSede);
                        }
                    }

                    stockSede?.RegistrarEntrada(mov.CantidadBase, insumo?.PermiteFraccionamiento ?? true);

                    var medidaEnum = (UnidadMedidaEnum)(mov.UnidadMedidaOriginalId > 0 ? mov.UnidadMedidaOriginalId : (insumo?.UnidadMedidaId ?? 1));
                    var movRestauracion = new MovimientoInsumo(
                        mov.InsumoId,
                        mov.SedeId,
                        TipoMovimientoInsumo.AjusteCierre,
                        new MovimientoCantidades(mov.CantidadBase, medidaEnum),
                        $"Reintegro de stock por restauración de factura anulada N° {orden.NumeroFactura}.",
                        userId,
                        null,
                        null);

                    _context.MovimientosInsumo.Add(movRestauracion);
                }
            }

            orden.Restaurar(userId);

            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";
            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.RestauracionOrdenCompra,
                orden.Id,
                $"Factura: '{orden.NumeroFactura}', MotivoAnulacionPrevio: '{motivoPrevio}'",
                $"Factura de compra N° '{orden.NumeroFactura}' restaurada junto con su stock y saldos (Monto: ${orden.MontoTotalUSD:F2} USD).",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}

