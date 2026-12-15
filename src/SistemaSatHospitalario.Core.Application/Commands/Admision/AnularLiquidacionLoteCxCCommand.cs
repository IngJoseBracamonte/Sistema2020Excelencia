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

        public async Task<bool> Handle(AnularLiquidacionLoteCxCCommand request, CancellationToken cancellationToken)
        {
            if (request.LiquidacionLoteId == Guid.Empty)
                throw new InvalidOperationException("El identificador del lote de liquidación es obligatorio.");

            if (string.IsNullOrWhiteSpace(request.Motivo))
                throw new InvalidOperationException("Debe indicar el motivo de anulación del lote.");

            var lote = await _context.LiquidacionesLoteCxC
                .FirstOrDefaultAsync(l => l.Id == request.LiquidacionLoteId, cancellationToken);

            if (lote == null)
                throw new KeyNotFoundException("El lote de liquidación solicitado no existe.");

            if (lote.Anulado)
                throw new InvalidOperationException("El lote de liquidación ya se encuentra anulado.");

            var detallesLote = await _context.DetallesPago
                .IgnoreQueryFilters()
                .Include(d => d.ReciboFactura)
                .Where(d => d.LiquidacionLoteId == lote.Id && !d.Anulado)
                .ToListAsync(cancellationToken);

            if (detallesLote.Any(d => d.ReciboFactura != null && d.ReciboFactura.EsFacturaFiscalSeniat))
            {
                throw new InvalidOperationException(
                    "No se puede anular el lote porque al menos uno de sus pagos pertenece a una factura fiscal ya emitida ante el SENIAT.");
            }

            var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                ? _currentUserService.UserId
                : null;
            var motivoClean = request.Motivo.Trim();

            lote.Anular(userId, motivoClean);

            var detallesAnuladosIds = new HashSet<Guid>();
            var cuentasAfectadasIds = new HashSet<Guid>();

            foreach (var dp in detallesLote)
            {
                dp.Anular(userId, $"Anulación de Lote {lote.CodigoLote}: {motivoClean}");
                detallesAnuladosIds.Add(dp.Id);
                if (dp.ReciboFactura != null)
                {
                    cuentasAfectadasIds.Add(dp.ReciboFactura.CuentaServicioId);
                }
            }

            var arsActualizadas = new List<CuentaPorCobrar>();

            foreach (var cuentaId in cuentasAfectadasIds)
            {
                var ar = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

                if (ar == null) continue;

                var totalPagadoRestante = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == cuentaId && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .SelectMany(r => r.DetallesPago)
                    .Where(dp => !dp.Anulado && !detallesAnuladosIds.Contains(dp.Id))
                    .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

                ar.SincronizarMontos(ar.MontoTotalBase, totalPagadoRestante);
                arsActualizadas.Add(ar);
            }

            var usuarioActor = _currentUserService.UserName ?? userId?.ToString() ?? "Administrador";
            await AnulacionAuditLogHelper.RegistrarEventoAsync(
                _context,
                _auditLogger,
                userId,
                usuarioActor,
                "ANULACION_LOTE_CXC",
                lote.Id,
                $"Lote: {lote.CodigoLote}, Cuentas: {lote.CantidadCuentas}, MontoUSD: ${lote.MontoTotalAplicadoUSD:F2}",
                $"Lote de liquidación CxC '{lote.CodigoLote}' anulado (${lote.MontoTotalAplicadoUSD:F2} USD). Motivo: {motivoClean}.",
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            foreach (var ar in arsActualizadas)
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
                            userId),
                        cancellationToken);
                }
                catch
                {
                    // Notificación SignalR protegida
                }
            }

            return true;
        }
    }
}
