using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPedidosInterSedeHistorialQueryHandler : IRequestHandler<GetPedidosInterSedeHistorialQuery, List<PedidoInterSedeDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPedidosInterSedeHistorialQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<PedidoInterSedeDto>> Handle(GetPedidosInterSedeHistorialQuery request, CancellationToken cancellationToken)
        {
            var query = _context.PedidosInterSede
                .IgnoreQueryFilters()
                .Include(p => p.SedeSolicitante)
                .Include(p => p.SedeProveedora)
                .Include(p => p.Detalles)
                    .ThenInclude(d => d.Insumo)
                .OrderByDescending(p => p.FechaCreacion);

            var items = await query.ToListAsync(cancellationToken);

            return items.Select(SistemaSatHospitalario.Core.Application.Common.Helpers.PedidoInterSedeHelper.MapToDto).ToList();
        }
    }
}
