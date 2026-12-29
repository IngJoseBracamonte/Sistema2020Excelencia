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

            // KPI transaccionales: se consultan por FechaPago, independientemente de si hubo cierre o vínculo histórico a caja.
            var pagos = await _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(p => p.MetodoPagoNav)
                .Where(p => p.FechaPago >= desdeUtc && p.FechaPago < hastaUtc && !p.Anulado)
                .ToListAsync(cancellationToken);

            decimal efectivoUsd = 0m, efectivoBs = 0m, bancosUsd = 0m, bancosBs = 0m, bancosBsUsd = 0m, totalNetoUsd = 0m;
            foreach (var pago in pagos)
            {
                if (!pago.MetodoPagoId.HasValue || !metodoMap.TryGetValue(pago.MetodoPagoId.Value, out var metodo))
                    continue;

                var bolsillo = CajaBolsillosCalculator.ClasificarBolsillo(metodo);
                var codigo = CajaBolsillosCalculator.ObtenerMonedaCodigo(metodo);
                var esVuelto = metodo.EsVuelto;
                var signo = esVuelto ? -1m : 1m;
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

            var cajasQuery = _context.CajasDiarias.AsNoTracking()
                .Include(c => c.DeclaracionesPorMetodo)
                .Where(c =>
                    ((c.FechaOperativa >= request.Desde.Date && c.FechaOperativa <= request.Hasta.Date)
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

            var recibosPorCaja = await _context.RecibosFactura.AsNoTracking()
                .Where(r => r.CajaDiariaId.HasValue && cajasIds.Contains(r.CajaDiariaId.Value)
                         && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .GroupBy(r => r.CajaDiariaId!.Value)
                .Select(g => new { CajaId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CajaId, x => x.Count, cancellationToken);

            return new TableroAdminCajaDto
            {
                Desde = request.Desde.Date,
                Hasta = request.Hasta.Date,
                EfectivoFisicoUsd = efectivoUsd,
                EfectivoFisicoBs = efectivoBs,
                BancosUsd = bancosUsd,
                BancosBs = bancosBs,
                BancosBsEquivalenteUsd = bancosBsUsd,
                TotalNetoUsd = totalNetoUsd,
                FacturadoCreditoCxCUsd = creditoCxc,
                PagosAnuladosCount = pagosAnulados,
                RecibosSinTurnoCount = recibosSinTurno,
                Turnos = cajas.Select(c => new TableroCajaTurnoDto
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
                    CantidadRecibos = recibosPorCaja.TryGetValue(c.Id, out var count) ? count : 0,
                    TotalDeclaradoBaseUsd = c.TotalDeclaradoBaseUsd,
                    TotalEsperadoBaseUsd = c.TotalEsperadoBaseUsd,
                    DiferenciaBaseUsd = c.DiferenciaBaseUsd
                }).ToList()
            };
        }
    }
}