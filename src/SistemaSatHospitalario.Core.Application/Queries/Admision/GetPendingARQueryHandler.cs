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

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPendingARQueryHandler : IRequestHandler<GetPendingARQuery, List<PendingARDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPendingARQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<PendingARDto>> Handle(GetPendingARQuery request, CancellationToken cancellationToken)
        {
            await SincronizarCuentasHuerfanasAsync(cancellationToken);

            var rawList = await ObtenerCuentasBaseAsync(request, cancellationToken);
            if (rawList.Count == 0)
            {
                return new List<PendingARDto>();
            }

            var deduplicatedList = DeduplicarCuentas(rawList);
            var cuentaIds = deduplicatedList.Select(r => r.CuentaId).Distinct().ToList();

            var tasaFijaIds = deduplicatedList
                .Where(r => r.ConvenioTasaFijaId.HasValue)
                .Select(r => r.ConvenioTasaFijaId!.Value)
                .Distinct()
                .ToList();
            var tasasFijasMap = await ObtenerTasasFijasMapAsync(tasaFijaIds, cancellationToken);

            var conceptos = await ObtenerConceptosAsync(cuentaIds, cancellationToken);
            var recibos = await ObtenerRecibosAsync(cuentaIds, cancellationToken);
            var reciboIds = recibos.Select(r => r.Id).Distinct().ToList();
            var pagos = await ObtenerPagosAsync(reciboIds, cancellationToken);
            var arIds = deduplicatedList.Select(r => r.ArId).Distinct().ToList();
            var garantiasPorAr = await ObtenerGarantiasPorArAsync(arIds, cancellationToken);

            return MapearResultados(request, deduplicatedList, conceptos, recibos, pagos, garantiasPorAr, tasasFijasMap);
        }

        private async Task<Dictionary<Guid, decimal>> ObtenerTasasFijasMapAsync(List<Guid> tasaFijaIds, CancellationToken cancellationToken)
        {
            if (_context.ConveniosTasasFijas == null || tasaFijaIds.Count == 0)
            {
                return new Dictionary<Guid, decimal>();
            }

            return await _context.ConveniosTasasFijas
                .AsNoTracking()
                .Where(t => tasaFijaIds.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.TasaFijaBs, cancellationToken);
        }

        private async Task SincronizarCuentasHuerfanasAsync(CancellationToken cancellationToken)
        {
            if (_context.CuentasServicios == null || _context.CuentasPorCobrar == null || _context.DetallesServicioCuenta == null)
            {
                return;
            }

            var existingArCuentaIds = await _context.CuentasPorCobrar
                .AsNoTracking()
                .Select(ar => ar.CuentaServicioId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var existingSet = new HashSet<Guid>(existingArCuentaIds);

            var cuentasCandidatas = await _context.CuentasServicios
                .AsNoTracking()
                .Where(c => c.EstadoId != EstadoCuentaConstants.AnuladaId)
                .Select(c => new
                {
                    c.Id,
                    c.PacienteId,
                    c.ConvenioId,
                    c.EstadoId,
                    c.FechaCarga
                })
                .ToListAsync(cancellationToken);

            var cuentasSinAr = cuentasCandidatas
                .Where(c => !existingSet.Contains(c.Id))
                .ToList();

            if (cuentasSinAr.Count == 0)
            {
                return;
            }

            var missingIds = cuentasSinAr.Select(c => c.Id).ToList();

            var detallesMissing = await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => missingIds.Contains(d.CuentaServicioId) && !d.IncluidoEnTarifaBase)
                .Select(d => new
                {
                    d.CuentaServicioId,
                    Subtotal = d.Precio * d.Cantidad
                })
                .ToListAsync(cancellationToken);

            var totalesPorCuenta = detallesMissing
                .GroupBy(d => d.CuentaServicioId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Subtotal));

            Dictionary<Guid, decimal> pagadoPorCuenta = new();
            if (_context.RecibosFactura != null && _context.DetallesPago != null)
            {
                var recibosMissing = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => missingIds.Contains(r.CuentaServicioId) && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                    .Select(r => new { r.Id, r.CuentaServicioId })
                    .ToListAsync(cancellationToken);

                if (recibosMissing.Count > 0)
                {
                    var reciboIds = recibosMissing.Select(r => r.Id).ToList();
                    var pagosMissing = await _context.DetallesPago
                        .AsNoTracking()
                        .Where(dp => reciboIds.Contains(dp.ReciboFacturaId))
                        .Select(dp => new { dp.ReciboFacturaId, dp.EquivalenteAbonadoBase })
                        .ToListAsync(cancellationToken);

                    pagadoPorCuenta = (from r in recibosMissing
                                       join p in pagosMissing on r.Id equals p.ReciboFacturaId
                                       group p by r.CuentaServicioId into g
                                       select new { CuentaId = g.Key, Pagado = g.Sum(x => x.EquivalenteAbonadoBase) })
                                      .ToDictionary(x => x.CuentaId, x => x.Pagado);
                }
            }

            Dictionary<int, (Guid Id, DateTime Inicio)> tasaFijaPorConvenio = new();
            if (_context.ConveniosTasasFijas != null)
            {
                var vigencias = await _context.ConveniosTasasFijas
                    .AsNoTracking()
                    .Where(t => t.Vigente)
                    .OrderByDescending(t => t.FechaInicioVigencia)
                    .Select(t => new { t.Id, t.ConvenioId, t.FechaInicioVigencia })
                    .ToListAsync(cancellationToken);

                tasaFijaPorConvenio = vigencias
                    .GroupBy(v => v.ConvenioId)
                    .ToDictionary(g => g.Key, g => (g.First().Id, g.First().FechaInicioVigencia));
            }

            bool huboInserciones = false;
            foreach (var cta in cuentasSinAr)
            {
                if (!totalesPorCuenta.TryGetValue(cta.Id, out var totalServicios) || totalServicios <= 0.005m)
                {
                    continue;
                }

                var pagadoPrevio = pagadoPorCuenta.GetValueOrDefault(cta.Id, 0m);
                Guid? convenioTasaFijaId = null;
                if (cta.ConvenioId.HasValue)
                {
                    if (cta.EstadoId == EstadoCuentaConstants.AbiertaId)
                    {
                        convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                            _context,
                            cta.ConvenioId,
                            cancellationToken,
                            autoCongelarPdvsa: true);
                    }
                    else if (tasaFijaPorConvenio.TryGetValue(cta.ConvenioId.Value, out var tfInfo)
                             && cta.FechaCarga >= tfInfo.Inicio)
                    {
                        convenioTasaFijaId = tfInfo.Id;
                    }
                }
                var nuevaAr = new CuentaPorCobrar(cta.Id, cta.PacienteId, totalServicios, pagadoPrevio, convenioTasaFijaId);

                _context.CuentasPorCobrar.Add(nuevaAr);
                huboInserciones = true;
            }

            if (huboInserciones)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
        }

        private async Task<List<RawARRecord>> ObtenerCuentasBaseAsync(GetPendingARQuery request, CancellationToken cancellationToken)
        {
            var baseQuery = from ar in _context.CuentasPorCobrar.AsNoTracking()
                            join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                            join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                            join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                            from conv in convJoin.DefaultIfEmpty()
                            join resp in _context.ResponsablesIngreso.AsNoTracking() on cta.Id equals resp.CuentaServicioId into respJoin
                            from resp in respJoin.DefaultIfEmpty()
                            where cta.EstadoId != EstadoCuentaConstants.AnuladaId
                            select new RawARRecord
                            {
                                ArId = ar.Id,
                                CuentaId = ar.CuentaServicioId,
                                PacienteNombre = pac.NombreCorto,
                                PacienteCedula = pac.CedulaPasaporte,
                                TipoIngreso = cta.TipoIngresoNav != null ? cta.TipoIngresoNav.Nombre : TipoIngresoConstants.ToLegacyString(cta.TipoIngresoId),
                                AreaClinicaId = cta.AreaClinicaId,
                                AreaClinicaNombre = cta.AreaClinica != null ? cta.AreaClinica.Nombre : null,
                                SubAreaClinica = cta.SubAreaClinica,
                                SeguroNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                                MontoTotal = ar.MontoTotalBase,
                                MontoPagadoBase = ar.MontoPagadoBase,
                                FechaEmision = ar.FechaCreacion,
                                Estado = ar.Estado,
                                IsAudited = ar.IsAudited || cta.ConvenioId == null,
                                QuienAutorizo = ar.QuienAutorizo,
                                DoctorProcedimiento = ar.DoctorProcedimiento,
                                InformacionAdicional = ar.InformacionAdicional,
                                CompromisoGenerado = ar.CompromisoGenerado,
                                GarantiaGenerada = ar.GarantiaGenerada,
                                DiasLiquidar = ar.DiasLiquidar,
                                Cuotas = ar.Cuotas,
                                FechaCompromiso = ar.FechaCompromiso,
                                FechaVencimiento = ar.FechaVencimiento,
                                FechaNacimiento = pac.FechaNacimiento,
                                TelefonoContact = pac.TelefonoContact,
                                ConvenioId = cta.ConvenioId,
                                ConvenioTasaFijaId = ar.ConvenioTasaFijaId,
                                ResponsableNombre = resp != null ? resp.NombresApellidos : null,
                                ResponsableCedula = resp != null ? resp.CedulaPasaporte : null,
                                ResponsableParentesco = resp != null ? resp.Parentesco : null,
                                ResponsableTelefono = resp != null ? resp.TelefonoPrincipal : null,
                                ResponsableDireccion = resp != null ? resp.DireccionHabitacion : null
                            };

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                var term = request.SearchTerm.Trim();
                baseQuery = baseQuery.Where(ar =>
                    ar.PacienteNombre.Contains(term) ||
                    ar.PacienteCedula.Contains(term) ||
                    (ar.ResponsableCedula != null && ar.ResponsableCedula.Contains(term)) ||
                    (ar.ResponsableNombre != null && ar.ResponsableNombre.Contains(term)));
            }

            if (request.StartDate.HasValue)
            {
                var start = request.StartDate.Value.Date;
                baseQuery = baseQuery.Where(ar => ar.FechaEmision >= start);
            }

            if (request.EndDate.HasValue)
            {
                var endExclusive = request.EndDate.Value.Date.AddDays(1);
                baseQuery = baseQuery.Where(ar => ar.FechaEmision < endExclusive);
            }

            if (request.SoloCompromiso.HasValue && request.SoloCompromiso.Value)
            {
                baseQuery = baseQuery.Where(ar => ar.CompromisoGenerado && ar.SeguroNombre == EstadoConstants.Particular);
            }

            if (string.Equals(request.TipoCartera, "PARTICULAR", StringComparison.OrdinalIgnoreCase))
            {
                baseQuery = baseQuery.Where(ar => ar.ConvenioId == null);
            }
            else if (string.Equals(request.TipoCartera, "SEGURO", StringComparison.OrdinalIgnoreCase))
            {
                baseQuery = baseQuery.Where(ar => ar.ConvenioId != null);
            }

            if (request.SoloGarantia.HasValue && request.SoloGarantia.Value)
            {
                baseQuery = baseQuery.Where(ar => ar.GarantiaGenerada);
            }

            return await baseQuery.OrderByDescending(ar => ar.FechaEmision).ToListAsync(cancellationToken);
        }

        private static List<ConsolidatedARRecord> DeduplicarCuentas(List<RawARRecord> rawList)
        {
            return rawList
                .GroupBy(r => r.CuentaId)
                .Select(g =>
                {
                    var primary = g.OrderByDescending(x => x.FechaEmision).First();
                    // Solución Riesgo 1: usar Max en lugar de Sum para no duplicar MontoPagadoBase si existen filas repetidas
                    var totalPagadoConsolidado = g.Max(x => x.MontoPagadoBase);
                    var anyCompromiso = g.Any(x => x.CompromisoGenerado);
                    var anyGarantia = g.Any(x => x.GarantiaGenerada);
                    var anyAudited = g.Any(x => x.IsAudited);
                    var ordenados = g.OrderByDescending(x => x.FechaEmision).ToList();

                    return new ConsolidatedARRecord
                    {
                        ArId = primary.ArId,
                        CuentaId = g.Key,
                        PacienteNombre = primary.PacienteNombre,
                        PacienteCedula = primary.PacienteCedula,
                        TipoIngreso = primary.TipoIngreso,
                        AreaClinicaId = primary.AreaClinicaId,
                        AreaClinicaNombre = primary.AreaClinicaNombre,
                        SubAreaClinica = primary.SubAreaClinica,
                        SeguroNombre = primary.SeguroNombre,
                        MontoTotal = primary.MontoTotal,
                        MontoPagadoBase = totalPagadoConsolidado,
                        FechaEmision = primary.FechaEmision,
                        Estado = primary.Estado,
                        IsAudited = anyAudited,
                        QuienAutorizo = primary.QuienAutorizo,
                        DoctorProcedimiento = primary.DoctorProcedimiento,
                        InformacionAdicional = ordenados.Select(x => x.InformacionAdicional).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
                        CompromisoGenerado = anyCompromiso,
                        GarantiaGenerada = anyGarantia,
                        DiasLiquidar = ordenados.Select(x => x.DiasLiquidar).FirstOrDefault(v => v.HasValue),
                        Cuotas = ordenados.Select(x => x.Cuotas).FirstOrDefault(v => v.HasValue),
                        FechaCompromiso = ordenados.Select(x => x.FechaCompromiso).FirstOrDefault(v => v.HasValue),
                        FechaVencimiento = ordenados.Select(x => x.FechaVencimiento).FirstOrDefault(v => v.HasValue),
                        FechaNacimiento = primary.FechaNacimiento,
                        TelefonoContact = primary.TelefonoContact,
                        ConvenioId = primary.ConvenioId,
                        ConvenioTasaFijaId = ordenados.Select(x => x.ConvenioTasaFijaId).FirstOrDefault(v => v.HasValue),
                        ResponsableNombre = primary.ResponsableNombre,
                        ResponsableCedula = primary.ResponsableCedula,
                        ResponsableParentesco = primary.ResponsableParentesco,
                        ResponsableTelefono = primary.ResponsableTelefono,
                        ResponsableDireccion = primary.ResponsableDireccion
                    };
                })
                .ToList();
        }

        private async Task<List<ConceptoResumen>> ObtenerConceptosAsync(List<Guid> cuentaIds, CancellationToken cancellationToken)
        {
            return await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => cuentaIds.Contains(d.CuentaServicioId))
                .Select(d => new ConceptoResumen
                {
                    CuentaServicioId = d.CuentaServicioId,
                    Descripcion = d.Descripcion,
                    MontoBase = d.IncluidoEnTarifaBase ? 0m : d.Precio * d.Cantidad,
                    MostrarEnCompromiso = d.MostrarEnCompromiso,
                    AreaClinicaId = d.AreaClinicaId,
                    AreaOrigen = d.AreaClinica != null
                        ? (d.AreaClinica.Sede != null && !string.IsNullOrEmpty(d.AreaClinica.Sede.Nombre)
                            ? d.AreaClinica.Sede.Nombre
                            : d.AreaClinica.Nombre)
                        : null
                })
                .ToListAsync(cancellationToken);
        }

        private async Task<List<ReciboResumen>> ObtenerRecibosAsync(List<Guid> cuentaIds, CancellationToken cancellationToken)
        {
            return await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => cuentaIds.Contains(r.CuentaServicioId) && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .Select(r => new ReciboResumen
                {
                    Id = r.Id,
                    CuentaServicioId = r.CuentaServicioId,
                    FechaEmision = r.FechaEmision
                })
                .OrderByDescending(r => r.FechaEmision)
                .ToListAsync(cancellationToken);
        }

        private async Task<List<PagoResumen>> ObtenerPagosAsync(List<Guid> reciboIds, CancellationToken cancellationToken)
        {
            return await _context.DetallesPago
                .AsNoTracking()
                .Where(dp => reciboIds.Contains(dp.ReciboFacturaId))
                .Select(dp => new PagoResumen
                {
                    ReciboFacturaId = dp.ReciboFacturaId,
                    MetodoNombre = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.Nombre : "Pago",
                    ReferenciaBancaria = dp.ReferenciaBancaria,
                    EquivalenteAbonadoBase = dp.EquivalenteAbonadoBase,
                    MontoAbonadoMoneda = dp.MontoAbonadoMoneda,
                    FechaPago = dp.FechaPago,
                    LiquidacionLoteId = dp.LiquidacionLoteId,
                    CodigoLote = dp.LiquidacionLote != null ? dp.LiquidacionLote.CodigoLote : null
                })
                .ToListAsync(cancellationToken);
        }

        private async Task<Dictionary<Guid, List<GarantiaItemDto>>> ObtenerGarantiasPorArAsync(List<Guid> arIds, CancellationToken cancellationToken)
        {
            if (_context.GarantiasItems == null || arIds.Count == 0)
            {
                return new Dictionary<Guid, List<GarantiaItemDto>>();
            }

            var items = await _context.GarantiasItems
                .AsNoTracking()
                .Where(g => arIds.Contains(g.CuentaPorCobrarId))
                .Select(g => new
                {
                    g.CuentaPorCobrarId,
                    g.Descripcion,
                    g.ValorEstimado
                })
                .ToListAsync(cancellationToken);

            return items
                .GroupBy(g => g.CuentaPorCobrarId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => new GarantiaItemDto
                    {
                        Descripcion = x.Descripcion,
                        ValorEstimado = x.ValorEstimado
                    }).ToList());
        }

        private static List<PendingARDto> MapearResultados(
            GetPendingARQuery request,
            List<ConsolidatedARRecord> deduplicatedList,
            List<ConceptoResumen> conceptos,
            List<ReciboResumen> recibos,
            List<PagoResumen> pagos,
            Dictionary<Guid, List<GarantiaItemDto>> garantiasPorAr,
            Dictionary<Guid, decimal> tasasFijasMap)
        {
            var result = new List<PendingARDto>();

            foreach (var ar in deduplicatedList)
            {
                decimal? tasaFija = ar.ConvenioTasaFijaId.HasValue && tasasFijasMap.TryGetValue(ar.ConvenioTasaFijaId.Value, out var tf) && tf > 0
                    ? tf
                    : null;
                bool esTasaFija = tasaFija.HasValue;

                if (request.SoloTasaFija.HasValue && request.SoloTasaFija.Value != esTasaFija)
                {
                    continue;
                }

                string fallbackAreaCuenta = !string.IsNullOrWhiteSpace(ar.AreaClinicaNombre)
                    ? ar.AreaClinicaNombre!
                    : (!string.IsNullOrWhiteSpace(ar.SubAreaClinica) ? ar.SubAreaClinica! : ar.TipoIngreso);

                var conceptosDeCuenta = conceptos
                    .Where(c => c.CuentaServicioId == ar.CuentaId)
                    .Select(c => new ConceptoFacturadoDto
                    {
                        Descripcion = c.Descripcion,
                        MontoBase = c.MontoBase,
                        MostrarEnCompromiso = c.MostrarEnCompromiso,
                        AreaClinicaId = c.AreaClinicaId ?? ar.AreaClinicaId,
                        AreaOrigen = !string.IsNullOrWhiteSpace(c.AreaOrigen) ? c.AreaOrigen : fallbackAreaCuenta
                    })
                    .ToList();

                decimal totalCuentaCalculado = conceptosDeCuenta.Sum(c => c.MontoBase);
                decimal montoTotalEfectivo = totalCuentaCalculado > 0 ? totalCuentaCalculado : ar.MontoTotal;

                var pagosDeCuenta = (from dp in pagos
                                     join r in recibos on dp.ReciboFacturaId equals r.Id
                                     where r.CuentaServicioId == ar.CuentaId
                                     let fechaPagoReal = dp.FechaPago != default ? dp.FechaPago : r.FechaEmision
                                     orderby fechaPagoReal
                                     select new PaymentHistoryDto
                                     {
                                         Fecha = fechaPagoReal,
                                         Metodo = dp.MetodoNombre,
                                         Referencia = dp.ReferenciaBancaria ?? string.Empty,
                                         MontoBase = dp.EquivalenteAbonadoBase,
                                         MontoCambiario = dp.MontoAbonadoMoneda,
                                         LiquidacionLoteId = dp.LiquidacionLoteId,
                                         CodigoLote = dp.CodigoLote
                                     }).ToList();

                decimal totalPagadoRecibos = pagosDeCuenta.Sum(p => p.MontoBase);
                decimal montoPagadoEfectivo = Math.Max(ar.MontoPagadoBase, totalPagadoRecibos);
                decimal diff = montoTotalEfectivo - montoPagadoEfectivo;
                decimal saldoPendiente = diff <= 0.005m ? 0m : Math.Max(0m, diff);

                string estadoEfectivo = DeterminarEstadoEfectivo(saldoPendiente, montoPagadoEfectivo);

                if (!CumpleFiltroEstado(request.Estado, estadoEfectivo))
                {
                    continue;
                }

                var ultimoReciboId = recibos.FirstOrDefault(r => r.CuentaServicioId == ar.CuentaId)?.Id;
                var garantiasItems = garantiasPorAr.GetValueOrDefault(ar.ArId, new List<GarantiaItemDto>());
                var montoTotalGarantias = garantiasItems.Sum(g => g.ValorEstimado);

                result.Add(new PendingARDto
                {
                    Id = ar.ArId,
                    CuentaId = ar.CuentaId,
                    ReciboId = ultimoReciboId,
                    PacienteNombre = ar.PacienteNombre,
                    PacienteCedula = ar.PacienteCedula,
                    TipoIngreso = ar.TipoIngreso,
                    AreaClinicaId = ar.AreaClinicaId,
                    AreaClinicaNombre = ar.AreaClinicaNombre,
                    SubAreaClinica = ar.SubAreaClinica,
                    SeguroNombre = ar.SeguroNombre,
                    ConvenioId = ar.ConvenioId,
                    EsTasaFija = esTasaFija,
                    TasaFijaBs = tasaFija,
                    MontoTotal = montoTotalEfectivo,
                    MontoAbonado = Math.Min(montoTotalEfectivo, Math.Max(0m, montoPagadoEfectivo)),
                    SaldoPendiente = saldoPendiente,
                    MontoTotalBs = esTasaFija ? Math.Round(montoTotalEfectivo * tasaFija!.Value, 2) : null,
                    MontoAbonadoBs = esTasaFija ? Math.Round(montoPagadoEfectivo * tasaFija!.Value, 2) : null,
                    SaldoPendienteBs = esTasaFija ? Math.Round(saldoPendiente * tasaFija!.Value, 2) : null,
                    FechaEmision = ar.FechaEmision,
                    Estado = estadoEfectivo,
                    IsAudited = ar.IsAudited,
                    QuienAutorizo = ar.QuienAutorizo,
                    DoctorProcedimiento = ar.DoctorProcedimiento,
                    InformacionAdicional = ar.InformacionAdicional,
                    CompromisoGenerado = ar.CompromisoGenerado,
                    GarantiaGenerada = ar.GarantiaGenerada || garantiasItems.Count > 0,
                    DiasLiquidar = ar.DiasLiquidar,
                    Cuotas = ar.Cuotas,
                    FechaCompromiso = ar.FechaCompromiso,
                    FechaVencimiento = ar.FechaVencimiento,
                    DiasVencidos = CuentaPorCobrar.CalcularDiasVencidos(ar.FechaVencimiento, saldoPendiente, estadoEfectivo),
                    FechaNacimiento = ar.FechaNacimiento,
                    TelefonoContact = ar.TelefonoContact ?? string.Empty,
                    ResponsableNombre = ar.ResponsableNombre,
                    ResponsableCedula = ar.ResponsableCedula,
                    ResponsableParentesco = ar.ResponsableParentesco,
                    ResponsableTelefono = ar.ResponsableTelefono,
                    ResponsableDireccion = ar.ResponsableDireccion,
                    GarantiasItems = garantiasItems,
                    MontoTotalGarantias = montoTotalGarantias,
                    Conceptos = conceptosDeCuenta,
                    Pagos = pagosDeCuenta
                });
            }

            return result;
        }

        private static string DeterminarEstadoEfectivo(decimal saldoPendiente, decimal montoPagadoEfectivo)
        {
            if (saldoPendiente <= 0.005m)
            {
                return EstadoConstants.Cobrada;
            }

            if (montoPagadoEfectivo > 0)
            {
                return EstadoConstants.Parcial;
            }

            return EstadoConstants.Pendiente;
        }

        private static bool CumpleFiltroEstado(string? filtroEstado, string estadoEfectivo)
        {
            if (string.IsNullOrWhiteSpace(filtroEstado) ||
                string.Equals(filtroEstado, "Todas", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(filtroEstado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(filtroEstado, EstadoConstants.Pendiente, StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(estadoEfectivo, EstadoConstants.Pendiente, StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(estadoEfectivo, EstadoConstants.Parcial, StringComparison.OrdinalIgnoreCase);
            }

            if (string.Equals(filtroEstado, "Saldada", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(filtroEstado, EstadoConstants.Cobrada, StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(estadoEfectivo, EstadoConstants.Cobrada, StringComparison.OrdinalIgnoreCase);
            }

            return string.Equals(estadoEfectivo, filtroEstado, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal class RawARRecord
    {
        public Guid ArId { get; init; }
        public Guid CuentaId { get; init; }
        public string PacienteNombre { get; init; } = string.Empty;
        public string PacienteCedula { get; init; } = string.Empty;
        public string TipoIngreso { get; init; } = string.Empty;
        public Guid? AreaClinicaId { get; init; }
        public string? AreaClinicaNombre { get; init; }
        public string? SubAreaClinica { get; init; }
        public string SeguroNombre { get; init; } = string.Empty;
        public decimal MontoTotal { get; init; }
        public decimal MontoPagadoBase { get; init; }
        public DateTime FechaEmision { get; init; }
        public string Estado { get; init; } = string.Empty;
        public bool IsAudited { get; init; }
        public string? QuienAutorizo { get; init; }
        public string? DoctorProcedimiento { get; init; }
        public string? InformacionAdicional { get; init; }
        public bool CompromisoGenerado { get; init; }
        public bool GarantiaGenerada { get; init; }
        public int? DiasLiquidar { get; init; }
        public int? Cuotas { get; init; }
        public DateTime? FechaCompromiso { get; init; }
        public DateTime? FechaVencimiento { get; init; }
        public DateTime? FechaNacimiento { get; init; }
        public string? TelefonoContact { get; init; }
        public int? ConvenioId { get; init; }
        public Guid? ConvenioTasaFijaId { get; init; }
        public string? ResponsableNombre { get; init; }
        public string? ResponsableCedula { get; init; }
        public string? ResponsableParentesco { get; init; }
        public string? ResponsableTelefono { get; init; }
        public string? ResponsableDireccion { get; init; }
    }

    internal sealed class ConsolidatedARRecord : RawARRecord
    {
    }

    internal sealed class ConceptoResumen
    {
        public Guid CuentaServicioId { get; init; }
        public string Descripcion { get; init; } = string.Empty;
        public decimal MontoBase { get; init; }
        public bool MostrarEnCompromiso { get; init; }
        public Guid? AreaClinicaId { get; init; }
        public string? AreaOrigen { get; init; }
    }

    internal sealed class ReciboResumen
    {
        public Guid Id { get; init; }
        public Guid CuentaServicioId { get; init; }
        public DateTime FechaEmision { get; init; }
    }

    internal sealed class PagoResumen
    {
        public Guid ReciboFacturaId { get; init; }
        public string MetodoNombre { get; init; } = string.Empty;
        public string? ReferenciaBancaria { get; init; }
        public decimal EquivalenteAbonadoBase { get; init; }
        public decimal MontoAbonadoMoneda { get; init; }
        public DateTime FechaPago { get; init; }
        public Guid? LiquidacionLoteId { get; init; }
        public string? CodigoLote { get; init; }
    }
}
