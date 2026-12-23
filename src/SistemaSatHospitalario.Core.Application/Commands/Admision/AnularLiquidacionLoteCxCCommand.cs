using System;
using System.Collections.Generic;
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
    public class AnularLiquidacionLoteCxCCommand : IRequest<bool>
    {
        public Guid LiquidacionLoteId { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class AnularLiquidacionLoteCxCCommandHandler : IRequestHandler<AnularLiquidacionLoteCxCCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly INotificationService _notificationService;
        private readonly IUserAuditLogger? _auditLogger;

        public AnularLiquidacionLoteCxCCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            INotificationService notificationService,
            IUserAuditLogger? auditLogger = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _auditLogger = auditLogger;
        }

        public async Task<bool> Handle(
            AnularLiquidacionLoteCxCCommand request,
            CancellationToken cancellationToken)
        {
            ValidarSolicitud(request);

            var lote = await ObtenerLoteAsync(request.LiquidacionLoteId, cancellationToken);
            var detallesLote = await ObtenerDetallesActivosAsync(lote.Id, cancellationToken);
            ValidarFacturasFiscales(detallesLote);

            var userId = ObtenerUsuarioId();
            var motivo = request.Motivo.Trim();
            lote.Anular(userId, motivo);

            var elementosAnulados = AnularDetallesLote(lote, detallesLote, userId, motivo);
            var arsActualizadas = await ActualizarCuentasPorCobrarAsync(
                elementosAnulados.CuentasAfectadasIds,
                elementosAnulados.DetallesAnuladosIds,
                cancellationToken);

            await RegistrarAuditoriaAsync(lote, motivo, userId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await NotificarActualizacionesAsync(arsActualizadas, userId, cancellationToken);

            return true;
        }

        private static void ValidarSolicitud(AnularLiquidacionLoteCxCCommand request)
        {
            if (request.LiquidacionLoteId == Guid.Empty)
            {
                throw new InvalidOperationException("El identificador del lote de liquidación es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.Motivo))
            {
                throw new InvalidOperationException("Debe indicar el motivo de anulación del lote.");
            }
        }

        private async Task<LiquidacionLoteCxC> ObtenerLoteAsync(
            Guid liquidacionLoteId,
            CancellationToken cancellationToken)
        {
            var lote = await _context.LiquidacionesLoteCxC
                .FirstOrDefaultAsync(l => l.Id == liquidacionLoteId, cancellationToken);

            return lote ?? throw new KeyNotFoundException(
                "El lote de liquidación solicitado no existe.");
        }

        private async Task<List<DetallePago>> ObtenerDetallesActivosAsync(
            Guid loteId,
            CancellationToken cancellationToken)
        {
            return await _context.DetallesPago
                .IgnoreQueryFilters()
                .Include(d => d.ReciboFactura)
                .Where(d => d.LiquidacionLoteId == loteId && !d.Anulado)
                .ToListAsync(cancellationToken);
        }

        private static void ValidarFacturasFiscales(IEnumerable<DetallePago> detallesLote)
        {
            if (detallesLote.Any(d => d.ReciboFactura != null && d.ReciboFactura.EsFacturaFiscalSeniat))
            {
                throw new InvalidOperationException(
                    "No se puede anular el lote porque al menos uno de sus pagos pertenece a una factura fiscal ya emitida ante el SENIAT.");
            }
        }

        private Guid? ObtenerUsuarioId()
        {
            var userId = _currentUserService.UserId;
            return userId.HasValue && userId.Value != Guid.Empty ? userId : null;
        }

        private static (HashSet<Guid> DetallesAnuladosIds, HashSet<Guid> CuentasAfectadasIds) AnularDetallesLote(
            LiquidacionLoteCxC lote,
            IEnumerable<DetallePago> detallesLote,
            Guid? userId,
            string motivo)
        {
            var detallesAnuladosIds = new HashSet<Guid>();
            var cuentasAfectadasIds = new HashSet<Guid>();

            foreach (var detallePago in detallesLote)
            {
                detallePago.Anular(userId, $"Anulación de Lote {lote.CodigoLote}: {motivo}");
                detallesAnuladosIds.Add(detallePago.Id);

                if (detallePago.ReciboFactura != null)
                {
                    cuentasAfectadasIds.Add(detallePago.ReciboFactura.CuentaServicioId);
                }
            }

            return (detallesAnuladosIds, cuentasAfectadasIds);
        }

        private async Task<List<CuentaPorCobrar>> ActualizarCuentasPorCobrarAsync(
            IEnumerable<Guid> cuentasAfectadasIds,
            HashSet<Guid> detallesAnuladosIds,
            CancellationToken cancellationToken)
        {
            var arsActualizadas = new List<CuentaPorCobrar>();

            foreach (var cuentaId in cuentasAfectadasIds)
            {
                var cuentaPorCobrar = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

                if (cuentaPorCobrar == null)
                {
                    continue;
                }

                var totalPagadoRestante = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == cuentaId
                        && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .SelectMany(r => r.DetallesPago)
                    .Where(detallePago => !detallePago.Anulado
                        && !detallesAnuladosIds.Contains(detallePago.Id))
                    .SumAsync(detallePago => (decimal?)detallePago.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

                cuentaPorCobrar.SincronizarMontos(cuentaPorCobrar.MontoTotalBase, totalPagadoRestante);
                arsActualizadas.Add(cuentaPorCobrar);
            }

            return arsActualizadas;
        }

        private async Task RegistrarAuditoriaAsync(
            LiquidacionLoteCxC lote,
            string motivo,
            Guid? userId,
            CancellationToken cancellationToken)
        {
            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";

            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                "ANULACION_LOTE_CXC",
                lote.Id,
                $"Lote: {lote.CodigoLote}, Cuentas: {lote.CantidadCuentas}, MontoUSD: ${lote.MontoTotalAplicadoUSD:F2}",
                $"Lote de liquidación CxC '{lote.CodigoLote}' anulado (${lote.MontoTotalAplicadoUSD:F2} USD). Motivo: {motivo}.",
                cancellationToken);
        }

        private async Task NotificarActualizacionesAsync(
            IEnumerable<CuentaPorCobrar> cuentasPorCobrar,
            Guid? userId,
            CancellationToken cancellationToken)
        {
            foreach (var cuentaPorCobrar in cuentasPorCobrar)
            {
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
                            userId),
                        cancellationToken);
                }
                catch
                {
                    // Notificación SignalR protegida: no revierte la anulación ya persistida.
                }
            }
        }
    }
}