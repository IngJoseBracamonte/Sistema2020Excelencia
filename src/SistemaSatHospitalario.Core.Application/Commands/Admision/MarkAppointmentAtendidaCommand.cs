using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class MarkAppointmentAtendidaCommand : IRequest<bool>
    {
        public Guid AppointmentId { get; set; }
    }

    public class MarkAppointmentAtendidaCommandHandler : IRequestHandler<MarkAppointmentAtendidaCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService? _currentUser;

        public MarkAppointmentAtendidaCommandHandler(IApplicationDbContext context, ICurrentUserService? currentUser = null)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<bool> Handle(MarkAppointmentAtendidaCommand request, CancellationToken cancellationToken)
        {
            var appointment = await _context.CitasMedicas
                .FirstOrDefaultAsync(c => c.Id == request.AppointmentId, cancellationToken);

            if (appointment == null) return false;

            appointment.MarcarComoAtendida();

            await SincronizarDetalleConsultaAtendidaAsync(appointment, cancellationToken);

            return await _context.SaveChangesAsync(cancellationToken) > 0;
        }

        private async Task SincronizarDetalleConsultaAtendidaAsync(CitaMedica appointment, CancellationToken cancellationToken)
        {
            if (_context.DetallesServicioCuenta == null) return;

            var candidatos = await _context.DetallesServicioCuenta
                .Where(d => d.CuentaServicioId == appointment.CuentaServicioId
                         && d.TipoServicioId == TipoServicioConstants.Medico
                         && (d.MedicoResponsableId == appointment.MedicoId || d.MedicoResponsableId == null))
                .OrderBy(d => d.FechaCarga)
                .ToListAsync(cancellationToken);

            var detail = candidatos.FirstOrDefault(d => !d.Realizado && d.MedicoResponsableId == appointment.MedicoId)
                ?? candidatos.FirstOrDefault(d => !d.Realizado)
                ?? candidatos.FirstOrDefault(d => d.MedicoResponsableId == appointment.MedicoId)
                ?? candidatos.FirstOrDefault();

            if (detail == null) return;

            var medico = _context.Medicos != null
                ? await _context.Medicos.AsNoTracking().FirstOrDefaultAsync(m => m.Id == appointment.MedicoId, cancellationToken)
                : null;

            var honorarioAnteriorId = detail.MedicoResponsableId;
            string? medicoAnteriorNombre = null;
            if (honorarioAnteriorId.HasValue && honorarioAnteriorId != appointment.MedicoId && _context.Medicos != null)
            {
                medicoAnteriorNombre = await _context.Medicos
                    .AsNoTracking()
                    .Where(m => m.Id == honorarioAnteriorId.Value)
                    .Select(m => m.Nombre)
                    .FirstOrDefaultAsync(cancellationToken);
            }
            else if (honorarioAnteriorId == appointment.MedicoId)
            {
                medicoAnteriorNombre = medico?.Nombre;
            }

            var resolvedHonorario = detail.Honorario;
            if (resolvedHonorario <= 0)
            {
                decimal? customHonorario = null;
                if (_context.HonorariosMedicosServicios != null)
                {
                    customHonorario = await _context.HonorariosMedicosServicios
                        .AsNoTracking()
                        .Where(h => h.ServicioId == detail.ServicioId && h.MedicoId == appointment.MedicoId)
                        .Select(h => (decimal?)h.MontoHonorario)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                if (customHonorario.HasValue && customHonorario.Value > 0)
                {
                    resolvedHonorario = customHonorario.Value;
                }
                else if (medico != null && medico.HonorarioBase > 0)
                {
                    resolvedHonorario = medico.HonorarioBase;
                }
                else if (!detail.IncluidoEnTarifaBase && detail.Precio > 0)
                {
                    resolvedHonorario = detail.Precio;
                }
            }

            if (detail.MedicoResponsableId == null || detail.Honorario <= 0)
            {
                detail.AsignarMedicoResponsable(appointment.MedicoId, resolvedHonorario);
            }

            detail.MarcarRealizado(_currentUser?.UserId);

            if (_context.LogsAsignacionHonorario != null && medico != null)
            {
                var log = new LogAsignacionHonorario(
                    detail.Id,
                    detail.Descripcion,
                    HonorarioConstants.AccionAsignacionDefault,
                    new MedicoCambioAuditInfo(honorarioAnteriorId, medicoAnteriorNombre, appointment.MedicoId, medico.Nombre),
                    _currentUser?.UserId,
                    "Cita marcada como atendida");
                _context.LogsAsignacionHonorario.Add(log);
            }
        }
    }
}
