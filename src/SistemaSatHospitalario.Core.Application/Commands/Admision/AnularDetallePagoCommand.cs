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

        public async Task<AnularDetallePagoResultDto> Handle(
            AnularDetallePagoCommand request,
            CancellationToken cancellationToken)
        {
            ValidarSolicitud(request);

            var (detalle, recibo) = await ObtenerDetalleYReciboAsync(
                request.DetallePagoId,
                cancellationToken);
            var motivo = request.Motivo.Trim();
            var userId = ObtenerUsuarioId();

            detalle.Anular(userId, motivo);

            var cuentaId = recibo.CuentaServicioId;
            var cajaEstabaCerrada = recibo.CajaDiaria != null && !recibo.CajaDiaria.EstaAbierta;
            var totalCuentaUSD = await CalcularTotalCuentaAsync(recibo, cuentaId, cancellationToken);
            var pagosActivosRecibo = await ActualizarReciboYObtenerPagosActivosAsync(
                recibo,
                detalle,
                cancellationToken);
            var totalPagadoCuenta = await CalcularTotalPagadoCuentaRestanteAsync(
                recibo,
                detalle,
                pagosActivosRecibo,
                cuentaId,
                cancellationToken);

            var reconciliacion = await ReconciliarCuentaPorCobrarAsync(
                recibo,
                detalle,
                cuentaId,
                totalCuentaUSD,
                totalPagadoCuenta,
                userId,
                cancellationToken);

            await SincronizarArqueoCajaCerradaAsync(
                recibo,
                detalle,
                cajaEstabaCerrada,
                cancellationToken);

            var saldoPendiente = reconciliacion.Cuenta?.SaldoPendienteBase
                ?? Math.Max(0m, totalCuentaUSD - totalPagadoCuenta);
            var saldoEfectivo = saldoPendiente <= 0.005m ? 0m : saldoPendiente;
            var estadoAr = reconciliacion.Cuenta?.Estado
                ?? (saldoEfectivo <= 0.005m ? EstadoConstants.Cobrada : EstadoConstants.Pendiente);

            await RegistrarAuditoriaAsync(
                detalle,
                recibo,
                cuentaId,
                motivo,
                userId,
                cajaEstabaCerrada,
                reconciliacion.SaldoPrevioUSD,
                saldoEfectivo,
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);
            await NotificarActualizacionCuentaPorCobrarAsync(reconciliacion.Cuenta, cancellationToken);

            return new AnularDetallePagoResultDto
            {
                DetallePagoId = detalle.Id,
                CuentaServicioId = cuentaId,
                NuevoTotalPagadoUSD = totalPagadoCuenta,
                NuevoSaldoPendienteUSD = saldoEfectivo,
                EstadoCuentaPorCobrar = estadoAr,
                CajaEstabaCerrada = cajaEstabaCerrada
            };
        }

        private static void ValidarSolicitud(AnularDetallePagoCommand request)
        {
            if (request.DetallePagoId == Guid.Empty)
            {
                throw new InvalidOperationException("El identificador del pago es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.Motivo))
            {
                throw new InvalidOperationException("Debe indicar el motivo de la anulación del pago.");
            }
        }

        private async Task<(DetallePago Detalle, ReciboFactura Recibo)> ObtenerDetalleYReciboAsync(
            Guid detallePagoId,
            CancellationToken cancellationToken)
        {
            var detalle = await _context.DetallesPago
                .IgnoreQueryFilters()
                .Include(d => d.ReciboFactura)
                    .ThenInclude(r => r.CajaDiaria)
                .Include(d => d.MetodoPagoNav)
                .FirstOrDefaultAsync(d => d.Id == detallePagoId, cancellationToken);

            if (detalle == null)
            {
                throw new InvalidOperationException("El registro de pago solicitado no existe.");
            }

            if (detalle.Anulado)
            {
                throw new InvalidOperationException("El pago seleccionado ya se encuentra anulado.");
            }

            var recibo = detalle.ReciboFactura;
            if (recibo == null && _context.RecibosFactura != null)
            {
                recibo = await _context.RecibosFactura
                    .Include(r => r.CajaDiaria)
                    .FirstOrDefaultAsync(r => r.Id == detalle.ReciboFacturaId, cancellationToken);
            }

            if (recibo == null)
            {
                throw new InvalidOperationException("No se encontró el recibo asociado al pago.");
            }

            if (recibo.EsFacturaFiscalSeniat)
            {
                throw new InvalidOperationException(
                    "No se puede borrar un pago perteneciente a una factura fiscal ya emitida ante el SENIAT. Utilice una Nota de Crédito fiscal.");
            }

            return (detalle, recibo);
        }

        private Guid? ObtenerUsuarioId()
        {
            var userId = _currentUserService.UserId;
            return userId.HasValue && userId.Value != Guid.Empty ? userId : null;
        }

        private async Task<decimal> CalcularTotalCuentaAsync(
            ReciboFactura recibo,
            Guid cuentaId,
            CancellationToken cancellationToken)
        {
            var totalCuentaUSD = recibo.TotalFacturadoUSD;
            if (_context.DetallesServicioCuenta == null)
            {
                return totalCuentaUSD;
            }

            var totalServiciosDb = await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => d.CuentaServicioId == cuentaId && !d.IncluidoEnTarifaBase)
                .SumAsync(d => (decimal?)(d.Precio * d.Cantidad), cancellationToken);

            return totalServiciosDb.HasValue && totalServiciosDb.Value > 0.005m
                ? totalServiciosDb.Value
                : totalCuentaUSD;
        }

        private async Task<decimal> ActualizarReciboYObtenerPagosActivosAsync(
            ReciboFactura recibo,
            DetallePago detalle,
            CancellationToken cancellationToken)
        {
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

                if (totalDetallesRecibo > 0 && !recibo.EsFacturaFiscalSeniat)
                {
                    recibo.Anular();
                }
            }

            return pagosActivosRecibo;
        }

        private async Task<decimal> CalcularTotalPagadoCuentaRestanteAsync(
            ReciboFactura recibo,
            DetallePago detalle,
            decimal pagosActivosRecibo,
            Guid cuentaId,
            CancellationToken cancellationToken)
        {
            if (_context.RecibosFactura == null)
            {
                return pagosActivosRecibo;
            }

            var pagadoOtrosRecibos = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.CuentaServicioId == cuentaId
                    && r.Id != recibo.Id
                    && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .SelectMany(r => r.DetallesPago)
                .Where(dp => !dp.Anulado && dp.Id != detalle.Id)
                .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

            return pagosActivosRecibo + pagadoOtrosRecibos;
        }

        private async Task<ReconciliacionCuentaPorCobrar> ReconciliarCuentaPorCobrarAsync(
            ReciboFactura recibo,
            DetallePago detalle,
            Guid cuentaId,
            decimal totalCuentaUSD,
            decimal totalPagadoCuenta,
            Guid? userId,
            CancellationToken cancellationToken)
        {
            var saldoPrevioUSD = Math.Max(
                0m,
                totalCuentaUSD - (totalPagadoCuenta + detalle.EquivalenteAbonadoBase));

            if (_context.CuentasPorCobrar == null)
            {
                return new ReconciliacionCuentaPorCobrar(null, saldoPrevioUSD);
            }

            var cuentaPorCobrar = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

            if (cuentaPorCobrar != null)
            {
                saldoPrevioUSD = cuentaPorCobrar.SaldoPendienteBase;
                cuentaPorCobrar.SincronizarMontos(totalCuentaUSD, totalPagadoCuenta);
                return new ReconciliacionCuentaPorCobrar(cuentaPorCobrar, saldoPrevioUSD);
            }

            if (totalPagadoCuenta >= totalCuentaUSD - 0.005m)
            {
                return new ReconciliacionCuentaPorCobrar(null, saldoPrevioUSD);
            }

            cuentaPorCobrar = await CrearCuentaPorCobrarAsync(
                recibo,
                cuentaId,
                totalCuentaUSD,
                totalPagadoCuenta,
                userId,
                cancellationToken);

            return new ReconciliacionCuentaPorCobrar(cuentaPorCobrar, saldoPrevioUSD);
        }

        private async Task<CuentaPorCobrar?> CrearCuentaPorCobrarAsync(
            ReciboFactura recibo,
            Guid cuentaId,
            decimal totalCuentaUSD,
            decimal totalPagadoCuenta,
            Guid? userId,
            CancellationToken cancellationToken)
        {
            int? convenioId = null;
            var pacienteId = recibo.PacienteId;
            var metadatosCuenta = await ObtenerMetadatosCuentaAsync(cuentaId, cancellationToken);

            if (metadatosCuenta.HasValue)
            {
                convenioId = metadatosCuenta.Value.ConvenioId;
                if (pacienteId == Guid.Empty)
                {
                    pacienteId = metadatosCuenta.Value.PacienteId;
                }
            }

            if (pacienteId == Guid.Empty)
            {
                return null;
            }

            var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                _context,
                convenioId,
                cancellationToken);

            var cuentaPorCobrar = new CuentaPorCobrar(
                cuentaId,
                pacienteId,
                totalCuentaUSD,
                totalPagadoCuenta,
                convenioTasaFijaId);

            if (convenioId == null && userId.HasValue)
            {
                cuentaPorCobrar.MarcarComoAuditada(userId);
            }

            _context.CuentasPorCobrar!.Add(cuentaPorCobrar);
            return cuentaPorCobrar;
        }

        private async Task<(int? ConvenioId, Guid PacienteId)?> ObtenerMetadatosCuentaAsync(
            Guid cuentaId,
            CancellationToken cancellationToken)
        {
            if (_context.CuentasServicios == null)
            {
                return null;
            }

            var metadatosCuenta = await _context.CuentasServicios
                .AsNoTracking()
                .Where(c => c.Id == cuentaId)
                .Select(c => new { c.ConvenioId, c.PacienteId })
                .FirstOrDefaultAsync(cancellationToken);

            return metadatosCuenta == null
                ? null
                : (metadatosCuenta.ConvenioId, metadatosCuenta.PacienteId);
        }

        private async Task SincronizarArqueoCajaCerradaAsync(
            ReciboFactura recibo,
            DetallePago detalle,
            bool cajaEstabaCerrada,
            CancellationToken cancellationToken)
        {
            if (!cajaEstabaCerrada || !recibo.CajaDiariaId.HasValue)
            {
                return;
            }

            await CajaCalculationHelper.SincronizarDeclaracionesCajaCerradaAsync(
                _context,
                recibo.CajaDiariaId.Value,
                detalle.Id,
                null,
                cancellationToken);
        }

        private async Task RegistrarAuditoriaAsync(
            DetallePago detalle,
            ReciboFactura recibo,
            Guid cuentaId,
            string motivo,
            Guid? userId,
            bool cajaEstabaCerrada,
            decimal saldoPrevioUSD,
            decimal saldoEfectivo,
            CancellationToken cancellationToken)
        {
            var metodoNombre = detalle.MetodoPagoNav?.Nombre ?? "Método Registrado";
            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";
            var etiquetaCaja = cajaEstabaCerrada ? " [CAJA CERRADA - AJUSTE POST-CIERRE]" : string.Empty;
            var docRef = !string.IsNullOrWhiteSpace(recibo.NumeroComprobante)
                ? $"{recibo.NumeroRecibo} (Comp: {recibo.NumeroComprobante})"
                : recibo.NumeroRecibo;

            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                AnulacionAuditLogHelper.AnulacionPagoPaciente,
                cuentaId,
                $"Recibo: {docRef}, SaldoPrevioUSD: ${saldoPrevioUSD:F2}",
                $"Pago anulado en {docRef} ({metodoNombre}, Ref: '{detalle.ReferenciaBancaria}', Monto: ${detalle.EquivalenteAbonadoBase:F2} USD / {detalle.MontoAbonadoMoneda:F2} Moneda, NuevoSaldoUSD: ${saldoEfectivo:F2}){etiquetaCaja}. Motivo: {motivo}.",
                cancellationToken);
        }

        private async Task NotificarActualizacionCuentaPorCobrarAsync(
            CuentaPorCobrar? cuentaPorCobrar,
            CancellationToken cancellationToken)
        {
            if (cuentaPorCobrar == null)
            {
                return;
            }

            try
            {
                await _notificationService.BroadcastARBalanceUpdateAsync(
                    new ARBalanceUpdateNotificationDto(
                        cuentaPorCobrar.Id,
                        cuentaPorCobrar.CuentaServicioId,
                        cuentaPorCobrar.MontoTotalBase,
                        cuentaPorCobrar.MontoPagadoBase,
                        cuentaPorCobrar.SaldoPendienteBase,
                        cuentaPorCobrar.Estado,
                        _currentUserService.UserId),
                    cancellationToken);
            }
            catch
            {
                // La notificación SignalR no debe revertir la transacción contable ya persistida.
            }
        }

        private sealed record ReconciliacionCuentaPorCobrar(
            CuentaPorCobrar? Cuenta,
            decimal SaldoPrevioUSD);
    }
}
