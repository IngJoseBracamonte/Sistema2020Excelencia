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
    public class RestaurarPagoProveedorCommand : IRequest<bool>
    {
        public Guid PagoId { get; set; }
    }

    public class RestaurarPagoProveedorCommandHandler : IRequestHandler<RestaurarPagoProveedorCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger _auditLogger;

        public RestaurarPagoProveedorCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            IUserAuditLogger auditLogger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        }

        public async Task<bool> Handle(RestaurarPagoProveedorCommand request, CancellationToken cancellationToken)
        {
            if (request.PagoId == Guid.Empty)
                throw new InvalidOperationException("El identificador del abono al proveedor es obligatorio.");

            var pago = await _context.PagosProveedores
                .IgnoreQueryFilters()
                .Include(p => p.OrdenCompra)
                .FirstOrDefaultAsync(p => p.Id == request.PagoId, cancellationToken);

            if (pago == null)
                throw new InvalidOperationException("El abono al proveedor solicitado no existe.");

            if (!pago.Anulado)
                throw new InvalidOperationException("El abono seleccionado ya se encuentra activo.");

            var orden = pago.OrdenCompra;
            if (orden == null && _context.OrdenesCompraInventario != null)
            {
                orden = await _context.OrdenesCompraInventario
                    .FirstOrDefaultAsync(o => o.Id == pago.OrdenCompraId, cancellationToken);
            }

            if (orden == null)
                throw new InvalidOperationException("No se encontró la orden de compra asociada al abono.");

            if (orden.Anulada || orden.Estado == "Anulada")
                throw new InvalidOperationException("No se puede restaurar un abono perteneciente a una orden de compra anulada.");

            var motivoPrevio = pago.MotivoAnulacion ?? "Sin motivo previo";
            var abonadoActual = await _context.PagosProveedores
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.OrdenCompraId == orden.Id && !p.Anulado)
                .SumAsync(p => (decimal?)p.MontoAbonadoUSD, cancellationToken) ?? 0m;

            var saldoActual = Math.Max(0m, orden.MontoTotalUSD - abonadoActual);
            if (pago.MontoAbonadoUSD > (saldoActual + 0.005m))
            {
                throw new InvalidOperationException(
                    $"No se puede restaurar el abono de ${pago.MontoAbonadoUSD:F2} porque excede el saldo pendiente actual de la factura (${saldoActual:F2}).");
            }

            pago.Restaurar();
            orden.RecalcularEstadoSegunPagos(abonadoActual + pago.MontoAbonadoUSD);

            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;
            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";

            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.RestauracionPagoProveedor,
                orden.Id,
                $"Factura: '{orden.NumeroFactura}', MotivoAnulacionPrevio: '{motivoPrevio}'",
                $"Abono a proveedor restaurado (Factura: '{orden.NumeroFactura}', Método: {pago.MetodoPago}, Ref: '{pago.Referencia}', Monto: ${pago.MontoAbonadoUSD:F2} USD).",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
