using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Notifications;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Policies;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Common.Strategies
{
    public class ConsultationLoadingStrategy : IServiceLoadingStrategy
    {
        private readonly IBillingRepository _repository;
        private readonly IApplicationDbContext _context;
        private readonly IMediator _mediator;
        private readonly IServerTimeProvider? _serverTimeProvider;

        public ConsultationLoadingStrategy(
            IBillingRepository repository,
            IApplicationDbContext context,
            IMediator mediator,
            IServerTimeProvider? serverTimeProvider = null)
        {
            _repository = repository;
            _context = context;
            _mediator = mediator;
            _serverTimeProvider = serverTimeProvider;
        }

        public bool CanHandle(string tipoServicio, ServicioClinico? baseService)
        {
            if (baseService == null)
            {
                return EstadoConstants.EsConsulta(tipoServicio);
            }

            // El handler sincroniza RequiereInventario cuando detecta una BOM antes de elegir estrategia.
            return ServiceClassificationPolicy.EsConsultaMedica(
                baseService.Category,
                baseService.TipoServicio,
                baseService.TipoServicioId,
                tieneRecetaBom: false,
                requiereInventario: baseService.RequiereInventario);
        }

        public async Task ExecuteAsync(
            CargarServicioACuentaCommand request, 
            CuentaServicios cuenta, 
            PacienteAdmision paciente, 
            DetalleServicioCuenta detalle, 
            ServicioClinico? baseService, 
            CancellationToken cancellationToken)
        {
            Guid? citaAreaClinicaId = null;
            if (request.AreaClinicaId.HasValue && request.AreaClinicaId.Value != Guid.Empty)
            {
                var areaDirecta = await _context.AreasClinicas.FirstOrDefaultAsync(a => a.Id == request.AreaClinicaId.Value, cancellationToken);
                if (areaDirecta != null)
                {
                    citaAreaClinicaId = areaDirecta.Id;
                }
                else
                {
                    var areaSede = await _context.AreasClinicas.FirstOrDefaultAsync(a => a.SedeId == request.AreaClinicaId.Value, cancellationToken);
                    citaAreaClinicaId = areaSede?.Id;
                }
            }

            if (!citaAreaClinicaId.HasValue && !string.IsNullOrEmpty(request.OrigenCarga) && request.OrigenCarga.StartsWith("ENFERMERIA", StringComparison.OrdinalIgnoreCase))
            {
                var areaEnf = await _context.AreasClinicas.FirstOrDefaultAsync(a => a.Codigo == "ENFERMERIA", cancellationToken);
                if (areaEnf == null)
                {
                    areaEnf = new AreaClinica(SeedConstants.SedeId_Principal, "ENFERMERIA", "Enfermería");
                    _context.AreasClinicas.Add(areaEnf);
                    await _context.SaveChangesAsync(cancellationToken);
                }
                citaAreaClinicaId = areaEnf.Id;
            }

            if (!citaAreaClinicaId.HasValue && cuenta.AreaClinicaId.HasValue && await _context.AreasClinicas.AnyAsync(a => a.Id == cuenta.AreaClinicaId.Value, cancellationToken))
            {
                citaAreaClinicaId = cuenta.AreaClinicaId;
            }

            DateTime? horaCitaRegistrada = null;

            // Flujo unificado: con HoraCita explícita (compatibilidad) o por orden de llegada (HoraCita == null)
            if (request.MedicoId.HasValue && request.MedicoId.Value != Guid.Empty)
            {
                if (await ExisteCitaActivaEnCuentaAsync(_context, cuenta.Id, request.MedicoId.Value, cancellationToken))
                {
                    return;
                }

                var horaFinal = await ResolverHoraCitaAsync(request.MedicoId.Value, request.HoraCita, cancellationToken);
                horaCitaRegistrada = horaFinal;
                var comentario = ResolverComentarioCita(request.Comentario, request.HoraCita.HasValue, request.OrigenCarga);

                var cita = new CitaMedica(request.MedicoId.Value, paciente.Id, cuenta.Id, horaFinal, comentario, citaAreaClinicaId);
                await _repository.AgregarCitaMedicaAsync(cita, cancellationToken);
            }
            else if (request.TipoIngreso == EstadoConstants.Particular || request.TipoIngreso == EstadoConstants.Seguro)
            {
                throw new InvalidOperationException("Los servicios de consulta requieren asignación de Médico.");
            }

            // Notificación MediatR desacoplada
            string nombrePaciente = paciente.NombreCompleto ?? paciente.NombreCorto ?? "Paciente Desconocido";
            string areaOrigen = request.OrigenCarga ?? cuenta.TipoIngresoNav?.Nombre ?? request.TipoIngreso ?? "General";
            var notification = new ServicioCargadoNotification(new ServicioCargadoParams(
                "CONSULTA",
                request.OrigenCarga ?? request.TipoIngreso,
                paciente.Id,
                nombrePaciente,
                areaOrigen,
                request.Descripcion,
                request.MedicoId,
                horaCitaRegistrada
            ));

            await _mediator.Publish(notification, cancellationToken);
        }

        private async Task<DateTime> ResolverHoraCitaAsync(
            Guid medicoId,
            DateTime? horaSolicitada,
            CancellationToken cancellationToken)
        {
            if (horaSolicitada.HasValue)
            {
                var horaNormalizada = new DateTime(
                    horaSolicitada.Value.Year, horaSolicitada.Value.Month, horaSolicitada.Value.Day,
                    horaSolicitada.Value.Hour, horaSolicitada.Value.Minute, 0,
                    DateTimeKind.Unspecified);

                while (await ExisteCitaEnHorarioAsync(_context, _repository, medicoId, horaNormalizada, cancellationToken))
                {
                    horaNormalizada = horaNormalizada.AddMinutes(1);
                }

                return horaNormalizada;
            }

            var ahora = _serverTimeProvider == null
                ? VenezuelaTimeHelper.Now()
                : await _serverTimeProvider.GetNowAsync(cancellationToken);
            var horaLlegada = new DateTime(
                ahora.Year, ahora.Month, ahora.Day,
                ahora.Hour, ahora.Minute, ahora.Second,
                DateTimeKind.Unspecified);

            while (await ExisteCitaEnHorarioAsync(_context, _repository, medicoId, horaLlegada, cancellationToken))
            {
                horaLlegada = horaLlegada.AddSeconds(1);
            }

            return horaLlegada;
        }

        private static string? ResolverComentarioCita(string? comentario, bool tieneHoraSolicitada, string? origenCarga)
        {
            if (!string.IsNullOrWhiteSpace(comentario))
            {
                return comentario.Trim();
            }

            if (tieneHoraSolicitada)
            {
                return comentario;
            }

            return !string.IsNullOrEmpty(origenCarga)
                ? "Atención Interna / Por Demanda"
                : "Orden de llegada";
        }

        /// <summary>
        /// Verifica tanto en memoria (ChangeTracker sin guardar) como en BD si ya existe una cita activa para la misma cuenta y médico.
        /// </summary>
        internal static async Task<bool> ExisteCitaActivaEnCuentaAsync(
            IApplicationDbContext context,
            Guid cuentaId,
            Guid medicoId,
            CancellationToken cancellationToken)
        {
            bool existeLocal = TieneCitaLocalEnMemoria(context, c =>
                c.CuentaServicioId == cuentaId
                && c.MedicoId == medicoId
                && c.EstadoId != EstadoCitaConstants.CanceladaId);

            if (existeLocal)
            {
                return true;
            }

            return await context.CitasMedicas.AnyAsync(
                c => c.CuentaServicioId == cuentaId
                  && c.MedicoId == medicoId
                  && c.EstadoId != EstadoCitaConstants.CanceladaId,
                cancellationToken);
        }

        /// <summary>
        /// Verifica colisión horaria del médico tanto en memoria (citas aún no persistidas en la misma unidad de trabajo) como en BD.
        /// </summary>
        internal static async Task<bool> ExisteCitaEnHorarioAsync(
            IApplicationDbContext context,
            IBillingRepository repository,
            Guid medicoId,
            DateTime horaNormalizada,
            CancellationToken cancellationToken)
        {
            bool existeLocal = TieneCitaLocalEnMemoria(context, c =>
                c.MedicoId == medicoId
                && c.HoraPautada == horaNormalizada
                && c.EstadoId != EstadoCitaConstants.CanceladaId);

            if (existeLocal)
            {
                return true;
            }

            return await repository.ExisteCitaSimultaneaAsync(medicoId, horaNormalizada, cancellationToken);
        }

        private static bool TieneCitaLocalEnMemoria(IApplicationDbContext context, Func<CitaMedica, bool> predicate)
        {
            return context.ChangeTracker != null && context.ChangeTracker
                .Entries<CitaMedica>()
                .Any(e => e.State != EntityState.Deleted
                       && e.State != EntityState.Detached
                       && predicate(e.Entity));
        }
    }
}
