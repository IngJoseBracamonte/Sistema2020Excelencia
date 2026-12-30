using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetTableroAdminCajaQuery : IRequest<TableroAdminCajaDto>
    {
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public Guid? UsuarioId { get; set; }
        public Guid? SedeId { get; set; }
        public int? EstadoId { get; set; }
    }

    public class TableroAdminCajaDto
    {
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public decimal EfectivoFisicoUsd { get; set; }
        public decimal EfectivoFisicoBs { get; set; }
        public decimal BancosUsd { get; set; }
        public decimal BancosBs { get; set; }
        public decimal BancosBsEquivalenteUsd { get; set; }
        public decimal TotalNetoUsd { get; set; }
        public decimal FacturadoCreditoCxCUsd { get; set; }
        public int PagosAnuladosCount { get; set; }
        public int RecibosSinTurnoCount { get; set; }
        public int CierresPendientesConsolidarCount { get; set; }
        public int CierresConsolidadosCount { get; set; }
        public List<TableroCajaTurnoDto> Turnos { get; set; } = new();
    }

    public class TableroCajaTurnoDto
    {
        public Guid CajaId { get; set; }
        public Guid? UsuarioId { get; set; }
        public string Usuario { get; set; } = "Sistema";
        public Guid? SedeId { get; set; }
        public DateTime FechaOperativa { get; set; }
        public DateTime FechaApertura { get; set; }
        public DateTime? FechaCierre { get; set; }
        public int EstadoId { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int CantidadRecibos { get; set; }
        public decimal TotalDeclaradoBaseUsd { get; set; }
        public decimal TotalEsperadoBaseUsd { get; set; }
        public decimal DiferenciaBaseUsd { get; set; }
    }

    public class GetTableroAdminCajaQueryHandler : IRequestHandler<GetTableroAdminCajaQuery, TableroAdminCajaDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService _userResolver;

        public GetTableroAdminCajaQueryHandler(IApplicationDbContext context, IUserResolverService userResolver)
        {
            _context = context;
            _userResolver = userResolver;
        }

        public async Task<TableroAdminCajaDto> Handle(GetTableroAdminCajaQuery request, CancellationToken cancellationToken)
        {
            if (request.Hasta.Date < request.Desde.Date)
                throw new InvalidOperationException("El rango de fechas del tablero es inválido.");

            // Las fechas recibidas por el tablero representan días calendario de Venezuela (UTC-4).
            // El límite superior es exclusivo para incluir las 24 horas del día seleccionado.
            var desdeUtc = DateTime.SpecifyKind(request.Desde.Date, DateTimeKind.Utc).AddHours(4);
            var hastaUtc = DateTime.SpecifyKind(request.Hasta.Date.AddDays(1), DateTimeKind.Utc).AddHours(4);

            var catalogo = await _context.CatalogoMetodosPago.AsNoTracking()
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);
            var metodoMap = catalogo.ToDictionary(m => m.Id);

            // Incluye turnos abiertos/vencidos activos y turnos cerrados cuya FechaOperativa, FechaCierre o FechaConsolidacion
            // pertenezca al rango consultado (evita que una guardia nocturna desaparezca al confirmar su cierre en la mañana).
            var cajasQuery = _context.CajasDiarias.AsNoTracking()
                .Include(c => c.DeclaracionesPorMetodo)
                .Where(c =>
                    (((c.FechaOperativa >= request.Desde.Date && c.FechaOperativa <= request.Hasta.Date)
                      || (c.FechaCierre.HasValue && c.FechaCierre.Value >= desdeUtc && c.FechaCierre.Value < hastaUtc)
                      || (c.FechaConsolidacion.HasValue && c.FechaConsolidacion.Value >= desdeUtc && c.FechaConsolidacion.Value < hastaUtc))
                     && (c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId || c.EstadoId == EstadoCajaConstants.CerradaId))
                    || c.EstadoId == EstadoCajaConstants.AbiertaId
                    || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId);

            if (request.UsuarioId.HasValue)
                cajasQuery = cajasQuery.Where(c => c.UsuarioIdentityId == request.UsuarioId.Value);
            if (request.SedeId.HasValue)
                cajasQuery = cajasQuery.Where(c => c.SedeId == request.SedeId.Value);
            if (request.EstadoId.HasValue)
                cajasQuery = cajasQuery.Where(c => c.EstadoId == request.EstadoId.Value);

            var cajas = await cajasQuery.OrderByDescending(c => c.FechaApertura).ToListAsync(cancellationToken);
            var userIds = cajas.Where(c => c.UsuarioIdentityId.HasValue).Select(c => c.UsuarioIdentityId!.Value).Distinct().ToList();
            var nombres = await _userResolver.GetDisplayNameMapAsync(userIds, cancellationToken);
            var cajasIds = cajas.Select(c => c.Id).ToList();

            var recibosCajas = cajasIds.Count == 0
                ? new List<ReciboFactura>()
                : await _context.RecibosFactura.AsNoTracking()
                    .Include(r => r.DetallesPago)
                    .Where(r => r.CajaDiariaId.HasValue
                             && cajasIds.Contains(r.CajaDiariaId.Value)
                             && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .ToListAsync(cancellationToken);

            var recibosAgrupadosPorCaja = recibosCajas
                .GroupBy(r => r.CajaDiariaId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            decimal efectivoUsd = 0m, efectivoBs = 0m, bancosUsd = 0m, bancosBs = 0m, bancosBsUsd = 0m, totalNetoUsd = 0m;
            var cajasContabilizadasIds = new HashSet<Guid>();
            var esperadoVivoPorCaja = new Dictionary<Guid, decimal>();

            foreach (var caja in cajas)
            {
                bool estaCerrada = caja.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId
                                || caja.EstadoId == EstadoCajaConstants.CerradaId;

                if (estaCerrada && caja.DeclaracionesPorMetodo.Count > 0)
                {
                    cajasContabilizadasIds.Add(caja.Id);
                    efectivoUsd += caja.MontoInicialDivisa;
                    efectivoBs += caja.MontoInicialBs;

                    foreach (var decl in caja.DeclaracionesPorMetodo)
                    {
                        var netoOriginal = decl.MontoIngresado - decl.MontoVueltos;
                        var netoBaseUsd = decl.MontoDeclaradoBaseUsd;
                        totalNetoUsd += netoBaseUsd;

                        if (decl.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico)
                        {
                            if (string.Equals(decl.MonedaCodigo, "USD", StringComparison.OrdinalIgnoreCase))
                                efectivoUsd += netoOriginal;
                            else if (string.Equals(decl.MonedaCodigo, "VES", StringComparison.OrdinalIgnoreCase))
                                efectivoBs += netoOriginal;
                        }
                        else if (decl.CategoriaBolsillo == CajaBolsillosCalculator.BancoVes)
                        {
                            bancosBs += netoOriginal;
                            bancosBsUsd += netoBaseUsd;
                        }
                        else
                        {
                            bancosUsd += netoBaseUsd;
                        }
                    }
                }
                else if (!estaCerrada)
                {
                    cajasContabilizadasIds.Add(caja.Id);
                    efectivoUsd += caja.MontoInicialDivisa;
                    efectivoBs += caja.MontoInicialBs;

                    var recibosTurno = recibosAgrupadosPorCaja.TryGetValue(caja.Id, out var lista)
                        ? lista
                        : new List<ReciboFactura>();
                    var pagosTurno = recibosTurno.SelectMany(r => r.DetallesPago).ToList();
                    var calculados = CajaBolsillosCalculator.Calcular(catalogo, pagosTurno, recibosTurno);
                    esperadoVivoPorCaja[caja.Id] = Math.Round(calculados.Sum(m => m.EsperadoNetoBaseUsd), 2);

                    foreach (var calc in calculados)
                    {
                        totalNetoUsd += calc.EsperadoNetoBaseUsd;
                        if (calc.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico)
                        {
                            if (calc.MonedaCodigo == "USD") efectivoUsd += calc.EsperadoNetoOriginal;
                            else if (calc.MonedaCodigo == "VES") efectivoBs += calc.EsperadoNetoOriginal;
                        }
                        else if (calc.CategoriaBolsillo == CajaBolsillosCalculator.BancoVes)
                        {
                            bancosBs += calc.EsperadoNetoOriginal;
                            bancosBsUsd += calc.EsperadoNetoBaseUsd;
                        }
                        else
                        {
                            bancosUsd += calc.EsperadoNetoBaseUsd;
                        }
                    }
                }
            }

            // Respaldo para cobros sin turno asignado o cierres históricos previos al desglose por declaraciones,
            // únicamente cuando no se filtra por usuario, sede o estado específico de turno.
            if (!request.UsuarioId.HasValue && !request.SedeId.HasValue && !request.EstadoId.HasValue)
            {
                var pagosResiduales = await _context.DetallesPago
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Include(p => p.ReciboFactura)
                    .Include(p => p.MetodoPagoNav)
                    .Where(p => p.FechaPago >= desdeUtc && p.FechaPago < hastaUtc && !p.Anulado)
                    .ToListAsync(cancellationToken);

                foreach (var pago in pagosResiduales)
                {
                    if (pago.ReciboFactura != null)
                    {
                        if (pago.ReciboFactura.EstadoFiscalId == EstadoFiscalConstants.AnuladaId)
                            continue;
                        if (pago.ReciboFactura.CajaDiariaId.HasValue && cajasContabilizadasIds.Contains(pago.ReciboFactura.CajaDiariaId.Value))
                            continue;
                    }

                    CatalogoMetodoPago? metodo = null;
                    if (pago.MetodoPagoId.HasValue)
                        metodoMap.TryGetValue(pago.MetodoPagoId.Value, out metodo);
                    metodo ??= pago.MetodoPagoNav;
                    if (metodo == null)
                        continue;

                    var bolsillo = CajaBolsillosCalculator.ClasificarBolsillo(metodo);
                    var codigo = CajaBolsillosCalculator.ObtenerMonedaCodigo(metodo);
                    var signo = metodo.EsVuelto ? -1m : 1m;
                    var eq = Math.Abs(pago.EquivalenteAbonadoBase) * signo;
                    var original = Math.Abs(pago.MontoAbonadoMoneda) * signo;

                    totalNetoUsd += eq;
                    if (bolsillo == CajaBolsillosCalculator.EfectivoFisico)
                    {
                        if (codigo == "USD") efectivoUsd += original;
                        else if (codigo == "VES") efectivoBs += original;
                    }
                    else if (bolsillo == CajaBolsillosCalculator.BancoVes)
                    {
                        bancosBs += original;
                        bancosBsUsd += eq;
                    }
                    else
                    {
                        bancosUsd += eq;
                    }
                }
            }

            var pagosAnulados = await _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.Anulado && p.FechaAnulacion >= desdeUtc && p.FechaAnulacion < hastaUtc)
                .CountAsync(cancellationToken);

            var recibosSinTurno = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => !r.CajaDiariaId.HasValue && r.FechaEmision >= desdeUtc && r.FechaEmision < hastaUtc
                         && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .CountAsync(cancellationToken);

            var creditoCxc = await _context.CuentasPorCobrar
                .AsNoTracking()
                .Where(c => c.FechaCreacion >= desdeUtc && c.FechaCreacion < hastaUtc
                         && c.Estado != EstadoConstants.Cobrada
                         && c.Estado != EstadoConstants.Anulada
                         && c.MontoPagadoBase <= 0.005m
                         && (c.MontoTotalBase - c.MontoPagadoBase) > 0.005m)
                .SumAsync(c => (decimal?)(c.MontoTotalBase - c.MontoPagadoBase), cancellationToken) ?? 0m;

            return new TableroAdminCajaDto
            {
                Desde = request.Desde.Date,
                Hasta = request.Hasta.Date,
                EfectivoFisicoUsd = Math.Round(efectivoUsd, 2),
                EfectivoFisicoBs = Math.Round(efectivoBs, 2),
                BancosUsd = Math.Round(bancosUsd, 2),
                BancosBs = Math.Round(bancosBs, 2),
                BancosBsEquivalenteUsd = Math.Round(bancosBsUsd, 2),
                TotalNetoUsd = Math.Round(totalNetoUsd, 2),
                FacturadoCreditoCxCUsd = creditoCxc,
                PagosAnuladosCount = pagosAnulados,
                RecibosSinTurnoCount = recibosSinTurno,
                CierresPendientesConsolidarCount = cajas.Count(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId),
                CierresConsolidadosCount = cajas.Count(c => c.EstadoId == EstadoCajaConstants.CerradaId),
                Turnos = cajas.Select(c =>
                {
                    bool tieneEsperadoVivo = esperadoVivoPorCaja.TryGetValue(c.Id, out var esperadoVivo);
                    var esperadoUsd = tieneEsperadoVivo ? esperadoVivo : c.TotalEsperadoBaseUsd;
                    var declaradoUsd = tieneEsperadoVivo ? 0m : c.TotalDeclaradoBaseUsd;
                    var diferenciaUsd = tieneEsperadoVivo ? 0m : c.DiferenciaBaseUsd;

                    return new TableroCajaTurnoDto
                    {
                        CajaId = c.Id,
                        UsuarioId = c.UsuarioIdentityId,
                        Usuario = c.UsuarioIdentityId.HasValue && nombres.TryGetValue(c.UsuarioIdentityId.Value, out var nombre) ? nombre : "Sistema",
                        SedeId = c.SedeId,
                        FechaOperativa = c.FechaOperativa,
                        FechaApertura = c.FechaApertura,
                        FechaCierre = c.FechaCierre,
                        EstadoId = c.EstadoId,
                        Estado = EstadoCajaConstants.ToLegacyString(c.EstadoId),
                        CantidadRecibos = recibosAgrupadosPorCaja.TryGetValue(c.Id, out var lista) ? lista.Count : 0,
                        TotalDeclaradoBaseUsd = declaradoUsd,
                        TotalEsperadoBaseUsd = esperadoUsd,
                        DiferenciaBaseUsd = diferenciaUsd
                    };
                }).ToList()
            };
        }
    }
}