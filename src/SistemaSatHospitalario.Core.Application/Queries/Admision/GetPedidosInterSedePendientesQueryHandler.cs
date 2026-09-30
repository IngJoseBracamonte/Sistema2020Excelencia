using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPedidosInterSedePendientesQueryHandler : IRequestHandler<GetPedidosInterSedePendientesQuery, List<PedidoInterSedeDto>>
    {
        private readonly IApplicationDbContext _context;

        private readonly ICurrentUserService _currentUserService;
        public GetPedidosInterSedePendientesQueryHandler(IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        public async Task<List<PedidoInterSedeDto>> Handle(GetPedidosInterSedePendientesQuery request, CancellationToken cancellationToken)
        {
            // Auto-sincronización de solicitudes quirúrgicas pendientes huérfanas
            var solicitudesQuirofano = await _context.SolicitudesInsumosCirugia
                .Include(s => s.OrdenCirugia)
                    .ThenInclude(o => o.Paciente)
                .Where(s => s.EstadoSolicitud == EstadoSolicitudInsumoConstants.Pendiente)
                .ToListAsync(cancellationToken);

            bool hayCambios = false;
            foreach (var sol in solicitudesQuirofano)
            {
                var tag = $"[CIRUGIA_ADHOC:{sol.Id}:";
                bool yaExiste = await _context.PedidosInterSede
                    .AnyAsync(p => p.Observaciones != null && p.Observaciones.Contains(tag), cancellationToken);

                if (!yaExiste)
                {
                    var correlativo = await SistemaSatHospitalario.Core.Application.Common.Helpers.PedidoInterSedeHelper.GenerarSiguienteCorrelativoAsync(_context, cancellationToken);
                    var pacNombre = sol.OrdenCirugia?.Paciente != null
                        ? sol.OrdenCirugia.Paciente.NombreCorto
                        : "Paciente Quirúrgico";

                    var pedido = new PedidoInterSede(
                         correlativo,
                         SeedConstants.SedeId_Cirugia,
                         sol.AlmacenOrigenId != Guid.Empty ? sol.AlmacenOrigenId : SeedConstants.SedeId_Principal,
                         _currentUserService.UserId,
                         $"[CIRUGIA_ADHOC:{sol.Id}:{sol.OrdenCirugiaId}] Paciente: {pacNombre} | Urgencia: {sol.Observaciones}"
                     );
                    pedido.AgregarDetalle(new PedidoInterSedeDetalle(sol.InsumoId, sol.CantidadSolicitada));
                    _context.PedidosInterSede.Add(pedido);
                    hayCambios = true;
                }
            }

            if (hayCambios)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            var query = _context.PedidosInterSede
                .IgnoreQueryFilters()
                .Include(p => p.SedeSolicitante)
                .Include(p => p.SedeProveedora)
                .Include(p => p.Detalles)
                    .ThenInclude(d => d.Insumo)
                .Where(p => p.Estado == EstadoPedidoInterSedeConstants.Solicitado || p.Estado == EstadoPedidoInterSedeConstants.Aprobado)
                .OrderByDescending(p => p.FechaCreacion);

            var items = await query.ToListAsync(cancellationToken);

            return items.Select(SistemaSatHospitalario.Core.Application.Common.Helpers.PedidoInterSedeHelper.MapToDto).ToList();
        }
    }
}
