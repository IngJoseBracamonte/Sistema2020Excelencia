using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario;

public class GetResumenProveedoresCxpQuery : IRequest<List<ProveedorCxpAgrupadoDto>>
{
    public string? Busqueda { get; set; }
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }
}

public class GetResumenProveedoresCxpQueryHandler : IRequestHandler<GetResumenProveedoresCxpQuery, List<ProveedorCxpAgrupadoDto>>
{
    private readonly IApplicationDbContext _context;

    public GetResumenProveedoresCxpQueryHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<ProveedorCxpAgrupadoDto>> Handle(
        GetResumenProveedoresCxpQuery request,
        CancellationToken cancellationToken)
    {
        var ordenesHandler = new GetOrdenesCompraQueryHandler(_context);
        var ordenes = await ordenesHandler.Handle(new GetOrdenesCompraQuery
        {
            Estado = "PorPagar",
            Busqueda = request.Busqueda,
            FechaDesde = request.FechaDesde,
            FechaHasta = request.FechaHasta,
            SoloAnuladas = false
        }, cancellationToken);

        var pendientesConProveedor = ordenes
            .Where(o => o.ProveedorId.HasValue
                        && o.ProveedorId.Value != Guid.Empty
                        && o.SaldoPendienteUSD > 0.005m)
            .ToList();

        if (pendientesConProveedor.Count == 0)
            return new List<ProveedorCxpAgrupadoDto>();

        var proveedorIds = pendientesConProveedor
            .Select(o => o.ProveedorId!.Value)
            .Distinct()
            .ToList();

        var rifsPorProveedor = _context.Proveedores != null
            ? await _context.Proveedores
                .AsNoTracking()
                .Where(p => proveedorIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.RIF, cancellationToken)
            : new Dictionary<Guid, string>();

        return pendientesConProveedor
            .GroupBy(o => o.ProveedorId!.Value)
            .Select(grupo =>
            {
                var facturasFifo = grupo
                    .OrderBy(f => f.FechaEmision)
                    .ThenBy(f => f.NumeroFactura)
                    .ToList();

                var primerOrden = facturasFifo[0];
                rifsPorProveedor.TryGetValue(grupo.Key, out var rif);

                return new ProveedorCxpAgrupadoDto
                {
                    ProveedorId = grupo.Key,
                    ProveedorNombre = primerOrden.ProveedorNombre,
                    ProveedorRif = rif ?? string.Empty,
                    CantidadFacturasPendientes = facturasFifo.Count,
                    MontoTotalFacturadoUSD = Math.Round(facturasFifo.Sum(f => f.MontoTotalUSD), 2),
                    TotalAbonadoUSD = Math.Round(facturasFifo.Sum(f => f.TotalAbonadoUSD), 2),
                    SaldoPendienteTotalUSD = Math.Round(facturasFifo.Sum(f => f.SaldoPendienteUSD), 2),
                    SaldoPendienteTotalBs = Math.Round(facturasFifo.Sum(f => f.SaldoPendienteBs), 2),
                    FechaFacturaMasAntigua = facturasFifo[0].FechaEmision,
                    FacturasPendientes = facturasFifo
                };
            })
            .OrderByDescending(r => r.SaldoPendienteTotalUSD)
            .ThenBy(r => r.ProveedorNombre)
            .ToList();
    }
}
