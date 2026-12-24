using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public sealed class SetEspecialidadConsultaDefaultCommandHandler
        : IRequestHandler<SetEspecialidadConsultaDefaultCommand, SetEspecialidadConsultaDefaultResult>
    {
        private readonly IApplicationDbContext _context;

        public SetEspecialidadConsultaDefaultCommandHandler(IApplicationDbContext context) { _context = context; }

        public async Task<SetEspecialidadConsultaDefaultResult> Handle(
            SetEspecialidadConsultaDefaultCommand request, CancellationToken cancellationToken)
        {
            var especialidad = await _context.Especialidades
                .FirstOrDefaultAsync(e => e.Id == request.EspecialidadId, cancellationToken);
            if (especialidad == null)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.EspecialidadNotFound, "La especialidad indicada no existe.");
            if (!especialidad.Activo)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.EspecialidadInactive, "No se puede vincular una consulta a una especialidad inactiva.");

            var servicio = await _context.ServiciosClinicos
                .FirstOrDefaultAsync(s => s.Id == request.ServicioId, cancellationToken);
            if (servicio == null)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.ServicioNotFound, "El servicio seleccionado no existe en el catálogo.");
            if (!servicio.Activo)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.ServicioInactive, "El servicio seleccionado está inactivo.");

            if ((servicio.TipoServicioId != TipoServicioConstants.Medico &&
                 servicio.Category != ServiceCategoryConstants.Consultation) || servicio.EsServicioInforme)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.ServicioNotConsultation, "Solo se pueden vincular servicios activos de tipo consulta médica.");

            if (servicio.EspecialidadId.HasValue && servicio.EspecialidadId.Value != especialidad.Id)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.ServicioAssignedToAnotherEspecialidad,
                    "El servicio ya está asociado a otra especialidad. Seleccione otro servicio o revise el catálogo.");

            var yaEsDefaultDeOtraEspecialidad = await _context.Especialidades
                .AnyAsync(e => e.Id != especialidad.Id && e.ServicioConsultaDefaultId == servicio.Id, cancellationToken);
            if (yaEsDefaultDeOtraEspecialidad)
                return new(false, SetEspecialidadConsultaDefaultErrorCode.ServicioAlreadyDefaultForAnotherEspecialidad,
                    "El servicio ya es la consulta predeterminada de otra especialidad.");

            especialidad.SetServicioConsultaDefault(servicio.Id);
            if (!servicio.EspecialidadId.HasValue) servicio.SetEspecialidad(especialidad.Id);

            // Una sola persistencia para ambas relaciones; las facturas históricas permanecen intactas.
            await _context.SaveChangesAsync(cancellationToken);
            return new(true);
        }
    }
}
