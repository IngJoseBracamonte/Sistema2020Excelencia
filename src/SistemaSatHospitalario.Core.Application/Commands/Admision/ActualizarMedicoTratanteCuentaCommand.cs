using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ActualizarMedicoTratanteCuentaCommand : IRequest<bool>
    {
        public Guid CuentaId { get; set; }
        public Guid? MedicoId { get; set; }
        public string UsuarioModificacion { get; set; } = "Sistema";
    }

    public class ActualizarMedicoTratanteCuentaCommandHandler : IRequestHandler<ActualizarMedicoTratanteCuentaCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserAuditLogger _auditLogger;

        public ActualizarMedicoTratanteCuentaCommandHandler(
            IApplicationDbContext context,
            IUserAuditLogger auditLogger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        }

        public async Task<bool> Handle(ActualizarMedicoTratanteCuentaCommand request, CancellationToken cancellationToken)
        {
            if (request.CuentaId == Guid.Empty)
                throw new ArgumentException("La cuenta es obligatoria.", nameof(request.CuentaId));

            var cuenta = await _context.CuentasServicios
                .FirstOrDefaultAsync(c => c.Id == request.CuentaId, cancellationToken);
            if (cuenta == null)
                return false;

            SistemaSatHospitalario.Core.Domain.Entities.Admision.Medico? medico = null;
            if (request.MedicoId.HasValue)
            {
                if (request.MedicoId.Value == Guid.Empty)
                    throw new ArgumentException("El médico seleccionado no es válido.", nameof(request.MedicoId));

                medico = await _context.Medicos
                    .AsNoTracking()
                    .FirstOrDefaultAsync(m => m.Id == request.MedicoId.Value, cancellationToken);

                if (medico == null)
                    throw new InvalidOperationException("El médico seleccionado no existe o está inactivo.");
            }

            var medicoAnteriorId = cuenta.MedicoId;
            if (medicoAnteriorId == request.MedicoId)
                return true;

            cuenta.AsignarMedico(request.MedicoId);
            await _context.SaveChangesAsync(cancellationToken);

            var usuario = string.IsNullOrWhiteSpace(request.UsuarioModificacion)
                ? "Sistema"
                : request.UsuarioModificacion.Trim();
            var descripcion = $"Médico tratante cambiado de '{medicoAnteriorId?.ToString() ?? "NO ASIGNADO"}' a '{medico?.Nombre ?? "NO ASIGNADO"}' (ID: {request.MedicoId?.ToString() ?? "N/A"}).";
            await _auditLogger.LogActionAsync(usuario, "ACTUALIZAR_MEDICO_TRATANTE", cuenta.Id, descripcion);

            return true;
        }
    }
}
