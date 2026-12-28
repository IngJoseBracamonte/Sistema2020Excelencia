using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class SettleBatchARCommandHandler : IRequestHandler<SettleBatchARCommand, SettleBatchARResultDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly INotificationService _notificationService;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<SettleBatchARCommandHandler>? _logger;
        private readonly ICajaTurnoResolverService? _turnoResolver;

        public SettleBatchARCommandHandler(
            IApplicationDbContext context,
            INotificationService notificationService,
            ICurrentUserService currentUserService,
            ILogger<SettleBatchARCommandHandler>? logger = null,
            ICajaTurnoResolverService? turnoResolver = null)
        {
            _context = context;
            _notificationService = notificationService;
            _currentUserService = currentUserService;
            _logger = logger;
            _turnoResolver = turnoResolver;
        }

        public async Task<SettleBatchARResultDto> Handle(SettleBatchARCommand request, CancellationToken cancellationToken)
        {
            if (request.Cuentas == null || request.Cuentas.Count == 0)
                throw new InvalidOperationException("Debe seleccionar al menos una cuenta por cobrar para liquidar.");

            if (request.Payments == null || request.Payments.Count == 0)
                throw new InvalidOperationException("Debe registrar al menos un instrumento de pago.");

            Guid? cajaDiariaId = null;
            if (_turnoResolver != null)
            {
                if (!_currentUserService.UserId.HasValue || _currentUserService.UserId.Value == Guid.Empty)
                    throw new UnauthorizedAccessException("Se requiere un usuario autenticado para liquidar el lote de CxC.");
                var turno = await _turnoResolver.ObtenerOCrearTurnoVigenteAsync(
                    _currentUserService.UserId.Value,
                    _currentUserService.UserName ?? "Cajero",
                    null,
                    cancellationToken);
                cajaDiariaId = turno.Id;
            }

            var distinctArIds = request.Cuentas.Select(c => c.ArId).Distinct().ToList();
            if (distinctArIds.Count != request.Cuentas.Count)
                throw new InvalidOperationException("Existen cuentas duplicadas en la solicitud de liquidación agrupada.");

            // 1. Cargar todas las CuentasPorCobrar con seguimiento
            var arsDb = await _context.CuentasPorCobrar
                .Include(a => a.Cuenta.Paciente)
                .Include(a => a.ConvenioTasaFija)
                .Where(a => distinctArIds.Contains(a.Id))
                .ToListAsync(cancellationToken);

            if (arsDb.Count != distinctArIds.Count)
                throw new KeyNotFoundException("Una o más cuentas por cobrar seleccionadas no fueron encontradas.");

            var arsById = arsDb.ToDictionary(a => a.Id);

            // 2. Resolver tasas fijas por cuenta y tasa BCV activa
            var tasaFijaIds = arsDb
                .Where(a => a.ConvenioTasaFijaId.HasValue && (a.ConvenioTasaFija == null || a.ConvenioTasaFija.TasaFijaBs <= 0))
                .Select(a => a.ConvenioTasaFijaId!.Value)
                .Distinct()
                .ToList();

            var tasasFijasMap = tasaFijaIds.Count > 0 && _context.ConveniosTasasFijas != null
                ? await _context.ConveniosTasasFijas
                    .AsNoTracking()
                    .Where(t => tasaFijaIds.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, t => t.TasaFijaBs, cancellationToken)
                : new Dictionary<Guid, decimal>();

            var tasaActualDb = _context.TasaCambio != null
                ? await _context.TasaCambio
                    .AsNoTracking()
                    .Where(t => t.Activo)
                    .OrderByDescending(t => t.Fecha)
                    .FirstOrDefaultAsync(cancellationToken)
                : null;
            decimal tasaBcvActual = tasaActualDb?.Monto ?? 0m;

            // 3. Reconciliación previa y validación de cartera homogénea (Estándar $ vs Tasa Fija Bs.)
            var cuentasPreparadas = new List<PreparedBatchAccount>();
            bool? esTasaFijaLote = null;

            foreach (var item in request.Cuentas)
            {
                var ar = arsById[item.ArId];
                if (ar.Estado == EstadoConstants.Cobrada)
                    throw new InvalidOperationException($"La cuenta del paciente {ar.Cuenta?.Paciente?.NombreCorto ?? ar.Id.ToString()} ya se encuentra saldada.");

                decimal? tasaFijaCuenta = null;
                if (ar.ConvenioTasaFija != null && ar.ConvenioTasaFija.TasaFijaBs > 0)
                {
                    tasaFijaCuenta = ar.ConvenioTasaFija.TasaFijaBs;
                }
                else if (ar.ConvenioTasaFijaId.HasValue && tasasFijasMap.TryGetValue(ar.ConvenioTasaFijaId.Value, out var tf) && tf > 0)
                {
                    tasaFijaCuenta = tf;
                }

                bool cuentaEsTasaFija = tasaFijaCuenta.HasValue && tasaFijaCuenta.Value > 0;
                if (esTasaFijaLote.HasValue && esTasaFijaLote.Value != cuentaEsTasaFija)
                {
                    throw new InvalidOperationException(
                        "No se pueden mezclar cuentas de CxC Estándar ($) con cuentas de CxC Tasa Fija (Bs.) en un mismo pago agrupado.");
                }
                esTasaFijaLote = cuentaEsTasaFija;

                // Reconciliación defensiva con servicios y pagos previos activos
                if (_context.DetallesServicioCuenta != null)
                {
                    var totalRealServicios = await _context.DetallesServicioCuenta
                        .AsNoTracking()
                        .Where(d => d.CuentaServicioId == ar.CuentaServicioId && !d.IncluidoEnTarifaBase)
                        .SumAsync(d => (decimal?)(d.Precio * d.Cantidad), cancellationToken) ?? 0m;

                    var totalPagadoPrevio = _context.RecibosFactura != null
                        ? await _context.RecibosFactura
                            .AsNoTracking()
                            .Where(r => r.CuentaServicioId == ar.CuentaServicioId && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                            .SelectMany(r => r.DetallesPago.Where(dp => !dp.Anulado))
                            .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m
                        : 0m;

                    if (totalRealServicios > 0.005m)
                    {
                        ar.SincronizarMontos(totalRealServicios, Math.Max(ar.MontoPagadoBase, totalPagadoPrevio));
                    }
                }

                var montoSolicitado = Math.Round(item.MontoAplicadoUSD, 2, MidpointRounding.AwayFromZero);
                if (montoSolicitado <= 0m)
                    throw new InvalidOperationException("El monto aplicado a cada cuenta seleccionada debe ser mayor a cero.");

                if (montoSolicitado > ar.SaldoPendienteBase + 0.005m)
                    throw new InvalidOperationException(
                        $"El monto a aplicar (${montoSolicitado:N2}) excede el saldo pendiente (${ar.SaldoPendienteBase:N2}) de la cuenta {ar.Cuenta?.Paciente?.NombreCorto ?? ar.Id.ToString()}.");

                var montoFinalUSD = Math.Abs(montoSolicitado - ar.SaldoPendienteBase) <= 0.005m
                    ? ar.SaldoPendienteBase
                    : montoSolicitado;

                decimal tasaEfectiva = tasaFijaCuenta ?? tasaBcvActual;
                if (tasaEfectiva <= 0m)
                    throw new InvalidOperationException("No existe una tasa de cambio activa configurada en el sistema.");

                decimal montoFinalBs = Math.Round(montoFinalUSD * tasaEfectiva, 2, MidpointRounding.AwayFromZero);

                cuentasPreparadas.Add(new PreparedBatchAccount
                {
                    Ar = ar,
                    TasaFijaCuenta = tasaFijaCuenta,
                    TasaEfectiva = tasaEfectiva,
                    MontoAplicadoUSD = montoFinalUSD,
                    MontoAplicadoBs = montoFinalBs
                });
            }

            bool esTasaFija = esTasaFijaLote ?? false;
            decimal totalAplicadoUSD = Math.Round(cuentasPreparadas.Sum(c => c.MontoAplicadoUSD), 2, MidpointRounding.AwayFromZero);
            decimal totalAplicadoBs = Math.Round(cuentasPreparadas.Sum(c => c.MontoAplicadoBs), 2, MidpointRounding.AwayFromZero);

            // 4. Resolver y validar instrumentos de pago
            var metodosPagoCatalog = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            var instrumentos = new List<PreparedInstrument>();
            decimal tasaPonderadaLote = totalAplicadoUSD > 0m
                ? Math.Round(totalAplicadoBs / totalAplicadoUSD, 4, MidpointRounding.AwayFromZero)
                : (tasaBcvActual > 0m ? tasaBcvActual : 1m);

            foreach (var p in request.Payments)
            {
                var metodoEntidad = metodosPagoCatalog.FirstOrDefault(m =>
                    string.Equals(m.Valor, p.Method, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Nombre, p.Method, StringComparison.OrdinalIgnoreCase));

                int grupoMoneda;
                if (metodoEntidad != null)
                {
                    grupoMoneda = metodoEntidad.GrupoMoneda;
                }
                else
                {
                    var lower = (p.Method ?? string.Empty).ToLowerInvariant();
                    grupoMoneda = (lower.Contains("bs") || lower.Contains("móvil") || lower.Contains("movil") || lower.Contains("punto") || lower.Contains("transferencia"))
                        ? 2
                        : 1;
                }

                decimal tasaAplicada;
                decimal equivUSD;
                if (grupoMoneda == 1)
                {
                    tasaAplicada = 1m;
                    equivUSD = Math.Round(p.AmountMoneda, 2, MidpointRounding.AwayFromZero);
                }
                else
                {
                    tasaAplicada = esTasaFija
                        ? tasaPonderadaLote
                        : (p.TasaAplicada > 0m ? p.TasaAplicada : tasaBcvActual);
                    if (tasaAplicada <= 0m)
                        throw new InvalidOperationException("La tasa de cambio debe ser mayor a cero para pagos en Bolívares.");
                    equivUSD = Math.Round(p.AmountMoneda / tasaAplicada, 2, MidpointRounding.AwayFromZero);
                }

                var refLimpia = string.IsNullOrWhiteSpace(p.Reference) ? "S/R" : p.Reference.Trim();
                instrumentos.Add(new PreparedInstrument
                {
                    MetodoPagoId = metodoEntidad?.Id,
                    MetodoPagoNombre = metodoEntidad?.Nombre ?? p.Method ?? "Pago",
                    GrupoMoneda = grupoMoneda,
                    Referencia = refLimpia,
                    MontoOriginal = Math.Round(p.AmountMoneda, 2, MidpointRounding.AwayFromZero),
                    EquivalenteUSD = equivUSD,
                    TasaAplicada = tasaAplicada
                });
            }

            // 5. Verificación estricta de cuadre contable (Partida Doble)
            if (esTasaFija && instrumentos.All(i => i.GrupoMoneda == 2))
            {
                decimal totalRecibidoBs = Math.Round(instrumentos.Sum(i => i.MontoOriginal), 2, MidpointRounding.AwayFromZero);
                if (Math.Abs(totalRecibidoBs - totalAplicadoBs) > 0.05m)
                {
                    throw new InvalidOperationException(
                        $"Descuadre contable en Lote Tasa Fija: El pago recibido (Bs. {totalRecibidoBs:N2}) no coincide con el total aplicado a las cuentas (Bs. {totalAplicadoBs:N2}).");
                }
            }
            else
            {
                decimal totalRecibidoUSD = Math.Round(instrumentos.Sum(i => i.EquivalenteUSD), 2, MidpointRounding.AwayFromZero);
                if (Math.Abs(totalRecibidoUSD - totalAplicadoUSD) > 0.02m)
                {
                    throw new InvalidOperationException(
                        $"Descuadre contable en Lote: El pago neto recibido (${totalRecibidoUSD:N2}) no coincide con el total aplicado a las cuentas (${totalAplicadoUSD:N2}).");
                }
            }

            // 6. Construir cabecera de Lote (LiquidacionLoteCxC)
            var codigoLote = await GenerarSiguienteCodigoLoteAsync(cancellationToken);
            var primerAr = cuentasPreparadas[0].Ar;
            var conveniosDistintos = cuentasPreparadas
                .Select(c => c.Ar.Cuenta?.ConvenioId)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();
            var cedulasDistintas = cuentasPreparadas
                .Select(c => c.Ar.Cuenta?.Paciente?.CedulaPasaporte ?? string.Empty)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string tipoAgrupacion;
            if (!string.IsNullOrWhiteSpace(request.TipoAgrupacion))
            {
                tipoAgrupacion = request.TipoAgrupacion.Trim().ToUpperInvariant();
            }
            else if (conveniosDistintos.Count == 1)
            {
                tipoAgrupacion = "CONVENIO";
            }
            else if (cedulasDistintas.Count <= 1)
            {
                tipoAgrupacion = "PACIENTE";
            }
            else
            {
                tipoAgrupacion = "RESPONSABLE";
            }

            string nombrePagador = !string.IsNullOrWhiteSpace(request.NombrePagador)
                ? request.NombrePagador.Trim()
                : (primerAr.Cuenta?.Paciente?.NombreCorto ?? "Cliente");

            string identificacionPagador = !string.IsNullOrWhiteSpace(request.IdentificacionPagador)
                ? request.IdentificacionPagador.Trim()
                : (primerAr.Cuenta?.Paciente?.CedulaPasaporte ?? string.Empty);

            int? convenioLoteId = conveniosDistintos.Count == 1 ? conveniosDistintos[0] : null;
            var referenciaPrincipal = string.Join(" / ", instrumentos
                .Where(i => i.MontoOriginal > 0m && !string.Equals(i.Referencia, "S/R", StringComparison.OrdinalIgnoreCase))
                .Select(i => i.Referencia)
                .Distinct());

            var usuarioCargaId = request.UsuarioCarga ?? _currentUserService.UserId;

            var lote = new LiquidacionLoteCxC(new LiquidacionLoteDatos(
                codigoLote,
                tipoAgrupacion,
                nombrePagador,
                identificacionPagador,
                convenioLoteId,
                esTasaFija,
                totalAplicadoUSD,
                totalAplicadoBs,
                cuentasPreparadas.Count,
                string.IsNullOrWhiteSpace(referenciaPrincipal) ? "S/R" : referenciaPrincipal,
                request.Observaciones,
                usuarioCargaId));

            foreach (var inst in instrumentos)
            {
                lote.AgregarInstrumento(new LiquidacionLoteInstrumentoDatos(
                    inst.MetodoPagoId,
                    inst.MetodoPagoNombre,
                    inst.GrupoMoneda,
                    inst.Referencia,
                    inst.MontoOriginal,
                    inst.EquivalenteUSD,
                    inst.TasaAplicada));
            }

            if (_context.LiquidacionesLoteCxC != null)
            {
                _context.LiquidacionesLoteCxC.Add(lote);
            }

            // 7. Resolver o crear un recibo por cuenta vinculado al mismo turno del lote.
            var reciboIdPorAr = new Dictionary<Guid, Guid>();
            int correlativoComprobanteOffset = 0;
            foreach (var cta in cuentasPreparadas)
            {
                var reciboQuery = _context.RecibosFactura
                    .Where(r => r.CuentaServicioId == cta.Ar.CuentaServicioId
                             && r.EstadoFiscalId == EstadoFiscalConstants.BorradorId);

                ReciboFactura? recibo;
                if (cajaDiariaId.HasValue)
                {
                    recibo = await reciboQuery
                        .Where(r => r.CajaDiariaId == cajaDiariaId.Value
                                 || (!r.CajaDiariaId.HasValue && !r.DetallesPago.Any()))
                        .OrderByDescending(r => r.FechaEmision)
                        .FirstOrDefaultAsync(cancellationToken);
                }
                else
                {
                    recibo = await reciboQuery.OrderByDescending(r => r.FechaEmision).FirstOrDefaultAsync(cancellationToken);
                }

                if (recibo == null)
                {
                    var numeroComprobante = await GenerarSiguienteNumeroComprobanteAsync(correlativoComprobanteOffset++, cancellationToken);
                    var montosRecibo = new ReciboFacturaMontos(cta.TasaEfectiva, cta.Ar.MontoTotalBase, 0m);
                    recibo = new ReciboFactura(cta.Ar.CuentaServicioId, cta.Ar.PacienteId, cajaDiariaId, montosRecibo, EstadoConstants.Borrador, numeroComprobante);
                    _context.RecibosFactura.Add(recibo);
                }
                else if (cajaDiariaId.HasValue && !recibo.CajaDiariaId.HasValue)
                {
                    recibo.VincularTurnoCaja(cajaDiariaId.Value);
                }

                reciboIdPorAr[cta.Ar.Id] = recibo.Id;
            }

            // 8. Distribución exacta en cascada (Waterfall FIFO) de instrumentos -> DetallePago por cuenta
            var positivos = instrumentos.Where(i => i.MontoOriginal > 0m).ToList();
            if (positivos.Count == 0)
                throw new InvalidOperationException("Debe existir al menos un instrumento de pago positivo.");

            var remanenteInstUSD = positivos.Select(i => i.EquivalenteUSD).ToArray();
            var remanenteInstMoneda = positivos.Select(i => i.MontoOriginal).ToArray();
            int instIdx = 0;

            for (int cIdx = 0; cIdx < cuentasPreparadas.Count; cIdx++)
            {
                var cta = cuentasPreparadas[cIdx];
                var reciboId = reciboIdPorAr[cta.Ar.Id];
                decimal porCubrirUSD = cta.MontoAplicadoUSD;
                decimal porCubrirBs = cta.MontoAplicadoBs;

                while (porCubrirUSD > 0.004m && instIdx < positivos.Count)
                {
                    var inst = positivos[instIdx];
                    bool esUltimoInstrumento = instIdx == positivos.Count - 1;
                    bool esUltimaCuenta = cIdx == cuentasPreparadas.Count - 1;

                    decimal tramoUSD;
                    decimal tramoMoneda;
                    decimal tasaTramo = inst.GrupoMoneda == 1 ? 1m : (cta.TasaFijaCuenta ?? inst.TasaAplicada);

                    if (esTasaFija && inst.GrupoMoneda == 2)
                    {
                        // En Tasa Fija Bs., distribuimos en Bolívares exactos respetando la tasa congelada de cada cuenta
                        decimal disponibleBs = remanenteInstMoneda[instIdx];
                        if (disponibleBs <= 0.004m)
                        {
                            instIdx++;
                            continue;
                        }

                        if (esUltimaCuenta && esUltimoInstrumento)
                        {
                            tramoMoneda = Math.Round(porCubrirBs, 2, MidpointRounding.AwayFromZero);
                            tramoUSD = Math.Round(porCubrirUSD, 2, MidpointRounding.AwayFromZero);
                        }
                        else if (disponibleBs + 0.01m >= porCubrirBs)
                        {
                            tramoMoneda = Math.Round(porCubrirBs, 2, MidpointRounding.AwayFromZero);
                            tramoUSD = Math.Round(porCubrirUSD, 2, MidpointRounding.AwayFromZero);
                        }
                        else
                        {
                            tramoMoneda = Math.Round(disponibleBs, 2, MidpointRounding.AwayFromZero);
                            tramoUSD = Math.Round(tramoMoneda / tasaTramo, 2, MidpointRounding.AwayFromZero);
                        }

                        remanenteInstMoneda[instIdx] = Math.Max(0m, Math.Round(remanenteInstMoneda[instIdx] - tramoMoneda, 2, MidpointRounding.AwayFromZero));
                        remanenteInstUSD[instIdx] = Math.Max(0m, Math.Round(remanenteInstUSD[instIdx] - tramoUSD, 2, MidpointRounding.AwayFromZero));
                    }
                    else
                    {
                        decimal disponibleUSD = remanenteInstUSD[instIdx];
                        if (disponibleUSD <= 0.004m)
                        {
                            instIdx++;
                            continue;
                        }

                        if (esUltimaCuenta && esUltimoInstrumento)
                        {
                            tramoUSD = Math.Round(porCubrirUSD, 2, MidpointRounding.AwayFromZero);
                        }
                        else if (disponibleUSD + 0.005m >= porCubrirUSD)
                        {
                            tramoUSD = Math.Round(porCubrirUSD, 2, MidpointRounding.AwayFromZero);
                        }
                        else
                        {
                            tramoUSD = Math.Round(disponibleUSD, 2, MidpointRounding.AwayFromZero);
                        }

                        tramoMoneda = inst.GrupoMoneda == 1
                            ? tramoUSD
                            : Math.Round(tramoUSD * tasaTramo, 2, MidpointRounding.AwayFromZero);

                        remanenteInstUSD[instIdx] = Math.Max(0m, Math.Round(remanenteInstUSD[instIdx] - tramoUSD, 2, MidpointRounding.AwayFromZero));
                        remanenteInstMoneda[instIdx] = Math.Max(0m, Math.Round(remanenteInstMoneda[instIdx] - tramoMoneda, 2, MidpointRounding.AwayFromZero));
                    }

                    if (tramoMoneda > 0m && tramoUSD > 0m)
                    {
                        var detalle = new DetallePago(
                            reciboId,
                            inst.MetodoPagoId,
                            inst.Referencia,
                            tramoMoneda,
                            tramoUSD,
                            tasaTramo,
                            usuarioCargaId);
                        detalle.VincularLiquidacionLote(lote.Id);
                        _context.DetallesPago.Add(detalle);
                    }

                    porCubrirUSD = Math.Max(0m, Math.Round(porCubrirUSD - tramoUSD, 2, MidpointRounding.AwayFromZero));
                    porCubrirBs = Math.Max(0m, Math.Round(porCubrirBs - (inst.GrupoMoneda == 2 ? tramoMoneda : Math.Round(tramoUSD * cta.TasaEfectiva, 2, MidpointRounding.AwayFromZero)), 2, MidpointRounding.AwayFromZero));

                    if ((esTasaFija && inst.GrupoMoneda == 2 ? remanenteInstMoneda[instIdx] : remanenteInstUSD[instIdx]) <= 0.004m)
                    {
                        instIdx++;
                    }
                }

                // Aplicar el abono a la CuentaPorCobrar vía Patrón State
                cta.Ar.RegistrarAbono(cta.MontoAplicadoUSD);
            }

            // 9. Persistencia atómica única
            await _context.SaveChangesAsync(cancellationToken);

            // 10. Notificación en tiempo real SignalR para cada cuenta actualizada
            foreach (var cta in cuentasPreparadas)
            {
                try
                {
                    await _notificationService.BroadcastARBalanceUpdateAsync(
                        new ARBalanceUpdateNotificationDto(
                            cta.Ar.Id,
                            cta.Ar.CuentaServicioId,
                            cta.Ar.MontoTotalBase,
                            cta.Ar.MontoPagadoBase,
                            cta.Ar.SaldoPendienteBase,
                            cta.Ar.Estado,
                            usuarioCargaId),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "No se pudo emitir actualización SignalR de balance para cuenta {ArId} en lote {CodigoLote}.", cta.Ar.Id, codigoLote);
                }
            }

            return new SettleBatchARResultDto
            {
                LiquidacionLoteId = lote.Id,
                CodigoLote = lote.CodigoLote,
                CantidadCuentas = lote.CantidadCuentas,
                MontoTotalAplicadoUSD = lote.MontoTotalAplicadoUSD,
                MontoTotalAplicadoBs = lote.MontoTotalAplicadoBs,
                EsTasaFija = lote.EsTasaFija
            };
        }

        private async Task<string> GenerarSiguienteCodigoLoteAsync(CancellationToken cancellationToken)
        {
            var prefix = $"LIQ-{VenezuelaTimeHelper.Now():yyyyMM}-";
            int count = _context.LiquidacionesLoteCxC != null
                ? await _context.LiquidacionesLoteCxC
                    .AsNoTracking()
                    .Where(l => l.CodigoLote.StartsWith(prefix))
                    .CountAsync(cancellationToken)
                : 0;
            return $"{prefix}{(count + 1):D4}";
        }

        private async Task<string> GenerarSiguienteNumeroComprobanteAsync(int offset, CancellationToken cancellationToken)
        {
            var prefix = DateTime.Now.ToString("ddMMyy");
            var count = await _context.RecibosFactura
                .Where(r => r.NumeroComprobante != null && r.NumeroComprobante.StartsWith(prefix + "-"))
                .CountAsync(cancellationToken);
            return $"{prefix}-{(count + 1 + offset):D2}";
        }

        private sealed class PreparedBatchAccount
        {
            public CuentaPorCobrar Ar { get; init; } = null!;
            public decimal? TasaFijaCuenta { get; init; }
            public decimal TasaEfectiva { get; init; }
            public decimal MontoAplicadoUSD { get; init; }
            public decimal MontoAplicadoBs { get; init; }
        }

        private sealed class PreparedInstrument
        {
            public Guid? MetodoPagoId { get; init; }
            public string MetodoPagoNombre { get; init; } = string.Empty;
            public int GrupoMoneda { get; init; }
            public string Referencia { get; init; } = string.Empty;
            public decimal MontoOriginal { get; init; }
            public decimal EquivalenteUSD { get; init; }
            public decimal TasaAplicada { get; init; }
        }
    }
}
