using System;
using System.Collections.Generic;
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
    public class AnularOrdenCompraCommand : IRequest<bool>
    {
        public Guid OrdenCompraId { get; set; }
        public string? Motivo { get; set; }
    }

    public class AnularOrdenCompraCommandHandler : IRequestHandler<AnularOrdenCompraCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger? _auditLogger;

        public AnularOrdenCompraCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            IUserAuditLogger? auditLogger = null)
        {
            _context = context;
            _currentUserService = currentUserService;
            _auditLogger = auditLogger;
        }

        public async Task<bool> Handle(AnularOrdenCompraCommand request, CancellationToken cancellationToken)
        {
            var orden = await _context.OrdenesCompraInventario
                .FirstOrDefaultAsync(o => o.Id == request.OrdenCompraId, cancellationToken);

            if (orden == null)
                throw new InvalidOperationException("La orden de compra solicitada no existe.");

            if (orden.Anulada || orden.Estado == "Anulada")
                throw new InvalidOperationException("La orden de compra ya se encuentra anulada.");

            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;

            var motivoClean = string.IsNullOrWhiteSpace(request.Motivo)
                ? "Anulación administrativa de orden de compra"
                : request.Motivo.Trim();

            var estadoPrevio = orden.Estado;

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

                    var stockSede = _context.StocksSedes != null
                        ? await _context.StocksSedes.FirstOrDefaultAsync(
                            s => s.InsumoId == mov.InsumoId && s.SedeId == mov.SedeId,
                            cancellationToken)
                        : null;

                    var disponible = stockSede?.StockActual ?? 0m;
                    if (stockSede == null || disponible < mov.CantidadBase)
                    {
                        var nombreInsumo = insumo?.Nombre ?? mov.InsumoId.ToString();
                        throw new InvalidOperationException(
                            $"No se puede anular la compra porque el stock del insumo '{nombreInsumo}' ya fue despachado o consumido parcialmente (Disponible: {disponible:N2}, Requerido para reversar: {mov.CantidadBase:N2}).");
                    }

                    stockSede.RegistrarSalida(mov.CantidadBase, insumo?.PermiteFraccionamiento ?? true);

                    var medidaEnum = (UnidadMedidaEnum)(mov.UnidadMedidaOriginalId > 0 ? mov.UnidadMedidaOriginalId : (insumo?.UnidadMedidaId ?? 1));
                    var movReverso = new MovimientoInsumo(
                        mov.InsumoId,
                        mov.SedeId,
                        TipoMovimientoInsumo.AjusteCierre,
                        new MovimientoCantidades(mov.CantidadBase, medidaEnum),
                        $"Reverso de stock por anulación de factura N° {orden.NumeroFactura}. Motivo: {motivoClean}",
                        userId,
                        null,
                        null);

                    _context.MovimientosInsumo.Add(movReverso);
                }
            }

            if (_context.PagosProveedores != null)
            {
                var pagosActivos = await _context.PagosProveedores
                    .Where(p => p.OrdenCompraId == orden.Id && !p.Anulado)
                    .ToListAsync(cancellationToken);

                foreach (var pago in pagosActivos)
                {
                    pago.Anular(userId, $"Anulación automática por anulación de factura N° {orden.NumeroFactura}: {motivoClean}");
                }
            }

            orden.Anular(userId, motivoClean);

            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";
            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.AnulacionOrdenCompra,
                orden.Id,
                $"Factura: '{orden.NumeroFactura}', EstadoPrevio: {estadoPrevio}, MontoUSD: ${orden.MontoTotalUSD:F2}",
                $"Factura de compra N° '{orden.NumeroFactura}' anulada (Monto: ${orden.MontoTotalUSD:F2} USD). Motivo: {motivoClean}.",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}

