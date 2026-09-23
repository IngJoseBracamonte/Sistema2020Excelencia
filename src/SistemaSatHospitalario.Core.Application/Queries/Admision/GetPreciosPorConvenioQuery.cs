using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPreciosPorConvenioQuery : IRequest<List<ConvenioPerfilPrecioDto>>
    {
        public int ConvenioId { get; set; }

        public GetPreciosPorConvenioQuery(int convenioId)
        {
            ConvenioId = convenioId;
        }
    }

    public class GetPreciosPorConvenioQueryHandler : IRequestHandler<GetPreciosPorConvenioQuery, List<ConvenioPerfilPrecioDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly ILegacyLabRepository _legacyRepository;

        public GetPreciosPorConvenioQueryHandler(IApplicationDbContext context, ILegacyLabRepository legacyRepository)
        {
            _context = context;
            _legacyRepository = legacyRepository;
        }

        public async Task<List<ConvenioPerfilPrecioDto>> Handle(GetPreciosPorConvenioQuery request, CancellationToken cancellationToken)
        {
            // 1. Obtener todos los perfiles disponibles del sistema legacy
            var perfilesLegacy = await _legacyRepository.GetAvailableProfilesAsync(cancellationToken);

            // 2. Obtener los precios personalizados registrados en el nuevo sistema para este convenio
            var preciosPersonalizados = await _context.ConvenioPerfilPrecios
                .Where(c => c.SeguroConvenioId == request.ConvenioId && c.Activo)
                .ToListAsync(cancellationToken);

            // 3. Cruzar y construir DTOs
            var result = perfilesLegacy.Select(p =>
            {
                var personalizado = preciosPersonalizados.FirstOrDefault(cp => cp.PerfilId == p.IdPerfil);
                
                return new ConvenioPerfilPrecioDto
                {
                    PerfilId = p.IdPerfil,
                    NombrePerfil = string.IsNullOrWhiteSpace(p.Descripcion) ? $"Perfil #{p.IdPerfil}" : p.Descripcion.Trim(),
                    // El sistema es USD-First, usamos PrecioDolar como base
                    PrecioBaseUSD = p.PrecioDolar, 
                    PrecioBaseHNL = p.Precio, // Fallback informativo
                    
                    PrecioHNL = personalizado?.PrecioHNL,
                    PrecioUSD = personalizado?.PrecioUSD
                };
            }).ToList();

            return result;
        }
    }
}
