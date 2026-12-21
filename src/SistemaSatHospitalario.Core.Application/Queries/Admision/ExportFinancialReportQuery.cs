using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class ExportFinancialReportQuery : IRequest<byte[]>
    {
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool IsAuditMode { get; set; }
        public string? TipoCartera { get; set; } // TODOS, PARTICULAR, SEGURO
        public bool? SoloCompromiso { get; set; }
        public bool? SoloGarantia { get; set; }
        public string? Estado { get; set; }
        public string? SearchTerm { get; set; }
        public bool? SoloTasaFija { get; set; }
    }

    public class ExportFinancialReportQueryHandler : IRequestHandler<ExportFinancialReportQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IIdentityService? _identityService;

        public ExportFinancialReportQueryHandler(
            IApplicationDbContext context,
            IExcelService excelService,
            IIdentityService? identityService = null)
        {
            _context = context;
            _excelService = excelService;
            _identityService = identityService;
        }

        public async Task<byte[]> Handle(ExportFinancialReportQuery request, CancellationToken cancellationToken)
        {
            var userMap = request.IsAuditMode && _identityService != null
                ? (await _identityService.GetUsersAsync())
                    .GroupBy(u => u.Id)
                    .ToDictionary(
                        g => g.Key,
                        g => !string.IsNullOrWhiteSpace(g.First().FullName) ? g.First().FullName : g.First().Username)
                : new Dictionary<Guid, string>();

            var query = _context.ResponsablesIngreso != null
                ? from ar in _context.CuentasPorCobrar.AsNoTracking()
                  join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                  join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                  join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                  from conv in convJoin.DefaultIfEmpty()
                  join resp in _context.ResponsablesIngreso.AsNoTracking() on cta.Id equals resp.CuentaServicioId into respJoin
                  from resp in respJoin.DefaultIfEmpty()
                  where cta.EstadoId != EstadoCuentaConstants.AnuladaId
                  select new RawFinancialARRow
                  {
                      ArId = ar.Id,
                      FechaCreacion = ar.FechaCreacion,
                      MontoTotalBase = ar.MontoTotalBase,
                      MontoPagadoBase = ar.MontoPagadoBase,
                      Estado = ar.Estado,
                      IsAudited = ar.IsAudited || cta.ConvenioId == null,
                      UsuarioAuditoriaId = ar.UsuarioAuditoriaId,
                      FechaAuditoria = ar.FechaAuditoria,
                      CompromisoGenerado = ar.CompromisoGenerado,
                      GarantiaGenerada = ar.GarantiaGenerada,
                      DiasLiquidar = ar.DiasLiquidar,
                      FechaCompromiso = ar.FechaCompromiso,
                      FechaVencimiento = ar.FechaVencimiento,
                      InformacionAdicional = ar.InformacionAdicional,
                      ConvenioId = cta.ConvenioId,
                      ConvenioTasaFijaId = ar.ConvenioTasaFijaId,
                      ConvenioNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                      PacienteNombre = pac.NombreCorto,
                      PacienteCedula = pac.CedulaPasaporte,
                      ResponsableNombre = resp != null ? resp.NombresApellidos : null,
                      ResponsableCedula = resp != null ? resp.CedulaPasaporte : null,
                      CuentaId = ar.CuentaServicioId
                  }
                : from ar in _context.CuentasPorCobrar.AsNoTracking()
                  join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                  join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                  join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                  from conv in convJoin.DefaultIfEmpty()
                  where cta.EstadoId != EstadoCuentaConstants.AnuladaId
                  select new RawFinancialARRow
                  {
                      ArId = ar.Id,
                      FechaCreacion = ar.FechaCreacion,
                      MontoTotalBase = ar.MontoTotalBase,
                      MontoPagadoBase = ar.MontoPagadoBase,
                      Estado = ar.Estado,
                      IsAudited = ar.IsAudited || cta.ConvenioId == null,
                      UsuarioAuditoriaId = ar.UsuarioAuditoriaId,
                      FechaAuditoria = ar.FechaAuditoria,
                      CompromisoGenerado = ar.CompromisoGenerado,
                      GarantiaGenerada = ar.GarantiaGenerada,
                      DiasLiquidar = ar.DiasLiquidar,
                      FechaCompromiso = ar.FechaCompromiso,
                      FechaVencimiento = ar.FechaVencimiento,
                      InformacionAdicional = ar.InformacionAdicional,
                      ConvenioId = cta.ConvenioId,
                      ConvenioTasaFijaId = ar.ConvenioTasaFijaId,
                      ConvenioNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                      PacienteNombre = pac.NombreCorto,
                      PacienteCedula = pac.CedulaPasaporte,
                      ResponsableNombre = null,
                      ResponsableCedula = null,
                      CuentaId = ar.CuentaServicioId
                  };

            if (request.StartDate.HasValue)
            {
                var start = request.StartDate.Value.Date;
                query = query.Where(x => x.FechaCreacion >= start);
            }

            if (request.EndDate.HasValue)
            {
                var endExclusive = request.EndDate.Value.Date.AddDays(1);
                query = query.Where(x => x.FechaCreacion < endExclusive);
            }

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                var term = request.SearchTerm.Trim();
                query = query.Where(x =>
                    x.PacienteNombre.Contains(term) ||
                    x.PacienteCedula.Contains(term) ||
                    (x.ResponsableCedula != null && x.ResponsableCedula.Contains(term)) ||
                    (x.ResponsableNombre != null && x.ResponsableNombre.Contains(term)));
            }

            if (string.Equals(request.TipoCartera, "PARTICULAR", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId == null);
            }
            else if (string.Equals(request.TipoCartera, "SEGURO", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId != null);
            }

            if (request.SoloCompromiso == true)
            {
                query = query.Where(x => x.CompromisoGenerado);
            }

            var rawData = await query.OrderByDescending(x => x.FechaCreacion).ToListAsync(cancellationToken);

            var deduplicated = rawData
                .GroupBy(x => x.CuentaId)
                .Select(g =>
                {
                    var ordenados = g.OrderByDescending(x => x.FechaCreacion).ToList();
                    var primary = ordenados.First();
                    return new DeduplicatedFinancialARRow
                    {
                        ArId = primary.ArId,
                        AllArIds = g.Select(x => x.ArId).ToList(),
                        FechaCreacion = primary.FechaCreacion,
                        MontoTotalBase = primary.MontoTotalBase,
                        MontoPagadoBase = g.Max(x => x.MontoPagadoBase),
                        Estado = primary.Estado,
                        IsAudited = g.Any(x => x.IsAudited),
                        UsuarioAuditoriaId = primary.UsuarioAuditoriaId,
                        FechaAuditoria = primary.FechaAuditoria,
                        CompromisoGenerado = g.Any(x => x.CompromisoGenerado),
                        GarantiaGenerada = g.Any(x => x.GarantiaGenerada),
                        DiasLiquidar = ordenados.Select(x => x.DiasLiquidar).FirstOrDefault(v => v.HasValue),
                        FechaCompromiso = ordenados.Select(x => x.FechaCompromiso).FirstOrDefault(v => v.HasValue),
                        FechaVencimiento = ordenados.Select(x => x.FechaVencimiento).FirstOrDefault(v => v.HasValue),
                        InformacionAdicional = ordenados.Select(x => x.InformacionAdicional).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)),
                        ConvenioId = primary.ConvenioId,
                        ConvenioTasaFijaId = ordenados.Select(x => x.ConvenioTasaFijaId).FirstOrDefault(v => v.HasValue),
                        ConvenioNombre = primary.ConvenioNombre,
                        PacienteNombre = primary.PacienteNombre,
                        PacienteCedula = primary.PacienteCedula,
                        CuentaId = g.Key
                    };
                })
                .OrderByDescending(x => x.FechaCreacion)
                .ToList();

            if (request.SoloGarantia == true && deduplicated.Count > 0)
            {
                HashSet<Guid> garantiaArIds = new();
                if (_context.GarantiasItems != null)
                {
                    var candidateArIds = deduplicated.SelectMany(x => x.AllArIds).Distinct().ToList();
                    if (candidateArIds.Count > 0)
                    {
                        var foundIds = await _context.GarantiasItems
                            .AsNoTracking()
                            .Where(g => candidateArIds.Contains(g.CuentaPorCobrarId))
                            .Select(g => g.CuentaPorCobrarId)
                            .Distinct()
                            .ToListAsync(cancellationToken);
                        garantiaArIds = new HashSet<Guid>(foundIds);
                    }
                }

                deduplicated = deduplicated
                    .Where(x => x.GarantiaGenerada || x.AllArIds.Any(id => garantiaArIds.Contains(id)))
                    .ToList();
            }

            var tasaFijaIds = deduplicated
                .Where(x => x.ConvenioTasaFijaId.HasValue)
                .Select(x => x.ConvenioTasaFijaId!.Value)
                .Distinct()
                .ToList();

            var tasasFijasMap = _context.ConveniosTasasFijas != null && tasaFijaIds.Count > 0
                ? await _context.ConveniosTasasFijas
                    .AsNoTracking()
                    .Where(t => tasaFijaIds.Contains(t.Id))
                    .ToDictionaryAsync(t => t.Id, t => t.TasaFijaBs, cancellationToken)
                : new Dictionary<Guid, decimal>();

            if (request.SoloTasaFija.HasValue)
            {
                deduplicated = deduplicated
                    .Where(x =>
                    {
                        bool tieneTasaFija = x.ConvenioTasaFijaId.HasValue && tasasFijasMap.TryGetValue(x.ConvenioTasaFijaId.Value, out var tf) && tf > 0;
                        return request.SoloTasaFija.Value == tieneTasaFija;
                    })
                    .ToList();
            }

            var accountIds = deduplicated.Select(x => x.CuentaId).Distinct().ToList();

            var payments = accountIds.Count > 0 && _context.DetallesPago != null
                ? await _context.DetallesPago
                    .AsNoTracking()
                    .Where(dp => accountIds.Contains(dp.ReciboFactura.CuentaServicioId)
                              && dp.ReciboFactura.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .Select(dp => new PagoFinancialRow
                    {
                        CuentaId = dp.ReciboFactura.CuentaServicioId,
                        Metodo = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.Nombre : "Pago",
                        Referencia = dp.ReferenciaBancaria,
                        MontoBase = dp.EquivalenteAbonadoBase,
                        MontoAbonadoMoneda = dp.MontoAbonadoMoneda,
                        GrupoMoneda = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.GrupoMoneda : 1,
                        FechaPago = dp.FechaPago,
                        ReciboFechaEmision = dp.ReciboFactura.FechaEmision,
                        CodigoLote = dp.LiquidacionLote != null ? dp.LiquidacionLote.CodigoLote : null
                    })
                    .ToListAsync(cancellationToken)
                : new List<PagoFinancialRow>();

            var paymentsByAccount = payments
                .GroupBy(p => p.CuentaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var reportData = new List<FinancialReportItemDto>();

            foreach (var x in deduplicated)
            {
                decimal? tasaFija = x.ConvenioTasaFijaId.HasValue && tasasFijasMap.TryGetValue(x.ConvenioTasaFijaId.Value, out var tfVal) && tfVal > 0
                    ? tfVal
                    : null;

                var accountPayments = paymentsByAccount.GetValueOrDefault(x.CuentaId, new List<PagoFinancialRow>());
                var pagosDto = accountPayments
                    .Select(p => new FinancialReportPaymentDto
                    {
                        Metodo = p.Metodo,
                        Referencia = string.IsNullOrWhiteSpace(p.CodigoLote)
                            ? (p.Referencia ?? string.Empty)
                            : $"{(string.IsNullOrWhiteSpace(p.Referencia) ? "S/R" : p.Referencia)} [LOTE {p.CodigoLote}]",
                        MontoBase = p.MontoBase,
                        MontoBs = tasaFija.HasValue
                            ? (p.GrupoMoneda == 2 && p.MontoAbonadoMoneda > 0 ? p.MontoAbonadoMoneda : Math.Round(p.MontoBase * tasaFija.Value, 2))
                            : null,
                        FechaPago = p.FechaPago != default ? p.FechaPago : p.ReciboFechaEmision
                    })
                    .OrderBy(p => p.FechaPago)
                    .ToList();

                decimal totalPagadoRecibos = pagosDto.Sum(p => p.MontoBase);
                decimal montoPagado = Math.Max(x.MontoPagadoBase, totalPagadoRecibos);
                decimal diff = x.MontoTotalBase - montoPagado;
                decimal saldo = diff <= 0.005m ? 0m : Math.Max(0m, diff);
                string estadoEfectivo = DeterminarEstadoEfectivo(saldo, montoPagado);

                if (!CumpleFiltroEstado(request.Estado, estadoEfectivo))
                {
                    continue;
                }

                string auditor = "N/A";
                if (x.UsuarioAuditoriaId.HasValue && userMap.TryGetValue(x.UsuarioAuditoriaId.Value, out var name))
                {
                    auditor = name;
                }

                reportData.Add(new FinancialReportItemDto
                {
                    FechaEmision = x.FechaCreacion,
                    PacienteNombre = x.PacienteNombre,
                    PacienteCedula = x.PacienteCedula,
                    TipoCartera = x.ConvenioId.HasValue ? "Seguro" : "Particular",
                    ConvenioNombre = x.ConvenioNombre,
                    MontoTotal = x.MontoTotalBase,
                    MontoAbonado = montoPagado,
                    SaldoPendiente = saldo,
                    TasaFijaBs = tasaFija,
                    MontoTotalBs = tasaFija.HasValue ? Math.Round(x.MontoTotalBase * tasaFija.Value, 2) : null,
                    MontoAbonadoBs = tasaFija.HasValue ? Math.Round(montoPagado * tasaFija.Value, 2) : null,
                    SaldoPendienteBs = tasaFija.HasValue ? Math.Round(saldo * tasaFija.Value, 2) : null,
                    Estado = estadoEfectivo,
                    DiasLiquidar = x.DiasLiquidar,
                    FechaCompromiso = x.FechaCompromiso,
                    FechaVencimiento = x.FechaVencimiento,
                    DiasVencidos = CuentaPorCobrar.CalcularDiasVencidos(x.FechaVencimiento, saldo, estadoEfectivo),
                    InformacionAdicional = x.InformacionAdicional,
                    IsAudited = x.IsAudited,
                    UsuarioIngreso = "SISTEMA",
                    FechaCreacion = x.FechaCreacion,
                    UsuarioAuditoria = auditor,
                    FechaAuditoria = x.FechaAuditoria,
                    Pagos = pagosDto
                });
            }

            return request.SoloTasaFija == true
                ? _excelService.GenerateFixedRateFinancialReport(reportData, request.IsAuditMode)
                : _excelService.GenerateFinancialReport(reportData, request.IsAuditMode);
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

        private class RawFinancialARRow
        {
            public Guid ArId { get; init; }
            public DateTime FechaCreacion { get; init; }
            public decimal MontoTotalBase { get; init; }
            public decimal MontoPagadoBase { get; init; }
            public string Estado { get; init; } = string.Empty;
            public bool IsAudited { get; init; }
            public Guid? UsuarioAuditoriaId { get; init; }
            public DateTime? FechaAuditoria { get; init; }
            public bool CompromisoGenerado { get; init; }
            public bool GarantiaGenerada { get; init; }
            public int? DiasLiquidar { get; init; }
            public DateTime? FechaCompromiso { get; init; }
            public DateTime? FechaVencimiento { get; init; }
            public string? InformacionAdicional { get; init; }
            public int? ConvenioId { get; init; }
            public Guid? ConvenioTasaFijaId { get; init; }
            public string ConvenioNombre { get; init; } = string.Empty;
            public string PacienteNombre { get; init; } = string.Empty;
            public string PacienteCedula { get; init; } = string.Empty;
            public string? ResponsableNombre { get; init; }
            public string? ResponsableCedula { get; init; }
            public Guid CuentaId { get; init; }
        }

        private sealed class DeduplicatedFinancialARRow : RawFinancialARRow
        {
            public List<Guid> AllArIds { get; init; } = new();
        }

        private sealed class PagoFinancialRow
        {
            public Guid CuentaId { get; init; }
            public string Metodo { get; init; } = string.Empty;
            public string? Referencia { get; init; }
            public decimal MontoBase { get; init; }
            public decimal MontoAbonadoMoneda { get; init; }
            public int GrupoMoneda { get; init; }
            public DateTime FechaPago { get; init; }
            public DateTime ReciboFechaEmision { get; init; }
            public string? CodigoLote { get; init; }
        }
    }
}
