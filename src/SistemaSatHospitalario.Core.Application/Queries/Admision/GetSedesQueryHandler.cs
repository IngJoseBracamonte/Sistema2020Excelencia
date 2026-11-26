using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetSedesQueryHandler : IRequestHandler<GetSedesQuery, List<SedeDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetSedesQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<SedeDto>> Handle(GetSedesQuery request, CancellationToken cancellationToken)
        {
            var query = _context.Sedes
                .AsNoTracking()
                .Include(s => s.TipoIngresoNav)
                .Include(s => s.AreasClinicas)
                .AsSplitQuery();

            if (!request.IncludeInactive)
            {
                query = query.Where(s => s.Activo);
            }

            if (request.SoloClinicas)
            {
                query = query.Where(s => !s.EsPrincipal && s.TipoIngresoId.HasValue);
            }

            var sedes = await query
                .OrderBy(s => s.EsPrincipal ? 0 : 1)
                .ThenBy(s => s.Nombre)
                .ToListAsync(cancellationToken);

            return sedes.Select(s => new SedeDto
            {
                Id = s.Id,
                Codigo = s.Codigo,
                Nombre = s.Nombre,
                EsPrincipal = s.EsPrincipal,
                Activo = s.Activo,
                TipoIngresoId = s.TipoIngresoId,
                TipoIngresoNombre = s.TipoIngresoNav?.Nombre ?? (s.TipoIngresoId.HasValue ? TipoIngresoConstants.ToLegacyString(s.TipoIngresoId.Value) : null),
                TipoIngresoCodigo = s.TipoIngresoNav?.Codigo,
                EsAreaAtencion = !s.EsPrincipal && s.TipoIngresoId.HasValue,
                AreasClinicas = s.AreasClinicas
                    .Where(a => a.Activo)
                    .Select(a => new AreaClinicaDto
                    {
                        Id = a.Id,
                        SedeId = a.SedeId,
                        Codigo = a.Codigo,
                        Nombre = a.Nombre,
                        Activo = a.Activo,
                        SedeNombre = s.Nombre
                    })
                    .ToList()
            }).ToList();
        }
    }
}
