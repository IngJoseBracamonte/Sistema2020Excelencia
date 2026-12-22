using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class DeleteAreaClinicaCommandHandler : IRequestHandler<DeleteAreaClinicaCommand>
    {
        private readonly IApplicationDbContext _context;

        public DeleteAreaClinicaCommandHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task Handle(DeleteAreaClinicaCommand request, CancellationToken cancellationToken)
        {
            var area = await _context.AreasClinicas
                .FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);

            if (area == null)
                throw new InvalidOperationException($"No se encontró el área clínica con ID {request.Id}.");

            // Una cama/habitación solo puede deshabilitarse cuando está libre.
            // La validación se ejecuta en servidor para proteger también las llamadas directas a la API.
            var esHabitacion = !area.ClasificacionId.HasValue || area.ClasificacionId.Value == SeedConstants.ClasificacionId_Cama;
            if (esHabitacion)
            {
                if (area.Estado != EstadoUbicacion.Disponible)
                    throw new InvalidOperationException("No se puede deshabilitar una habitación ocupada o retenida quirúrgicamente.");

                var tieneCuentaAbierta = await _context.CuentasServicios.AnyAsync(c =>
                    c.EstadoId == (int)EstadoCuentaServicio.Abierta &&
                    (c.AreaClinicaId == area.Id || c.CamaRetenidaId == area.Id), cancellationToken);

                if (tieneCuentaAbierta)
                    throw new InvalidOperationException("No se puede deshabilitar la habitación porque tiene un paciente con una cuenta abierta o una reserva activa.");
            }

            // Soft-delete: desactiva el área sin eliminar el registro (integridad histórica).
            area.SetEstado(false);

            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
