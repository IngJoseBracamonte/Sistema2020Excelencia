using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CreateAreaClinicaCommandHandler : IRequestHandler<CreateAreaClinicaCommand, Guid>
    {
        private readonly IApplicationDbContext _context;

        public CreateAreaClinicaCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Guid> Handle(CreateAreaClinicaCommand request, CancellationToken cancellationToken)
        {
            var duplicateExists = await _context.AreasClinicas
                .AnyAsync(a => a.SedeId == request.SedeId && a.Codigo == request.Codigo && a.Activo, cancellationToken);
            if (duplicateExists)
            {
                throw new InvalidOperationException("Ya existe una área clínica activa con el mismo código en esta sede.");
            }

            // Si no se especifica clasificación, determinar por contexto de sede (Cirugía -> Quirófano, Resto -> Cama)
            Guid clasificacionId;
            if (request.ClasificacionId.HasValue && request.ClasificacionId.Value != Guid.Empty)
            {
                clasificacionId = request.ClasificacionId.Value;
            }
            else
            {
                clasificacionId = request.SedeId == SeedConstants.SedeId_Cirugia
                    ? SeedConstants.ClasificacionId_Quirofano
                    : SeedConstants.ClasificacionId_Cama;
            }

            var entity = new AreaClinica(
                request.SedeId,
                request.Codigo,
                request.Nombre,
                esAreaAdmision: request.EsAreaAdmision,
                clasificacionId: clasificacionId);

            _context.AreasClinicas.Add(entity);
            await _context.SaveChangesAsync(cancellationToken);
            return entity.Id;
        }
    }
}
