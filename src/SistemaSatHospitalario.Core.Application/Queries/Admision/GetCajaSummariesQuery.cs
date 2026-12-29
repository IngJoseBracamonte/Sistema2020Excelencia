using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetCajaSummariesQuery : IRequest<CajaSummaryDto>
    {
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public string? UsuarioId { get; set; }
    }

    public class CajaSummaryDto
    {
        public decimal GranTotalDivisa { get; set; }
        public decimal GranTotalBs { get; set; }
        public List<CajaDetailDto> Cierres { get; set; } = new();
        public int CajasActivas { get; set; }
        public int CajasVencidasPendientesArqueo { get; set; }
        public int CierresPendientes { get; set; }
        public int CierresRealizados { get; set; }
        public decimal TotalRecaudado { get; set; }
        public decimal TotalEsperado { get; set; }
        public decimal DiferenciaNeta { get; set; }
        public decimal EfectivoEnBoveda { get; set; }
    }

    public class CajaDetailDto
    {
        public Guid Id { get; set; }
        public string Usuario { get; set; } = string.Empty;
        public DateTime Apertura { get; set; }
        public DateTime FechaOperativa { get; set; }
        public DateTime? Cierre { get; set; }
        public Guid? SedeId { get; set; }
        public decimal MontoInicialDivisa { get; set; }
        public decimal MontoInicialBs { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int EstadoId { get; set; }
        public decimal? TotalIngresado { get; set; }
        public decimal? TotalCobrado { get; set; }
        public decimal? Diferencia { get; set; }
        public decimal TasaReferenciaCierre { get; set; }
        public decimal EfectivoFisicoDeclaradoUsd { get; set; }
        public decimal EfectivoFisicoDeclaradoBs { get; set; }
        public string? ObservacionesCierre { get; set; }
        public List<CajaDeclaracionMetodoDto> Declaraciones { get; set; } = new();
    }

    public class CajaDeclaracionMetodoDto
    {
        public Guid MetodoPagoId { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string NombreMetodoPago { get; set; } = string.Empty;
        public bool EsUSD { get; set; }
        public int GrupoMoneda { get; set; }
        public string MonedaCodigo { get; set; } = "USD";
        public string CategoriaBolsillo { get; set; } = CajaBolsillosCalculator.BancoDivisa;
        public decimal MontoIngreso { get; set; }
        public decimal MontoVueltos { get; set; }
        public decimal TotalDeclarado => MontoIngreso - MontoVueltos;
        public decimal MontoEsperadoIngreso { get; set; }
        public decimal MontoEsperadoVueltos { get; set; }
        public decimal TotalEsperado => MontoEsperadoIngreso - MontoEsperadoVueltos;
        public decimal DiferenciaOriginal { get; set; }
        public decimal DiferenciaBase { get; set; }
        public decimal MontoDeclaradoBaseUsd { get; set; }
        public decimal MontoEsperadoBaseUsd { get; set; }
        public string? NumeroLoteReferencia { get; set; }
        public string? Observacion { get; set; }
    }

    public class GetCajaSummariesQueryHandler : IRequestHandler<GetCajaSummariesQuery, CajaSummaryDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService _userResolver;

        public GetCajaSummariesQueryHandler(IApplicationDbContext context, IUserResolverService userResolver)
        {
            _context = context;
            _userResolver = userResolver;
        }

        public async Task<CajaSummaryDto> Handle(GetCajaSummariesQuery request, CancellationToken cancellationToken)
        {
            var desde = request.Desde.Date;
            var hasta = request.Hasta.Date;
            if (hasta < desde)
                throw new InvalidOperationException("El rango de fechas del historial es inválido.");

            var query = _context.CajasDiarias
                .AsNoTracking()
                .Include(c => c.DeclaracionesPorMetodo)
                    .ThenInclude(d => d.MetodoPago)
                .Where(c =>
                    (c.FechaOperativa >= desde && c.FechaOperativa <= hasta)
                    || c.EstadoId == EstadoCajaConstants.AbiertaId
                    || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId);

            if (!string.IsNullOrWhiteSpace(request.UsuarioId))
            {
                if (Guid.TryParse(request.UsuarioId, out var userId))
                    query = query.Where(c => c.UsuarioIdentityId == userId);
                else
                {
                    var currentUserId = _userResolver.GetCurrentUserId();
                    query = query.Where(c => c.UsuarioIdentityId == currentUserId);
                }
            }

            var cajas = await query.OrderByDescending(c => c.FechaOperativa)
                .ThenByDescending(c => c.FechaApertura)
                .ToListAsync(cancellationToken);

            var userIds = cajas.Where(c => c.UsuarioIdentityId.HasValue)
                .Select(c => c.UsuarioIdentityId!.Value).Distinct().ToList();
            var userMap = await _userResolver.GetDisplayNameMapAsync(userIds, cancellationToken);

            var activeAndExpiredIds = cajas
                .Where(c => c.EstadoId == EstadoCajaConstants.AbiertaId
                         || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId)
                .Select(c => c.Id).ToList();

            var openReceipts = activeAndExpiredIds.Count == 0
                ? new List<ReciboFactura>()
                : await _context.RecibosFactura.AsNoTracking()
                    .Include(r => r.DetallesPago)
                    .Where(r => r.CajaDiariaId.HasValue
                             && activeAndExpiredIds.Contains(r.CajaDiariaId.Value)
                             && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .ToListAsync(cancellationToken);

            var catalogo = await _context.CatalogoMetodosPago.AsNoTracking()
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var recibosPorCaja = openReceipts.GroupBy(r => r.CajaDiariaId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var cierres = new List<CajaDetailDto>();
            decimal totalRecaudado = 0m, totalEsperado = 0m, efectivoBoveda = 0m;

            foreach (var caja in cajas)
            {
                var declaraciones = caja.DeclaracionesPorMetodo.Select(d => new CajaDeclaracionMetodoDto
                {
                    MetodoPagoId = d.MetodoPagoId,
                    MetodoPago = d.MetodoPago?.Valor ?? string.Empty,
                    NombreMetodoPago = d.MetodoPago?.Nombre ?? string.Empty,
                    EsUSD = d.MetodoPago?.EsUSD == true || d.MetodoPago?.GrupoMoneda == 1,
                    GrupoMoneda = d.GrupoMoneda,
                    MonedaCodigo = d.MonedaCodigo,
                    CategoriaBolsillo = d.CategoriaBolsillo,
                    MontoIngreso = d.MontoIngresado,
                    MontoVueltos = d.MontoVueltos,
                    MontoEsperadoIngreso = d.MontoEsperadoIngreso,
                    MontoEsperadoVueltos = d.MontoEsperadoVueltos,
                    DiferenciaOriginal = d.DiferenciaOriginal,
                    DiferenciaBase = d.DiferenciaBase,
                    MontoDeclaradoBaseUsd = d.MontoDeclaradoBaseUsd,
                    MontoEsperadoBaseUsd = d.MontoEsperadoBaseUsd,
                    NumeroLoteReferencia = d.NumeroLoteReferencia,
                    Observacion = d.Observacion
                }).ToList();

                decimal? declarado = null, esperado = null, diferencia = null;

                if (caja.EstadoId == EstadoCajaConstants.AbiertaId
                    || caja.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId)
                {
                    var recibos = recibosPorCaja.TryGetValue(caja.Id, out var lista) ? lista : new List<ReciboFactura>();
                    var calculados = CajaBolsillosCalculator.Calcular(catalogo, recibos.SelectMany(r => r.DetallesPago), recibos);
                    esperado = Math.Round(calculados.Sum(m => m.EsperadoNetoBaseUsd), 2);
                    declarado = esperado;
                    diferencia = 0m;

                    declaraciones = calculados.Select(m => new CajaDeclaracionMetodoDto
                    {
                        MetodoPagoId = m.Metodo.Id,
                        MetodoPago = m.Metodo.Valor,
                        NombreMetodoPago = m.Metodo.Nombre,
                        EsUSD = m.MonedaCodigo == "USD",
                        GrupoMoneda = m.Metodo.GrupoMoneda,
                        MonedaCodigo = m.MonedaCodigo,
                        CategoriaBolsillo = m.CategoriaBolsillo,
                        MontoIngreso = m.EsVuelto ? 0m : m.EsperadoIngresoOriginal,
                        MontoVueltos = m.EsperadoVueltosOriginal,
                        MontoEsperadoIngreso = m.EsVuelto ? 0m : m.EsperadoIngresoOriginal,
                        MontoEsperadoVueltos = m.EsperadoVueltosOriginal,
                        DiferenciaOriginal = 0m,
                        DiferenciaBase = 0m,
                        MontoDeclaradoBaseUsd = m.EsperadoNetoBaseUsd,
                        MontoEsperadoBaseUsd = m.EsperadoNetoBaseUsd
                    }).ToList();
                }
                else if (declaraciones.Count > 0)
                {
                    declarado = Math.Round(declaraciones.Sum(d => d.MontoDeclaradoBaseUsd), 2);
                    esperado = Math.Round(declaraciones.Sum(d => d.MontoEsperadoBaseUsd), 2);
                    diferencia = Math.Round(declarado.Value - esperado.Value, 2);
                    totalRecaudado += declarado.Value;
                    totalEsperado += esperado.Value;
                    if (caja.EstadoId == EstadoCajaConstants.CerradaId)
                    {
                        efectivoBoveda += declaraciones
                            .Where(d => d.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico)
                            .Sum(d => d.MontoDeclaradoBaseUsd);
                        efectivoBoveda += caja.MontoInicialDivisa;
                        if (caja.MontoInicialBs > 0m && caja.TasaReferenciaCierre > 0m)
                            efectivoBoveda += caja.MontoInicialBs / caja.TasaReferenciaCierre;
                    }
                }

                cierres.Add(new CajaDetailDto
                {
                    Id = caja.Id,
                    Usuario = caja.UsuarioIdentityId.HasValue && userMap.TryGetValue(caja.UsuarioIdentityId.Value, out var nombre) ? nombre : "Sistema",
                    Apertura = caja.FechaApertura,
                    FechaOperativa = caja.FechaOperativa,
                    Cierre = caja.FechaCierre,
                    SedeId = caja.SedeId,
                    MontoInicialDivisa = caja.MontoInicialDivisa,
                    MontoInicialBs = caja.MontoInicialBs,
                    Estado = EstadoCajaConstants.ToLegacyString(caja.EstadoId),
                    EstadoId = caja.EstadoId,
                    TotalIngresado = declarado,
                    TotalCobrado = esperado,
                    Diferencia = diferencia,
                    TasaReferenciaCierre = caja.TasaReferenciaCierre,
                    EfectivoFisicoDeclaradoUsd = caja.EfectivoFisicoDeclaradoUsd,
                    EfectivoFisicoDeclaradoBs = caja.EfectivoFisicoDeclaradoBs,
                    ObservacionesCierre = caja.ObservacionesCierre,
                    Declaraciones = declaraciones
                });
            }

            var selectedDay = VenezuelaTimeHelper.Today();
            var cajasHoy = cajas.Where(c => c.FechaOperativa == selectedDay).ToList();
            return new CajaSummaryDto
            {
                Cierres = cierres,
                GranTotalDivisa = cajas.Sum(c => c.MontoInicialDivisa) + cierres.Sum(c => c.TotalIngresado ?? 0m),
                GranTotalBs = cajas.Sum(c => c.MontoInicialBs),
                CajasActivas = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.AbiertaId),
                CajasVencidasPendientesArqueo = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId),
                CierresPendientes = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId),
                CierresRealizados = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaId),
                TotalRecaudado = Math.Round(totalRecaudado, 2),
                TotalEsperado = Math.Round(totalEsperado, 2),
                DiferenciaNeta = Math.Round(totalRecaudado - totalEsperado, 2),
                EfectivoEnBoveda = Math.Round(efectivoBoveda, 2)
            };
        }
    }
}