using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario
{
    public class GetHistorialPagosQuery : IRequest<List<PagoProveedorDto>>
    {
        public string? Busqueda { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool SoloAnulados { get; set; }
        public bool SoloPosiblesDuplicados { get; set; }
    }

    public class GetHistorialPagosQueryHandler : IRequestHandler<GetHistorialPagosQuery, List<PagoProveedorDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService? _userResolver;

        public GetHistorialPagosQueryHandler(
            IApplicationDbContext context,
            IUserResolverService? userResolver = null)
        {
            _context = context;
            _userResolver = userResolver;
        }

        public async Task<List<PagoProveedorDto>> Handle(GetHistorialPagosQuery request, CancellationToken cancellationToken)
        {
            var query = _context.PagosProveedores
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(p => p.OrdenCompra.Proveedor)
                .Where(p => p.Anulado == request.SoloAnulados)
                .Where(p => request.SoloAnulados || (!p.OrdenCompra.Anulada && p.OrdenCompra.Estado != "Anulada"))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(request.Busqueda))
            {
                var term = request.Busqueda.Trim().ToLower();
                query = query.Where(p =>
                    (p.OrdenCompra.Proveedor != null && p.OrdenCompra.Proveedor.RazonSocial.ToLower().Contains(term)) ||
                    p.OrdenCompra.NumeroFactura.ToLower().Contains(term) ||
                    p.Referencia.ToLower().Contains(term) ||
                    (p.MotivoAnulacion != null && p.MotivoAnulacion.ToLower().Contains(term)) ||
                    (p.UsuarioIdentityId != null && p.UsuarioIdentityId.ToString()!.ToLower().Contains(term))
                );
            }

            // FechaPago se almacena en UTC; los filtros son días calendario de Venezuela (UTC-4).
            if (request.FechaDesde.HasValue)
            {
                var desdeUtc = DateTime.SpecifyKind(request.FechaDesde.Value.Date, DateTimeKind.Utc).AddHours(4);
                query = query.Where(p => p.FechaPago >= desdeUtc);
            }

            if (request.FechaHasta.HasValue)
            {
                var hastaExclusivoUtc = DateTime.SpecifyKind(request.FechaHasta.Value.Date.AddDays(1), DateTimeKind.Utc).AddHours(4);
                query = query.Where(p => p.FechaPago < hastaExclusivoUtc);
            }

            var pagos = await query
                .OrderByDescending(p => p.FechaPago)
                .ToListAsync(cancellationToken);

            var anuladorIds = pagos
                .Where(p => p.UsuarioAnulacionId.HasValue && p.UsuarioAnulacionId.Value != Guid.Empty)
                .Select(p => p.UsuarioAnulacionId!.Value)
                .Distinct()
                .ToList();

            var usuariosAnulacionMap = new Dictionary<Guid, string>();
            if (anuladorIds.Count > 0 && _userResolver != null)
            {
                try
                {
                    usuariosAnulacionMap = await _userResolver.GetDisplayNameMapAsync(anuladorIds, cancellationToken);
                }
                catch
                {
                    // Resiliente ante resolución de identidad opcional
                }
            }

            var duplicateIds = new HashSet<Guid>();
            if (!request.SoloAnulados)
            {
                var bySignature = pagos
                    .GroupBy(p => new
                    {
                        p.OrdenCompraId,
                        DiaVet = VenezuelaTimeHelper.ToVenezuelaTime(p.FechaPago).Date,
                        MontoRedondeado = Math.Round(p.MontoAbonadoUSD, 2),
                        MetodoNorm = (p.MetodoPago ?? string.Empty).Trim().ToUpperInvariant()
                    })
                    .Where(g => g.Count() > 1);

                foreach (var grp in bySignature)
                {
                    foreach (var p in grp)
                    {
                        duplicateIds.Add(p.Id);
                    }
                }

                var byRef = pagos
                    .Where(p => !string.IsNullOrWhiteSpace(p.Referencia))
                    .GroupBy(p => new
                    {
                        RefNorm = p.Referencia.Trim().ToUpperInvariant(),
                        MontoRedondeado = Math.Round(p.MontoAbonadoUSD, 2),
                        DiaVet = VenezuelaTimeHelper.ToVenezuelaTime(p.FechaPago).Date
                    })
                    .Where(g => g.Count() > 1);

                foreach (var grp in byRef)
                {
                    foreach (var p in grp)
                    {
                        duplicateIds.Add(p.Id);
                    }
                }
            }

            var mapped = pagos.Select(p =>
            {
                string? usuarioAnulacionNombre = null;
                if (p.UsuarioAnulacionId.HasValue)
                {
                    usuarioAnulacionNombre = usuariosAnulacionMap.TryGetValue(p.UsuarioAnulacionId.Value, out var uname)
                        ? uname
                        : p.UsuarioAnulacionId.Value.ToString();
                }

                return new PagoProveedorDto
                {
                    Id = p.Id,
                    OrdenCompraId = p.OrdenCompraId,
                    NumeroFactura = p.OrdenCompra.NumeroFactura,
                    ProveedorNombre = p.OrdenCompra.Proveedor?.RazonSocial ?? string.Empty,
                    FechaPago = p.FechaPago,
                    MontoAbonadoUSD = p.MontoAbonadoUSD,
                    TasaCambio = p.TasaCambio,
                    MontoAbonadoBs = p.MontoAbonadoBs,
                    MetodoPago = p.MetodoPago,
                    Referencia = p.Referencia,
                    UsuarioId = p.UsuarioIdentityId?.ToString() ?? string.Empty,
                    Observaciones = p.Observaciones,
                    Anulado = p.Anulado,
                    FechaAnulacion = p.FechaAnulacion,
                    UsuarioAnulacionId = p.UsuarioAnulacionId,
                    UsuarioAnulacionNombre = usuarioAnulacionNombre,
                    MotivoAnulacion = p.MotivoAnulacion,
                    EstadoOrden = p.OrdenCompra.Estado,
                    SaldoPendienteOrdenUSD = p.OrdenCompra.SaldoPendienteUSD,
                    EsPosibleDuplicado = duplicateIds.Contains(p.Id)
                };
            });

            if (request.SoloPosiblesDuplicados)
            {
                mapped = mapped.Where(m => m.EsPosibleDuplicado);
            }

            return mapped.ToList();
        }
    }
}
