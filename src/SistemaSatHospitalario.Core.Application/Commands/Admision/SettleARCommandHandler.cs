using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class SettleARCommandHandler : IRequestHandler<SettleARCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<SettleARCommandHandler>? _logger;

        public SettleARCommandHandler(
            IApplicationDbContext context, 
            INotificationService notificationService, 
            ICurrentUserService currentUserService,
            ILogger<SettleARCommandHandler>? logger = null)
        {
            _context = context;
            _notificationService = notificationService;
            _currentUserService = currentUserService;
            _logger = logger;
        }

        public async Task<bool> Handle(SettleARCommand request, CancellationToken cancellationToken)
        {
            // 1. Carga de la CuentaPorCobrar con seguimiento para atomicidad en SaveChangesAsync
            var ar = await _context.CuentasPorCobrar
                .Include(a => a.Cuenta.Paciente)
                .FirstOrDefaultAsync(a => a.Id == request.ArId, cancellationToken);

            if (ar == null) 
                throw new KeyNotFoundException($"Cuenta por cobrar con ID {request.ArId} no fue encontrada.");
            
            if (ar.Estado == EstadoConstants.Cobrada) 
                throw new InvalidOperationException("Operación denegada: La cuenta por cobrar ya se encuentra totalmente saldada.");

            // 2. Resolución de Tasa Fija de convenio (inmutable) o tasa de cambio activa
            decimal? tasaFijaCuenta = null;
            if (ar.ConvenioTasaFija != null && ar.ConvenioTasaFija.TasaFijaBs > 0)
            {
                tasaFijaCuenta = ar.ConvenioTasaFija.TasaFijaBs;
            }
            else if (ar.ConvenioTasaFijaId.HasValue && _context.ConveniosTasasFijas != null)
            {
                tasaFijaCuenta = await _context.ConveniosTasasFijas
                    .AsNoTracking()
                    .Where(t => t.Id == ar.ConvenioTasaFijaId.Value)
                    .Select(t => (decimal?)t.TasaFijaBs)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            var tasaActual = _context.TasaCambio != null
                ? await _context.TasaCambio
                    .AsNoTracking()
                    .Where(t => t.Activo)
                    .OrderByDescending(t => t.Fecha)
                    .FirstOrDefaultAsync(cancellationToken)
                : null;

            decimal tasaReferencia = tasaFijaCuenta ?? tasaActual?.Monto ?? 0m;
            if (tasaReferencia <= 0)
                throw new InvalidOperationException("No existe una tasa de cambio activa configurada en el sistema.");

            // 3. Resolución del ReciboFactura borrador por EstadoFiscalId (3FN estricto)
            var recibo = await _context.RecibosFactura
                .FirstOrDefaultAsync(r => r.CuentaServicioId == ar.CuentaServicioId && r.EstadoFiscalId == EstadoFiscalConstants.BorradorId, cancellationToken);

            Guid reciboId;
            if (recibo == null)
            {
                var numeroComprobante = await GenerarSiguienteNumeroComprobanteAsync(cancellationToken);
                var montosRecibo = new ReciboFacturaMontos(tasaReferencia, ar.MontoTotalBase, 0);
                var nuevoRecibo = new ReciboFactura(ar.CuentaServicioId, ar.PacienteId, null, montosRecibo, EstadoConstants.Borrador, numeroComprobante);
                _context.RecibosFactura.Add(nuevoRecibo);
                reciboId = nuevoRecibo.Id;
            }
            else
            {
                reciboId = recibo.Id;
            }

            // 4. Catálogo de Métodos de Pago y Generación de Detalles
            var metodosPagoCatalog = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            decimal totalAbonadoUSD = 0;
            foreach (var payment in request.Payments)
            {
                var metodoPagoEntidad = metodosPagoCatalog.FirstOrDefault(m => 
                    string.Equals(m.Valor, payment.Method, StringComparison.OrdinalIgnoreCase) || 
                    string.Equals(m.Nombre, payment.Method, StringComparison.OrdinalIgnoreCase));

                decimal amountUSD = payment.Amount;
                decimal tasaAplicada = tasaFijaCuenta ?? (payment.TasaAplicada > 0 ? payment.TasaAplicada : tasaReferencia);

                if (metodoPagoEntidad != null)
                {
                    if (metodoPagoEntidad.GrupoMoneda == 1) // Divisas / USD
                    {
                        tasaAplicada = 1m;
                        amountUSD = payment.AmountMoneda;
                    }
                    else if (metodoPagoEntidad.GrupoMoneda == 2) // Moneda Local / Bs
                    {
                        tasaAplicada = tasaFijaCuenta ?? tasaAplicada;
                        if (tasaAplicada <= 0) 
                            throw new InvalidOperationException("La tasa de cambio debe ser mayor a cero para pagos en Bolívares.");
                        amountUSD = payment.AmountMoneda / tasaAplicada;
                    }
                }
                else
                {
                    // Fallback heurístico resiliente
                    var lower = payment.Method?.ToLowerInvariant() ?? string.Empty;
                    if (lower.Contains("bs") || lower.Contains("móvil") || lower.Contains("movil") || lower.Contains("punto") || lower.Contains("transferencia"))
                    {
                        tasaAplicada = tasaFijaCuenta ?? tasaAplicada;
                        if (tasaAplicada <= 0) 
                            throw new InvalidOperationException("La tasa de cambio debe ser mayor a cero para pagos en Bolívares.");
                        amountUSD = payment.AmountMoneda / tasaAplicada;
                    }
                    else
                    {
                        tasaAplicada = 1m;
                        amountUSD = payment.AmountMoneda;
                    }
                }

                amountUSD = Math.Round(amountUSD, 2);
                totalAbonadoUSD += amountUSD;

                var metodoPagoId = metodoPagoEntidad?.Id;
                var referencia = string.IsNullOrWhiteSpace(payment.Reference) ? "S/R" : payment.Reference.Trim();

                var detalle = new DetallePago(reciboId, metodoPagoId, referencia, payment.AmountMoneda, amountUSD, tasaAplicada, _currentUserService.UserId);
                _context.DetallesPago.Add(detalle);
            }

            // 5. Reconciliación previa del MontoTotalBase y MontoPagadoBase contra servicios y recibos activos (Riesgo 3)
            if (_context.DetallesServicioCuenta != null)
            {
                var totalRealServicios = await _context.DetallesServicioCuenta
                    .AsNoTracking()
                    .Where(d => d.CuentaServicioId == ar.CuentaServicioId && !d.IncluidoEnTarifaBase)
                    .SumAsync(d => (decimal?)(d.Precio * d.Cantidad), cancellationToken) ?? 0m;

                var totalPagadoPrevioRecibos = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == ar.CuentaServicioId && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .SelectMany(r => r.DetallesPago.Where(dp => !dp.Anulado))
                    .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

                if (totalRealServicios > 0.005m)
                {
                    ar.SincronizarMontos(totalRealServicios, Math.Max(ar.MontoPagadoBase, totalPagadoPrevioRecibos));
                }
            }

            // Aplicación del Patrón State (GoF): Registra el abono protegiendo contra sobrecobros y tolerando centavos (<= 0.005)
            ar.RegistrarAbono(totalAbonadoUSD);

            // 6. Persistencia atómica de toda la transacción (Recibo + Detalles + CuentaPorCobrar)
            await _context.SaveChangesAsync(cancellationToken);

            // 7. Emisión reactiva de saldo en tiempo real a todas las terminales (prevención de cobro concurrente)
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
                        _currentUserService.UserId
                    ),
                    cancellationToken
                );
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo emitir la actualización reactiva de balance para la cuenta {ArId}", ar.Id);
            }

            // 8. Notificación en tiempo real protegida ante excepciones externas
            if (ar.Estado == EstadoConstants.Cobrada)
            {
                try
                {
                    var pacienteNombre = ar.Cuenta?.Paciente?.NombreCorto ?? "Paciente";
                    await _notificationService.CreatePersistentNotificationAsync(
                        "Cuenta Liquidada",
                        $"La cuenta del paciente {pacienteNombre} ha sido saldada en su totalidad ($ {ar.MontoPagadoBase:N2}).",
                        "Success",
                        actionUrl: $"/facturacion?arId={ar.Id}",
                        ct: cancellationToken
                    );
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "No se pudo emitir la notificación persistente de liquidación para la cuenta {ArId}", ar.Id);
                }
            }

            return true;
        }

        private async Task<string> GenerarSiguienteNumeroComprobanteAsync(CancellationToken cancellationToken)
        {
            var prefix = DateTime.Now.ToString("ddMMyy");
            var count = await _context.RecibosFactura
                .Where(r => r.NumeroComprobante != null && r.NumeroComprobante.StartsWith(prefix + "-"))
                .CountAsync(cancellationToken);
            return $"{prefix}-{(count + 1):D2}";
        }
    }
}
