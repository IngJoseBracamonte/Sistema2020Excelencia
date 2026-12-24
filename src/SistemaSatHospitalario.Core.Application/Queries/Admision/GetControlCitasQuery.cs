using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetControlCitasQuery : IRequest<List<ControlCitasDto>>
    {
        public DateTime? Date { get; set; }
        public string? SectorName { get; set; } // Opcional: Filtrar por Especialidad o Medico
    }

    public class GetControlCitasQueryHandler : IRequestHandler<GetControlCitasQuery, List<ControlCitasDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IServerTimeProvider? _serverTimeProvider;

        public GetControlCitasQueryHandler(
            IApplicationDbContext context,
            IServerTimeProvider? serverTimeProvider = null)
        {
            _context = context;
            _serverTimeProvider = serverTimeProvider;
        }

        public async Task<List<ControlCitasDto>> Handle(GetControlCitasQuery request, CancellationToken cancellationToken)
        {
            var serverNow = _serverTimeProvider == null
                ? VenezuelaTimeHelper.Now()
                : await _serverTimeProvider.GetNowAsync(cancellationToken);
            var date = (request.Date ?? serverNow).Date;
            var today = serverNow.Date;
            
            // 1. Obtener todas las citas del día con sus relaciones base
            var citas = await _context.CitasMedicas
                .Include(c => c.Medico.Especialidad)
                .Include(c => c.CuentaServicio.TipoIngresoNav)
                .Where(c => c.HoraPautada.Date == date)
                .OrderBy(c => c.HoraPautada)
                .ThenBy(c => c.FechaRegistro)
                .ToListAsync(cancellationToken);

            // 2. Obtener IDs de pacientes y cuentas para joins en memoria (más eficiente que joins complejos en DB para este volumen)
            var pacienteIds = citas.Select(c => c.PacienteId).Distinct().ToList();
            var cuentaIds = citas.Select(c => c.CuentaServicioId).Distinct().ToList();

            // Clasificar procedimientos quirúrgicos por cuenta, sin consultas N+1.
            // Solo se consideran órdenes activas; las canceladas/finalizadas no deben aparecer como pendientes.
            var cuentasConCirugiaActiva = _context.OrdenesCirugia != null && cuentaIds.Count > 0
                ? await _context.OrdenesCirugia
                    .AsNoTracking()
                    .Where(o => cuentaIds.Contains(o.CuentaServicioId) &&
                        (o.Estado == EstadoCirugiaConstants.Programada ||
                         o.Estado == EstadoCirugiaConstants.EnEspera ||
                         o.Estado == EstadoCirugiaConstants.EnCirugia))
                    .Select(o => o.CuentaServicioId)
                    .Distinct()
                    .ToHashSetAsync(cancellationToken)
                : new HashSet<Guid>();

            var pacientes = await _context.PacientesAdmision
                .Where(p => pacienteIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);

            // Obtener los detalles correspondientes a consultas/servicios médicos y sus médicos responsables
            var detallesConsultas = await _context.DetallesServicioCuenta
                .Include(d => d.MedicosResponsables)
                .Where(d => cuentaIds.Contains(d.CuentaServicioId) &&
                           (d.TipoServicioId == TipoServicioConstants.Medico || d.MedicoResponsableId != null || d.MedicosResponsables.Any()))
                .ToListAsync(cancellationToken);

            var conveniosMap = await _context.SegurosConvenios
                .ToDictionaryAsync(s => s.Id, s => s.Nombre, cancellationToken);

            // 3. Mapeo con lógica de Turnos (Agrupado por Medico)
            var result = new List<ControlCitasDto>();
            var turnosContador = new Dictionary<Guid, int>(); // MedicoId -> UltimoTurno

            foreach (var cita in citas)
            {
                if (!pacientes.TryGetValue(cita.PacienteId, out var paciente)) continue;

                // Incrementar turno para este médico
                if (!turnosContador.ContainsKey(cita.MedicoId)) turnosContador[cita.MedicoId] = 0;
                turnosContador[cita.MedicoId]++;

                int? edad = null;
                if (paciente.FechaNacimiento.HasValue)
                {
                    edad = today.Year - paciente.FechaNacimiento.Value.Year;
                    if (paciente.FechaNacimiento.Value.Date > today.AddYears(-edad.Value)) edad--;
                }

                // Filtrar los detalles de servicio que correspondan específicamente a este médico en esta cuenta
                // Prioridad 1: asignación directa por MedicoResponsableId o MedicosResponsables (evita mezclar otros servicios sin médico)
                var exactMatches = detallesConsultas
                    .Where(d => d.CuentaServicioId == cita.CuentaServicioId &&
                               (d.MedicoResponsableId == cita.MedicoId ||
                                (d.MedicosResponsables != null && d.MedicosResponsables.Any(mr => mr.MedicoId == cita.MedicoId))))
                    .ToList();

                var matchingDetails = exactMatches.Count > 0
                    ? exactMatches
                    : detallesConsultas
                        .Where(d => d.CuentaServicioId == cita.CuentaServicioId &&
                                   !d.MedicoResponsableId.HasValue &&
                                   (d.MedicosResponsables == null || !d.MedicosResponsables.Any()) &&
                                   d.TipoServicioId == TipoServicioConstants.Medico)
                        .ToList();

                if (matchingDetails.Count == 0)
                {
                    matchingDetails = detallesConsultas
                        .Where(d => d.CuentaServicioId == cita.CuentaServicioId && d.TipoServicioId == TipoServicioConstants.Medico)
                        .ToList();
                }

                decimal montoTotal = matchingDetails.Sum(x => x.Precio * x.Cantidad);
                decimal medicoBase = cita.Medico?.HonorarioBase ?? 0m;
                decimal montoHonorario = matchingDetails.Count > 0
                    ? matchingDetails.Sum(x =>
                    {
                        var asignadoMulti = x.MedicosResponsables?
                            .Where(mr => mr.MedicoId == cita.MedicoId)
                            .Sum(mr => mr.MontoHonorario) ?? 0m;
                        if (asignadoMulti > 0m) return asignadoMulti;

                        decimal unitHonorario = x.Honorario > 0m
                            ? x.Honorario
                            : (medicoBase > 0m ? medicoBase : x.Precio);
                        return unitHonorario * x.Cantidad;
                    })
                    : medicoBase;
                
                string tipoIngreso = ObtenerTipoIngresoNombre(cita.CuentaServicio);
                string formaPago = ObtenerFormaPago(tipoIngreso, cita.CuentaServicio?.ConvenioId, conveniosMap);

                result.Add(new ControlCitasDto
                {
                    Id = cita.Id,
                    Hora = cita.HoraPautada,
                    PacienteNombre = paciente.NombreCorto,
                    PacienteCedula = paciente.CedulaPasaporte,
                    PacienteTelefono = paciente.TelefonoContact,
                    PacienteEdad = edad,
                    Especialidad = cita.Medico.Especialidad.Nombre,
                    Medico = cita.Medico.Nombre,
                    MedicoTelefono = cita.Medico.Telefono,
                    FormaPago = formaPago,
                    MontoUSD = montoTotal,
                    MontoHonorario = montoHonorario,
                    Estado = EstadoCitaConstants.ToLegacyString(cita.EstadoId),
                    Observaciones = cita.Comentario ?? "",
                    Turno = turnosContador[cita.MedicoId],
                    CuentaServicioId = cita.CuentaServicioId,
                    TipoIngreso = tipoIngreso,
                    EsProcedimientoQuirurgico = cuentasConCirugiaActiva.Contains(cita.CuentaServicioId)
                });
            }

            return result;
        }

        private static string ObtenerTipoIngresoNombre(CuentaServicios? cuenta)
        {
            if (!string.IsNullOrWhiteSpace(cuenta?.TipoIngresoNav?.Nombre))
                return cuenta.TipoIngresoNav.Nombre.Trim();

            int tipoIngresoId = cuenta?.TipoIngresoId ?? TipoIngresoConstants.ParticularId;
            return TipoIngresoConstants.ToLegacyString(tipoIngresoId);
        }

        private static string ObtenerFormaPago(
            string tipoIngreso,
            int? convenioId,
            IReadOnlyDictionary<int, string> conveniosMap)
        {
            string? convenioNombre = null;
            if (convenioId.HasValue &&
                conveniosMap.TryGetValue(convenioId.Value, out var nombreConvenio) &&
                !string.IsNullOrWhiteSpace(nombreConvenio))
            {
                convenioNombre = nombreConvenio.Trim();
            }

            if (string.Equals(tipoIngreso, EstadoConstants.Seguro, StringComparison.OrdinalIgnoreCase))
                return convenioNombre ?? "SEGURO";

            if (string.Equals(tipoIngreso, EstadoConstants.Hospitalizacion, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tipoIngreso, "Hospitalización", StringComparison.OrdinalIgnoreCase))
            {
                return AgregarConvenio("HOSPITALIZACIÓN", convenioNombre);
            }

            if (string.Equals(tipoIngreso, EstadoConstants.Emergencia, StringComparison.OrdinalIgnoreCase))
                return AgregarConvenio("EMERGENCIA", convenioNombre);

            if (string.Equals(tipoIngreso, EstadoConstants.UCI, StringComparison.OrdinalIgnoreCase))
                return AgregarConvenio("UCI", convenioNombre);

            if (string.Equals(tipoIngreso, EstadoConstants.Particular, StringComparison.OrdinalIgnoreCase))
                return "PARTICULAR";

            return string.IsNullOrWhiteSpace(tipoIngreso)
                ? "PARTICULAR"
                : tipoIngreso.Trim().ToUpperInvariant();
        }

        private static string AgregarConvenio(string tipoIngreso, string? convenioNombre)
        {
            return string.IsNullOrWhiteSpace(convenioNombre)
                ? tipoIngreso
                : $"{tipoIngreso} / {convenioNombre}";
        }
    }
}
