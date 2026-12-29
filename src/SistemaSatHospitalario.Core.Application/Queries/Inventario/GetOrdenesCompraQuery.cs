using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario
{
    public class GetOrdenesCompraQuery : IRequest<List<OrdenCompraInventarioDto>>
    {
        public string? Estado { get; set; } // PorPagar, Pagado, Todos
        public string? Busqueda { get; set; } // Proveedor o NumeroFactura
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool SoloAnuladas { get; set; }
    }

    public class GetOrdenesCompraQueryHandler : IRequestHandler<GetOrdenesCompraQuery, List<OrdenCompraInventarioDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetOrdenesCompraQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<OrdenCompraInventarioDto>> Handle(GetOrdenesCompraQuery request, CancellationToken cancellationToken)
        {
            try
            {
                var query = _context.OrdenesCompraInventario
                    .AsNoTracking()
                    .Include(o => o.Proveedor)
                    .Include(o => o.Pagos)
                    .AsSplitQuery()
                    .AsQueryable();

                if (request.SoloAnuladas)
                {
                    query = query.Where(o => o.Anulada || o.Estado == "Anulada");
                }
                else
                {
                    query = query.Where(o => !o.Anulada && o.Estado != "Anulada");

                    if (!string.IsNullOrWhiteSpace(request.Estado) && !request.Estado.Equals("Todos", StringComparison.OrdinalIgnoreCase))
                    {
                        var reqEst = request.Estado.Trim();
                        query = query.Where(o => o.Estado == reqEst || o.Estado.ToLower() == reqEst.ToLower());
                    }
                }

                if (!string.IsNullOrWhiteSpace(request.Busqueda))
                {
                    var term = request.Busqueda.Trim();
                    query = query.Where(o => (o.Proveedor != null && EF.Functions.Like(o.Proveedor.RazonSocial, $"%{term}%")) ||
                                             (o.NumeroFactura != null && EF.Functions.Like(o.NumeroFactura, $"%{term}%")));
                }

                // FechaEmision es un calendario local (LocalDateTimeZeroConverter), no un timestamp UTC.
                // Se usa límite superior exclusivo para incluir cualquier hora del último día.
                if (request.FechaDesde.HasValue)
                {
                    var desdeLocal = DateTime.SpecifyKind(request.FechaDesde.Value.Date, DateTimeKind.Unspecified);
                    query = query.Where(o => o.FechaEmision >= desdeLocal);
                }

                if (request.FechaHasta.HasValue)
                {
                    var hastaExclusivoLocal = DateTime.SpecifyKind(request.FechaHasta.Value.Date.AddDays(1), DateTimeKind.Unspecified);
                    query = query.Where(o => o.FechaEmision < hastaExclusivoLocal);
                }

                var ordenes = await query
                    .OrderByDescending(o => o.FechaEmision)
                    .ToListAsync(cancellationToken);

                return ordenes.Select(o =>
                {
                    var pagosActivos = (o.Pagos ?? Enumerable.Empty<PagoProveedor>())
                        .Where(p => !p.Anulado)
                        .ToList();

                    var totalAbonado = pagosActivos.Sum(p => p.MontoAbonadoUSD);

                    return new OrdenCompraInventarioDto
                    {
                        Id = o.Id,
                        NumeroFactura = o.NumeroFactura,
                        ProveedorId = o.ProveedorId,
                        ProveedorNombre = o.Proveedor?.RazonSocial ?? string.Empty,
                        FechaEmision = o.FechaEmision,
                        MontoTotalUSD = o.MontoTotalUSD,
                        MontoBaseImponibleUSD = o.MontoBaseImponibleUSD,
                        MontoExentoUSD = o.MontoExentoUSD,
                        MontoIvaUSD = o.MontoIvaUSD,
                        MontoDescuentoUSD = o.MontoDescuentoUSD,
                        PorcentajeRetencionIva = o.PorcentajeRetencionIva,
                        MontoIvaRetenidoUSD = o.MontoIvaRetenidoUSD,
                        MontoTotalFacturaUSD = o.MontoTotalFacturaUSD,
                        TotalAbonadoUSD = totalAbonado,
                        SaldoPendienteUSD = Math.Max(0m, o.MontoTotalUSD - totalAbonado),
                        TasaCambio = o.TasaCambio,
                        MontoTotalFacturaBs = o.MontoTotalFacturaBs,
                        MontoTotalBs = o.MontoTotalBs,
                        SaldoPendienteBs = o.SaldoPendienteBs,
                        Estado = o.Estado,
                        Observaciones = o.Observaciones,
                        Anulada = o.Anulada || o.Estado == "Anulada",
                        FechaAnulacion = o.FechaAnulacion,
                        UsuarioAnulacionId = o.UsuarioAnulacionId,
                        MotivoAnulacion = o.MotivoAnulacion,
                        EstadoPrevioAnulacion = o.EstadoPrevioAnulacion,
                        Pagos = pagosActivos.Select(p => new PagoProveedorDto
                        {
                            Id = p.Id,
                            OrdenCompraId = o.Id,
                            NumeroFactura = o.NumeroFactura,
                            ProveedorNombre = o.Proveedor?.RazonSocial ?? string.Empty,
                            FechaPago = p.FechaPago,
                            MontoAbonadoUSD = p.MontoAbonadoUSD,
                            TasaCambio = p.TasaCambio,
                            MontoAbonadoBs = p.MontoAbonadoBs,
                            MetodoPago = p.MetodoPago,
                            Referencia = p.Referencia,
                            UsuarioId = p.UsuarioIdentityId?.ToString() ?? "",
                            Observaciones = p.Observaciones,
                            Anulado = p.Anulado,
                            FechaAnulacion = p.FechaAnulacion,
                            UsuarioAnulacionId = p.UsuarioAnulacionId,
                            MotivoAnulacion = p.MotivoAnulacion,
                            EstadoOrden = o.Estado,
                            SaldoPendienteOrdenUSD = Math.Max(0m, o.MontoTotalUSD - totalAbonado)
                        }).OrderByDescending(p => p.FechaPago).ToList()
                    };
                }).ToList();
            }
            catch (Exception)
            {
                return new List<OrdenCompraInventarioDto>();
            }
        }
    }
}
