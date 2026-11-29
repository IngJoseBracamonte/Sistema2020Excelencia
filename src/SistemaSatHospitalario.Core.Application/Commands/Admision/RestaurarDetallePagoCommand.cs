using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class RestaurarDetallePagoCommand : IRequest<bool>
    {
        public Guid DetallePagoId { get; set; }
    }

    public class RestaurarDetallePagoCommandHandler : IRequestHandler<RestaurarDetallePagoCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger _auditLogger;
        private readonly INotificationService _notificationService;

        public RestaurarDetallePagoCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            IUserAuditLogger auditLogger,
            INotificationService notificationService)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        }

        public async Task<bool> Handle(RestaurarDetallePagoCommand request, CancellationToken cancellationToken)
        {
            if (request.DetallePagoId == Guid.Empty)
                throw new InvalidOperationException("El identificador del pago es obligatorio.");

            var detalle = await _context.DetallesPago
                .IgnoreQueryFilters()
                .Include(d => d.ReciboFactura)
                    .ThenInclude(r => r.CajaDiaria)
                .Include(d => d.MetodoPagoNav)
                .FirstOrDefaultAsync(d => d.Id == request.DetallePagoId, cancellationToken);

            if (detalle == null)
                throw new InvalidOperationException("El registro de pago solicitado no existe.");

            if (!detalle.Anulado)
                throw new InvalidOperationException("El pago seleccionado ya se encuentra activo.");

            var recibo = detalle.ReciboFactura;
            if (recibo == null && _context.RecibosFactura != null)
            {
                recibo = await _context.RecibosFactura
                    .Include(r => r.CajaDiaria)
                    .FirstOrDefaultAsync(r => r.Id == detalle.ReciboFacturaId, cancellationToken);
            }

            if (recibo == null)
                throw new InvalidOperationException("No se encontró el recibo asociado al pago.");

            if (recibo.EsFacturaFiscalSeniat)
                throw new InvalidOperationException("No se puede modificar un recibo con factura fiscal emitida ante el SENIAT.");

            var motivoAnulacionPrevio = detalle.MotivoAnulacion ?? "Sin motivo previo";
            var cajaEstabaCerrada = recibo.CajaDiaria != null && !recibo.CajaDiaria.EstaAbierta;

            if (recibo.EsAnulada)
            {
                recibo.RestaurarBorrador();
            }

            detalle.Restaurar();

            var cuentaId = recibo.CuentaServicioId;
            decimal totalCuentaUSD = recibo.TotalFacturadoUSD;
            if (_context.DetallesServicioCuenta != null)
            {
                var totalServiciosDb = await _context.DetallesServicioCuenta
                    .AsNoTracking()
                    .Where(d => d.CuentaServicioId == cuentaId && !d.IncluidoEnTarifaBase)
                    .SumAsync(d => (decimal?)(d.Precio * d.Cantidad), cancellationToken);

                if (totalServiciosDb.HasValue && totalServiciosDb.Value > 0.005m)
                {
                    totalCuentaUSD = totalServiciosDb.Value;
                }
            }

            var pagosActivosRecibo = await _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(d => d.ReciboFacturaId == recibo.Id && (!d.Anulado || d.Id == detalle.Id))
                .SumAsync(d => (decimal?)d.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

            var nuevoVuelto = Math.Max(0m, pagosActivosRecibo - recibo.TotalFacturadoUSD);
            recibo.ActualizarTotalesAdministrativos(recibo.TotalFacturadoUSD, nuevoVuelto);

            decimal totalPagadoCuenta = pagosActivosRecibo;
            if (_context.RecibosFactura != null)
            {
                var pagadoOtrosRecibos = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == cuentaId && r.Id != recibo.Id && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .SelectMany(r => r.DetallesPago)
                    .Where(dp => !dp.Anulado)
                    .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

                totalPagadoCuenta += pagadoOtrosRecibos;
            }

            CuentaPorCobrar? ar = null;
            if (_context.CuentasPorCobrar != null)
            {
                ar = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

                ar?.SincronizarMontos(totalCuentaUSD, totalPagadoCuenta);
            }

            if (cajaEstabaCerrada && recibo.CajaDiariaId.HasValue)
            {
                await CajaCalculationHelper.SincronizarDeclaracionesCajaCerradaAsync(
                    _context,
                    recibo.CajaDiariaId.Value,
                    null,
                    detalle,
                    cancellationToken);
            }

            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;
            var metodoNombre = detalle.MetodoPagoNav?.Nombre ?? "Método Registrado";
            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";
            var etiquetaCaja = cajaEstabaCerrada ? " [CAJA CERRADA - RESTAURACION POST-CIERRE]" : string.Empty;
            var docRef = !string.IsNullOrWhiteSpace(recibo.NumeroComprobante)
                ? $"{recibo.NumeroRecibo} (Comp: {recibo.NumeroComprobante})"
                : recibo.NumeroRecibo;

            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.RestauracionPagoPaciente,
                cuentaId,
                $"Recibo: {docRef}, MotivoAnulacionPrevio: '{motivoAnulacionPrevio}'",
                $"Pago restaurado en {docRef} ({metodoNombre}, Ref: '{detalle.ReferenciaBancaria}', Monto: ${detalle.EquivalenteAbonadoBase:F2} USD){etiquetaCaja}.",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            if (ar != null)
            {
                try
                {
                    await _notificationService.BroadcastARBalanceUpdateAsync(
                        new ARBalanceUpdateNotificationDto(
                            ar.Id,
                            ar.CuentaServicioId,
                            ar.MontoTotalBase,
                            ar.MontoPagadoBase,
                            ar.SaldoPendienteBase,
                            ar.Estado,
                            _currentUserService.UserId),
                        cancellationToken);
                }
                catch
                {
                    // Resiliente ante fallos de SignalR
                }
            }

            return true;
        }
    }
}
