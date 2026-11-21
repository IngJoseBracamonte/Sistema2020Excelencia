using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admin
{
    public class AsignarMedicoAServicioCommand : IRequest<Unit>
    {
        public Guid DetalleServicioId { get; set; }
        public Guid MedicoId { get; set; }
        public string? Observaciones { get; set; }
    }

    public class AsignarMedicoAServicioCommandHandler : IRequestHandler<AsignarMedicoAServicioCommand, Unit>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public AsignarMedicoAServicioCommandHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<Unit> Handle(AsignarMedicoAServicioCommand request, CancellationToken cancellationToken)
        {
            var detalle = await _context.DetallesServicioCuenta.FindAsync(new object[] { request.DetalleServicioId }, cancellationToken);
            if (detalle == null) throw new InvalidOperationException("Detalle no encontrado.");

            var medico = await _context.Medicos.FindAsync(new object[] { request.MedicoId }, cancellationToken);
            if (medico == null) throw new InvalidOperationException("Médico no encontrado.");

            // Guardar estado anterior para auditoría
            var medicoAnteriorId = detalle.MedicoResponsableId;
            string? medicoAnteriorNombre = null;
            if (medicoAnteriorId.HasValue)
            {
                var anterior = await _context.Medicos.FindAsync(new object[] { medicoAnteriorId.Value }, cancellationToken);
                medicoAnteriorNombre = anterior?.Nombre;
            }

            var tipoAccion = medicoAnteriorId.HasValue ? HonorarioConstants.AccionReasignacion : HonorarioConstants.AccionAsignacionManual;

            // Buscar si este médico tiene un honorario específico para este servicio
            var customHonorarium = await _context.HonorariosMedicosServicios
                .FirstOrDefaultAsync(h => h.ServicioId == detalle.ServicioId && h.MedicoId == request.MedicoId, cancellationToken);

            decimal honorarioAsignado = customHonorarium?.MontoHonorario ?? detalle.Honorario;
            if (honorarioAsignado <= 0 && detalle.TipoServicioId == TipoServicioConstants.Medico && medico.HonorarioBase > 0)
            {
                honorarioAsignado = medico.HonorarioBase;
            }

            detalle.AsignarMedicoResponsable(request.MedicoId, honorarioAsignado);
            detalle.MarcarRealizado(_currentUser.UserId);

            var log = new LogAsignacionHonorario(
                request.DetalleServicioId, detalle.Descripcion, tipoAccion,
                new MedicoCambioAuditInfo(medicoAnteriorId, medicoAnteriorNombre, request.MedicoId, medico.Nombre),
                _currentUser.UserId, request.Observaciones);
            _context.LogsAsignacionHonorario.Add(log);

            await _context.SaveChangesAsync(cancellationToken);
            return Unit.Value;
        }
    }
}
