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
    public class AnularDetallePagoResultDto
    {
        public Guid DetallePagoId { get; set; }
        public Guid CuentaServicioId { get; set; }
        public decimal NuevoTotalPagadoUSD { get; set; }
        public decimal NuevoSaldoPendienteUSD { get; set; }
        public string EstadoCuentaPorCobrar { get; set; } = string.Empty;
        public bool CajaEstabaCerrada { get; set; }
    }

    public class AnularDetallePagoCommand : IRequest<AnularDetallePagoResultDto>
    {
        public Guid DetallePagoId { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class AnularDetallePagoCommandHandler : IRequestHandler<AnularDetallePagoCommand, AnularDetallePagoResultDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IUserAuditLogger _auditLogger;
        private readonly INotificationService _notificationService;

        public AnularDetallePagoCommandHandler(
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

        public async Task<AnularDetallePagoResultDto> Handle(AnularDetallePagoCommand request, CancellationToken cancellationToken)
        {
            if (request.DetallePagoId == Guid.Empty)
                throw new InvalidOperationException("El identificador del pago es obligatorio.");

            if (string.IsNullOrWhiteSpace(request.Motivo))
                throw new InvalidOperationException("Debe indicar el motivo de la anulación del pago.");

            var detalle = await _context.DetallesPago
                .IgnoreQueryFilters()
                .Include(d => d.ReciboFactura)
                    .ThenInclude(r => r.CajaDiaria)
                .Include(d => d.MetodoPagoNav)
                .FirstOrDefaultAsync(d => d.Id == request.DetallePagoId, cancellationToken);

            if (detalle == null)
                throw new InvalidOperationException("El registro de pago solicitado no existe.");

            if (detalle.Anulado)
                throw new InvalidOperationException("El pago seleccionado ya se encuentra anulado.");

            var recibo = detalle.ReciboFactura;
            if (recibo == null && _context.RecibosFactura != null)
            {
                recibo = await _context.RecibosFactura
                    .Include(r => r.CajaDiaria)
                    .FirstOrDefaultAsync(r => r.Id == detalle.ReciboFacturaId, cancellationToken);
            }

            if (recibo == null)
                throw new InvalidOperationException("No se encontró el recibo asociado al pago.");

            if (recibo.EstadoFiscalId == EstadoFiscalConstants.EmitidaId)
            {
                throw new InvalidOperationException(
                    "No se puede borrar un pago perteneciente a una factura fiscal ya emitida ante el SENIAT. Utilice una Nota de Crédito fiscal.");
            }

            var motivoClean = request.Motivo.Trim();
            detalle.Anular(_currentUserService.UserId, motivoClean);

            var cuentaId = recibo.CuentaServicioId;
            var cajaEstabaCerrada = recibo.CajaDiaria != null && !recibo.CajaDiaria.EstaAbierta;

            // Calcular total real de servicios de la cuenta (o TotalFacturadoUSD del recibo como respaldo)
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

            // Calcular pagos activos remanentes del recibo y de toda la cuenta
            var pagosActivosRecibo = await _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(d => d.ReciboFacturaId == recibo.Id && !d.Anulado && d.Id != detalle.Id)
                .SumAsync(d => (decimal?)d.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

            var nuevoVueltoRecibo = Math.Max(0m, pagosActivosRecibo - recibo.TotalFacturadoUSD);
            recibo.ActualizarTotalesAdministrativos(recibo.TotalFacturadoUSD, nuevoVueltoRecibo);

            if (pagosActivosRecibo <= 0m)
            {
                var totalDetallesRecibo = await _context.DetallesPago
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .CountAsync(d => d.ReciboFacturaId == recibo.Id, cancellationToken);

                if (totalDetallesRecibo > 0 && recibo.EsBorrador)
                {
                    recibo.Anular();
                }
            }

            decimal totalPagadoCuentaRestante = pagosActivosRecibo;
            if (_context.RecibosFactura != null)
            {
                var pagadoOtrosRecibos = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == cuentaId && r.Id != recibo.Id && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .SelectMany(r => r.DetallesPago)
                    .Where(dp => !dp.Anulado && dp.Id != detalle.Id)
                    .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

                totalPagadoCuentaRestante += pagadoOtrosRecibos;
            }

            // Reconciliar CuentaPorCobrar
            CuentaPorCobrar? ar = null;
            if (_context.CuentasPorCobrar != null)
            {
                ar = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

                if (ar != null)
                {
                    ar.SincronizarMontos(totalCuentaUSD, totalPagadoCuentaRestante);
                }
                else if (totalPagadoCuentaRestante < (totalCuentaUSD - 0.005m))
                {
                    int? convenioId = null;
                    if (_context.CuentasServicios != null)
                    {
                        convenioId = await _context.CuentasServicios
                            .AsNoTracking()
                            .Where(c => c.Id == cuentaId)
                            .Select(c => c.ConvenioId)
                            .FirstOrDefaultAsync(cancellationToken);
                    }

                    var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(_context, convenioId, cancellationToken);
                    ar = new CuentaPorCobrar(cuentaId, recibo.PacienteId, totalCuentaUSD, totalPagadoCuentaRestante, convenioTasaFijaId);
                    if (convenioId == null)
                    {
                        ar.MarcarComoAuditada(_currentUserService.UserId);
                    }
                    _context.CuentasPorCobrar.Add(ar);
                }
            }

            var metodoNombre = detalle.MetodoPagoNav?.Nombre ?? "Método Registrado";
            var usuarioActor = _currentUserService.UserName ?? _currentUserService.UserId?.ToString() ?? "Administrador";
            var etiquetaCaja = cajaEstabaCerrada ? " [CAJA CERRADA - AJUSTE POST-CIERRE]" : string.Empty;

            await _auditLogger.LogActionAsync(
                usuarioActor,
                "ANULACION_PAGO_PACIENTE",
                cuentaId,
                $"Pago anulado ({metodoNombre}, Ref: '{detalle.ReferenciaBancaria}', Monto: ${detalle.EquivalenteAbonadoBase:F2} USD / {detalle.MontoAbonadoMoneda:F2} Moneda){etiquetaCaja}. Motivo: {motivoClean}.");

            await _context.SaveChangesAsync(cancellationToken);

            var saldoPendiente = ar?.SaldoPendienteBase ?? Math.Max(0m, totalCuentaUSD - totalPagadoCuentaRestante);
            var estadoAr = ar?.Estado ?? (saldoPendiente <= 0.005m ? EstadoConstants.Cobrada : EstadoConstants.Pendiente);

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
                    // La notificación SignalR no debe revertir la transacción contable ya persistida
                }
            }

            return new AnularDetallePagoResultDto
            {
                DetallePagoId = detalle.Id,
                CuentaServicioId = cuentaId,
                NuevoTotalPagadoUSD = totalPagadoCuentaRestante,
                NuevoSaldoPendienteUSD = saldoPendiente <= 0.005m ? 0m : saldoPendiente,
                EstadoCuentaPorCobrar = estadoAr,
                CajaEstabaCerrada = cajaEstabaCerrada
            };
        }
    }
}
