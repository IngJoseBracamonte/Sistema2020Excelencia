using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class UpdateAreaClinicaCommandHandler : IRequestHandler<UpdateAreaClinicaCommand, Unit>
    {
        private readonly IApplicationDbContext _context;

        public UpdateAreaClinicaCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Unit> Handle(UpdateAreaClinicaCommand request, CancellationToken cancellationToken)
        {
            var entity = await _context.AreasClinicas
                .Include(a => a.Sede)
                .FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);

            if (entity == null)
            {
                throw new InvalidOperationException("El área clínica no existe.");
            }

            var codigoNormalizado = (request.Codigo ?? string.Empty).Trim().ToUpperInvariant();
            var nombreNormalizado = (request.Nombre ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(codigoNormalizado) || string.IsNullOrWhiteSpace(nombreNormalizado))
            {
                throw new InvalidOperationException("El código y el nombre del área clínica son obligatorios.");
            }

            var targetSedeId = request.SedeId.HasValue && request.SedeId.Value != Guid.Empty
                ? request.SedeId.Value
                : entity.SedeId;

            if (targetSedeId != entity.SedeId)
            {
                var targetSedeActive = await _context.Sedes
                    .AnyAsync(s => s.Id == targetSedeId && s.Activo, cancellationToken);
                if (!targetSedeActive)
                {
                    throw new InvalidOperationException("La sede seleccionada no existe o está desactivada.");
                }
                entity.CambiarSede(targetSedeId);
            }

            if (request.Activo && !entity.Activo)
            {
                // If attempting to activate, verify parent Sede is active
                var parentSedeActive = await _context.Sedes
                    .AnyAsync(s => s.Id == targetSedeId && s.Activo, cancellationToken);
                if (!parentSedeActive)
                {
                    throw new InvalidOperationException("No se puede activar un área clínica si su sede asociada está desactivada.");
                }
            }

            var duplicateCode = await _context.AreasClinicas
                .AnyAsync(a => a.Id != entity.Id && a.SedeId == targetSedeId && a.Codigo == codigoNormalizado && a.Activo, cancellationToken);
            if (duplicateCode)
            {
                throw new InvalidOperationException($"Ya existe otra área o cama activa con el código '{codigoNormalizado}' en esta sede.");
            }

            entity.Update(
                codigoNormalizado,
                nombreNormalizado,
                esAreaAdmision: request.EsAreaAdmision ?? entity.EsAreaAdmision,
                servicioTarifaBaseId: entity.ServicioTarifaBaseId,
                clasificacionId: request.ClasificacionId);
            entity.SetEstado(request.Activo);

            await _context.SaveChangesAsync(cancellationToken);

            return Unit.Value;
        }
    }
}
