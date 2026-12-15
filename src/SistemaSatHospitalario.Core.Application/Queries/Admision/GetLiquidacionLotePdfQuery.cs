using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetLiquidacionLotePdfQuery : IRequest<LiquidacionLotePdfDto?>
    {
        public Guid LiquidacionLoteId { get; set; }
    }

    public class GetLiquidacionLotePdfQueryHandler : IRequestHandler<GetLiquidacionLotePdfQuery, LiquidacionLotePdfDto?>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService? _userResolver;

        public GetLiquidacionLotePdfQueryHandler(
            IApplicationDbContext context,
            IUserResolverService? userResolver = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _userResolver = userResolver;
        }

        public async Task<LiquidacionLotePdfDto?> Handle(GetLiquidacionLotePdfQuery request, CancellationToken cancellationToken)
        {
            if (request.LiquidacionLoteId == Guid.Empty)
            {
                return null;
            }

            var lote = await _context.LiquidacionesLoteCxC
                .AsNoTracking()
                .Include(l => l.Instrumentos)
                .FirstOrDefaultAsync(l => l.Id == request.LiquidacionLoteId, cancellationToken);

            if (lote == null)
            {
                return null;
            }

            var detalles = await _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(d => d.LiquidacionLoteId == lote.Id)
                .Select(d => new
                {
                    d.ReciboFacturaId,
                    CuentaServicioId = d.ReciboFactura != null ? d.ReciboFactura.CuentaServicioId : Guid.Empty,
                    NumeroRecibo = d.ReciboFactura != null ? d.ReciboFactura.NumeroRecibo : string.Empty,
                    FechaRecibo = d.ReciboFactura != null ? d.ReciboFactura.FechaEmision : d.FechaPago,
                    d.EquivalenteAbonadoBase,
                    d.MontoAbonadoMoneda,
                    d.TasaCambioAplicada,
                    GrupoMoneda = d.MetodoPagoNav != null ? d.MetodoPagoNav.GrupoMoneda : 1
                })
                .ToListAsync(cancellationToken);

            var cuentaIds = detalles
                .Select(d => d.CuentaServicioId)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var arsRaw = cuentaIds.Count > 0
                ? await _context.CuentasPorCobrar
                    .AsNoTracking()
                    .Where(ar => cuentaIds.Contains(ar.CuentaServicioId))
                    .Select(ar => new
                    {
                        ar.CuentaServicioId,
                        ar.PacienteId,
                        ar.FechaCreacion,
                        ar.MontoTotalBase,
                        ar.MontoPagadoBase,
                        ar.Estado
                    })
                    .ToListAsync(cancellationToken)
                : new();

            var cuentasMeta = cuentaIds.Count > 0
                ? await _context.CuentasServicios
                    .AsNoTracking()
                    .Where(c => cuentaIds.Contains(c.Id))
                    .Select(c => new
                    {
                        c.Id,
                        c.PacienteId,
                        c.ConvenioId
                    })
                    .ToListAsync(cancellationToken)
                : new();

            var pacienteIds = arsRaw.Select(a => a.PacienteId)
                .Concat(cuentasMeta.Select(c => c.PacienteId))
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var pacientesMap = pacienteIds.Count > 0 && _context.PacientesAdmision != null
                ? await _context.PacientesAdmision
                    .AsNoTracking()
                    .Where(p => pacienteIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.NombreCorto, p.CedulaPasaporte })
                    .ToDictionaryAsync(p => p.Id, cancellationToken)
                : new();

            var convenioIds = cuentasMeta
                .Where(c => c.ConvenioId.HasValue)
                .Select(c => c.ConvenioId!.Value)
                .Distinct()
                .ToList();

            var conveniosMap = convenioIds.Count > 0 && _context.SegurosConvenios != null
                ? await _context.SegurosConvenios
                    .AsNoTracking()
                    .Where(s => convenioIds.Contains(s.Id))
                    .Select(s => new { s.Id, s.Nombre })
                    .ToDictionaryAsync(s => s.Id, s => s.Nombre, cancellationToken)
                : new();

            var cuentasMetaMap = cuentasMeta.ToDictionary(c => c.Id);

            var cuentasDict = arsRaw
                .GroupBy(c => c.CuentaServicioId)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var top = g.OrderByDescending(x => x.FechaCreacion).First();
                        cuentasMetaMap.TryGetValue(g.Key, out var cm);
                        var pacId = top.PacienteId != Guid.Empty ? top.PacienteId : (cm?.PacienteId ?? Guid.Empty);
                        pacientesMap.TryGetValue(pacId, out var pac);
                        string segNombre = "Particular";
                        if (cm?.ConvenioId != null && conveniosMap.TryGetValue(cm.ConvenioId.Value, out var sName))
                        {
                            segNombre = sName;
                        }
                        return new
                        {
                            top.CuentaServicioId,
                            top.FechaCreacion,
                            top.MontoTotalBase,
                            top.MontoPagadoBase,
                            top.Estado,
                            PacienteNombre = pac?.NombreCorto ?? "Paciente",
                            PacienteCedula = pac?.CedulaPasaporte ?? string.Empty,
                            SeguroNombre = segNombre
                        };
                    });

            var conceptosPorCuenta = new Dictionary<Guid, string>();
            if (cuentaIds.Count > 0 && _context.DetallesServicioCuenta != null)
            {
                var conceptos = await _context.DetallesServicioCuenta
                    .AsNoTracking()
                    .Where(dc => cuentaIds.Contains(dc.CuentaServicioId))
                    .Select(dc => new { dc.CuentaServicioId, dc.Descripcion })
                    .ToListAsync(cancellationToken);

                foreach (var grp in conceptos.GroupBy(c => c.CuentaServicioId))
                {
                    var nombres = grp
                        .Select(x => x.Descripcion)
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .Distinct()
                        .Take(2)
                        .ToList();

                    var resumen = string.Join(", ", nombres);
                    if (grp.Count() > 2)
                    {
                        resumen += $" (+{grp.Count() - 2})";
                    }
                    conceptosPorCuenta[grp.Key] = resumen;
                }
            }

            // Tasa de referencia del lote para proyectar en Bs. (Regla 21)
            decimal tasaPromedioLote = lote.MontoTotalAplicadoUSD > 0m && lote.MontoTotalAplicadoBs > 0m
                ? Math.Round(lote.MontoTotalAplicadoBs / lote.MontoTotalAplicadoUSD, 4, MidpointRounding.AwayFromZero)
                : 1m;

            var cuentasItems = new List<LiquidacionLoteCuentaPdfItem>();
            foreach (var grp in detalles.GroupBy(d => new { d.CuentaServicioId, d.NumeroRecibo }))
            {
                cuentasDict.TryGetValue(grp.Key.CuentaServicioId, out var cInfo);
                conceptosPorCuenta.TryGetValue(grp.Key.CuentaServicioId, out var concepto);

                decimal aplicadoUsd = Math.Round(grp.Sum(x => x.EquivalenteAbonadoBase), 2, MidpointRounding.AwayFromZero);
                decimal tasaCuenta = grp
                    .Where(x => x.TasaCambioAplicada > 1m)
                    .Select(x => x.TasaCambioAplicada)
                    .FirstOrDefault();
                if (tasaCuenta <= 1m)
                {
                    tasaCuenta = tasaPromedioLote;
                }

                decimal aplicadoBs = Math.Round(
                    grp.Sum(x => x.GrupoMoneda == 2
                        ? x.MontoAbonadoMoneda
                        : Math.Round(x.EquivalenteAbonadoBase * tasaCuenta, 2, MidpointRounding.AwayFromZero)),
                    2,
                    MidpointRounding.AwayFromZero);

                decimal saldoUsd = cInfo != null
                    ? Math.Max(0m, cInfo.MontoTotalBase - cInfo.MontoPagadoBase)
                    : 0m;
                if (saldoUsd <= 0.005m) saldoUsd = 0m;

                decimal saldoBs = Math.Round(saldoUsd * tasaCuenta, 2, MidpointRounding.AwayFromZero);
                string estadoFinal = cInfo?.Estado ?? (saldoUsd <= 0.005m ? EstadoConstants.Cobrada : EstadoConstants.Parcial);

                cuentasItems.Add(new LiquidacionLoteCuentaPdfItem
                {
                    NumeroRecibo = !string.IsNullOrWhiteSpace(grp.Key.NumeroRecibo) ? grp.Key.NumeroRecibo : "S/N",
                    FechaEmision = cInfo?.FechaCreacion ?? grp.Min(x => x.FechaRecibo),
                    PacienteNombre = cInfo?.PacienteNombre ?? lote.NombrePagador,
                    PacienteCedula = cInfo?.PacienteCedula ?? lote.IdentificacionPagador,
                    SeguroNombre = cInfo?.SeguroNombre ?? "Particular",
                    ConceptoResumen = !string.IsNullOrWhiteSpace(concepto) ? concepto : "Servicios Clínicos",
                    TasaAplicadaBs = tasaCuenta,
                    MontoAplicadoUSD = aplicadoUsd,
                    MontoAplicadoBs = aplicadoBs,
                    SaldoRestanteBs = saldoBs,
                    EstadoFinal = estadoFinal
                });
            }

            var instrumentosItems = lote.Instrumentos
                .Select(i => new LiquidacionLoteInstrumentoPdfItem
                {
                    MetodoPagoNombre = i.MetodoPagoNombre,
                    ReferenciaBancaria = i.ReferenciaBancaria,
                    GrupoMoneda = i.GrupoMoneda,
                    TasaCambioAplicada = i.TasaCambioAplicada > 1m ? i.TasaCambioAplicada : tasaPromedioLote,
                    MontoBs = i.GrupoMoneda == 2
                        ? Math.Round(i.MontoOriginal, 2, MidpointRounding.AwayFromZero)
                        : Math.Round(i.EquivalenteUSD * (i.TasaCambioAplicada > 1m ? i.TasaCambioAplicada : tasaPromedioLote), 2, MidpointRounding.AwayFromZero)
                })
                .ToList();

            string? logoBase64 = null;
            if (_context.ConfiguracionGeneral != null)
            {
                logoBase64 = await _context.ConfiguracionGeneral
                    .AsNoTracking()
                    .Select(c => c.LogoBase64)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            string? usuarioOperador = null;
            if (lote.UsuarioId.HasValue && _userResolver != null)
            {
                try
                {
                    var map = await _userResolver.GetDisplayNameMapAsync(new[] { lote.UsuarioId.Value }, cancellationToken);
                    map.TryGetValue(lote.UsuarioId.Value, out usuarioOperador);
                }
                catch
                {
                    // Opcional
                }
            }

            return new LiquidacionLotePdfDto
            {
                LiquidacionLoteId = lote.Id,
                CodigoLote = lote.CodigoLote,
                FechaLiquidacion = lote.FechaLiquidacion,
                TipoAgrupacion = lote.TipoAgrupacion,
                NombrePagador = lote.NombrePagador,
                IdentificacionPagador = lote.IdentificacionPagador,
                EsTasaFija = lote.EsTasaFija,
                MontoTotalAplicadoUSD = lote.MontoTotalAplicadoUSD,
                MontoTotalAplicadoBs = lote.MontoTotalAplicadoBs,
                CantidadCuentas = lote.CantidadCuentas,
                ReferenciaPrincipal = lote.ReferenciaPrincipal,
                Observaciones = lote.Observaciones,
                Anulado = lote.Anulado,
                MotivoAnulacion = lote.MotivoAnulacion,
                UsuarioOperador = usuarioOperador,
                LogoBase64 = logoBase64,
                Cuentas = cuentasItems.OrderBy(c => c.FechaEmision).ToList(),
                Instrumentos = instrumentosItems
            };
        }
    }
}
