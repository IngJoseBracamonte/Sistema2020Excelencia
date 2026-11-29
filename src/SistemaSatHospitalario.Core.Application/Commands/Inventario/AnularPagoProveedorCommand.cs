using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Inventario
{
    public class AnularPagoProveedorCommand : IRequest<bool>
    {
        public Guid PagoId { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class AnularPagoProveedorCommandHandler : IRequestHandler<AnularPagoProveedorCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger _auditLogger;

        public AnularPagoProveedorCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            IUserAuditLogger auditLogger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        }

        public async Task<bool> Handle(AnularPagoProveedorCommand request, CancellationToken cancellationToken)
        {
            if (request.PagoId == Guid.Empty)
                throw new InvalidOperationException("El identificador del abono al proveedor es obligatorio.");

            if (string.IsNullOrWhiteSpace(request.Motivo))
                throw new InvalidOperationException("Debe especificar el motivo de la anulación del abono.");

            var pago = await _context.PagosProveedores
                .IgnoreQueryFilters()
                .Include(p => p.OrdenCompra)
                .FirstOrDefaultAsync(p => p.Id == request.PagoId, cancellationToken);

            if (pago == null)
                throw new InvalidOperationException("El abono al proveedor solicitado no existe.");

            if (pago.Anulado)
                throw new InvalidOperationException("El abono seleccionado ya se encuentra anulado.");

            var orden = pago.OrdenCompra;
            if (orden == null && _context.OrdenesCompraInventario != null)
            {
                orden = await _context.OrdenesCompraInventario
                    .FirstOrDefaultAsync(o => o.Id == pago.OrdenCompraId, cancellationToken);
            }

            if (orden == null)
                throw new InvalidOperationException("No se encontró la orden de compra asociada al abono.");

            var estadoPrevioOrden = orden.Estado;
            var motivoClean = request.Motivo.Trim();
            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;

            pago.Anular(userId, motivoClean);

            var abonadoRestante = await _context.PagosProveedores
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.OrdenCompraId == orden.Id && !p.Anulado && p.Id != pago.Id)
                .SumAsync(p => (decimal?)p.MontoAbonadoUSD, cancellationToken) ?? 0m;

            orden.RecalcularEstadoSegunPagos(abonadoRestante);

            var nuevoSaldoOrden = Math.Max(0m, orden.MontoTotalUSD - abonadoRestante);
            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";

            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.AnulacionPagoProveedor,
                orden.Id,
                $"Factura: '{orden.NumeroFactura}', EstadoPrevio: {estadoPrevioOrden}",
                $"Abono a proveedor anulado (Factura: '{orden.NumeroFactura}', Método: {pago.MetodoPago}, Ref: '{pago.Referencia}', Monto: ${pago.MontoAbonadoUSD:F2} USD, NuevoSaldoUSD: ${nuevoSaldoOrden:F2}). Motivo: {motivoClean}.",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
