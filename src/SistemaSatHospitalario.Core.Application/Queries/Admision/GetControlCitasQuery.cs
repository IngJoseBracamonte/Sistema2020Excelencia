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
            var localStart = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            var localEnd = localStart.AddDays(1);
            var cargaDesdeUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, TimeZoneInfo.Local);
            var cargaHastaUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, TimeZoneInfo.Local);
            
            // 1. Obtener todas las citas del día con sus relaciones base
            var citas = await _context.CitasMedicas
                .Include(c => c.Medico.Especialidad)
                .Include(c => c.CuentaServicio.TipoIngresoNav)
                .Where(c => c.HoraPautada.Date == date)
                .OrderBy(c => c.HoraPautada)
                .ThenBy(c => c.FechaRegistro)
                .ToListAsync(cancellationToken);

            // Los servicios con médico/honorario asignado también deben reflejarse aunque no creen una CitaMedica.
            var detallesAsignadosDelDia = await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Include(d => d.CuentaServicio)
                    .ThenInclude(c => c.TipoIngresoNav)
                .Include(d => d.MedicosResponsables)
                .Where(d => d.FechaCarga >= cargaDesdeUtc
                         && d.FechaCarga < cargaHastaUtc
                         && (d.MedicoResponsableId.HasValue || d.MedicosResponsables.Any()))
                .ToListAsync(cancellationToken);

            // 2. Obtener IDs de pacientes y cuentas para joins en memoria.
            var pacienteIds = citas.Select(c => c.PacienteId)
                .Concat(detallesAsignadosDelDia
                    .Where(d => d.CuentaServicio != null)
                    .Select(d => d.CuentaServicio.PacienteId))
                .Distinct()
                .ToList();
            var cuentaIds = citas.Select(c => c.CuentaServicioId)
                .Concat(detallesAsignadosDelDia.Select(d => d.CuentaServicioId))
                .Distinct()
                .ToList();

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

            var medicosAsignadosIds = detallesAsignadosDelDia
                .SelectMany(d => d.MedicosResponsables.Select(mr => mr.MedicoId)
                    .Concat(d.MedicoResponsableId.HasValue
                        ? new[] { d.MedicoResponsableId.Value }
                        : Array.Empty<Guid>()))
                .Distinct()
                .ToList();

            // Reutilizar los médicos ya incluidos en citas; cargar los demás para las asignaciones sin cita.
            var medicosAsignados = citas
                .Where(c => medicosAsignadosIds.Contains(c.MedicoId) && c.Medico != null)
                .Select(c => c.Medico!)
                .GroupBy(m => m.Id)
                .ToDictionary(g => g.Key, g => g.First());

            var medicosFaltantesIds = medicosAsignadosIds
                .Where(id => !medicosAsignados.ContainsKey(id))
                .ToList();

            if (medicosFaltantesIds.Count > 0 && _context.Medicos != null)
            {
                var medicosFaltantes = await _context.Medicos
                    .AsNoTracking()
                    .Include(m => m.Especialidad)
                    .Where(m => medicosFaltantesIds.Contains(m.Id))
                    .ToListAsync(cancellationToken);

                foreach (var medico in medicosFaltantes)
                    medicosAsignados[medico.Id] = medico;
            }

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

            foreach (var cita in citas)
            {
                if (!pacientes.TryGetValue(cita.PacienteId, out var paciente)) continue;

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
                    MedicoId = cita.MedicoId,
                    MedicoTelefono = cita.Medico.Telefono,
                    FormaPago = formaPago,
                    MontoUSD = montoTotal,
                    MontoHonorario = montoHonorario,
                    Estado = EstadoCitaConstants.ToLegacyString(cita.EstadoId),
                    Observaciones = cita.Comentario ?? "",
                    Turno = 0,
                    CuentaServicioId = cita.CuentaServicioId,
                    TipoIngreso = tipoIngreso,
                    EsProcedimientoQuirurgico = cuentasConCirugiaActiva.Contains(cita.CuentaServicioId),
                    EsServicioAsignado = false
                });
            }

            // Una relación médico-servicio con cita activa ya está representada por esa cita.
            // Si no existe cita para la cuenta/médico, añadir una fila informativa no cancelable.
            var citasActivasPorCuentaMedico = citas
                .Where(c => c.EstadoId != EstadoCitaConstants.CanceladaId)
                .Select(c => (c.CuentaServicioId, c.MedicoId))
                .ToHashSet();

            var serviciosPorCuentaMedico = new Dictionary<
                (Guid CuentaId, Guid MedicoId),
                List<(DetalleServicioCuenta Detalle, decimal Honorario, Guid RegistroId)>>();

            foreach (var detalle in detallesAsignadosDelDia)
            {
                var responsables = detalle.MedicosResponsables
                    .GroupBy(mr => mr.MedicoId)
                    .Select(g => (
                        MedicoId: g.Key,
                        Honorario: g.Sum(mr => mr.MontoHonorario),
                        RegistroId: g.First().Id))
                    .ToList();

                // Compatibilidad con asignaciones antiguas que solo persistieron MedicoResponsableId.
                if (detalle.MedicoResponsableId.HasValue
                    && !responsables.Any(r => r.MedicoId == detalle.MedicoResponsableId.Value))
                {
                    responsables.Add((
                        detalle.MedicoResponsableId.Value,
                        detalle.Honorario * detalle.Cantidad,
                        detalle.Id));
                }

                foreach (var responsable in responsables)
                {
                    var key = (detalle.CuentaServicioId, responsable.MedicoId);
                    if (citasActivasPorCuentaMedico.Contains(key))
                        continue;

                    if (!serviciosPorCuentaMedico.TryGetValue(key, out var registros))
                    {
                        registros = new List<(DetalleServicioCuenta Detalle, decimal Honorario, Guid RegistroId)>();
                        serviciosPorCuentaMedico[key] = registros;
                    }

                    registros.Add((detalle, responsable.Honorario, responsable.RegistroId));
                }
            }

            foreach (var asignacion in serviciosPorCuentaMedico)
            {
                var pacienteId = asignacion.Value[0].Detalle.CuentaServicio?.PacienteId ?? Guid.Empty;
                if (!pacientes.TryGetValue(pacienteId, out var paciente))
                    continue;
                if (!medicosAsignados.TryGetValue(asignacion.Key.MedicoId, out var medico))
                    continue;

                var registros = asignacion.Value;
                var primerDetalle = registros.OrderBy(r => r.Detalle.FechaCarga).First();
                var servicioDescripcion = string.Join(
                    " / ",
                    registros.Select(r => r.Detalle.Descripcion)
                        .Where(d => !string.IsNullOrWhiteSpace(d))
                        .Distinct(StringComparer.OrdinalIgnoreCase));

                var montoTotal = registros.Sum(r => r.Detalle.Precio * r.Detalle.Cantidad);
                var montoHonorario = registros.Sum(r => r.Honorario);
                var tipoIngreso = ObtenerTipoIngresoNombre(primerDetalle.Detalle.CuentaServicio);
                var formaPago = ObtenerFormaPago(
                    tipoIngreso,
                    primerDetalle.Detalle.CuentaServicio?.ConvenioId,
                    conveniosMap);

                var nombreNormalizado = servicioDescripcion.ToUpperInvariant();
                var esProcedimiento = nombreNormalizado.Contains("CIRUG")
                    || nombreNormalizado.Contains("QUIRURG")
                    || nombreNormalizado.Contains("PROCEDIM");

                result.Add(new ControlCitasDto
                {
                    Id = primerDetalle.RegistroId == Guid.Empty ? primerDetalle.Detalle.Id : primerDetalle.RegistroId,
                    Hora = VenezuelaTimeHelper.ToVenezuelaTime(primerDetalle.Detalle.FechaCarga),
                    PacienteNombre = paciente.NombreCorto,
                    PacienteCedula = paciente.CedulaPasaporte,
                    PacienteTelefono = paciente.TelefonoContact,
                    PacienteEdad = CalcularEdad(paciente.FechaNacimiento, today),
                    Especialidad = medico.Especialidad?.Nombre ?? "GENERAL",
                    Medico = medico.Nombre,
                    MedicoId = medico.Id,
                    MedicoTelefono = medico.Telefono,
                    FormaPago = formaPago,
                    MontoUSD = montoTotal,
                    MontoHonorario = montoHonorario,
                    Estado = "Asignado",
                    Observaciones = servicioDescripcion,
                    Turno = 0,
                    CuentaServicioId = asignacion.Key.CuentaId,
                    TipoIngreso = tipoIngreso,
                    EsProcedimientoQuirurgico = esProcedimiento || cuentasConCirugiaActiva.Contains(asignacion.Key.CuentaId),
                    EsServicioAsignado = true,
                    ServicioDescripcion = servicioDescripcion
                });
            }

            // Turnos consecutivos por médico en orden cronológico.
            var resultadoOrdenado = result
                .OrderBy(r => r.Hora)
                .ThenBy(r => r.Medico)
                .ToList();
            var turnosPorMedico = new Dictionary<Guid, int>();
            foreach (var item in resultadoOrdenado)
            {
                if (!item.MedicoId.HasValue) continue;
                turnosPorMedico.TryGetValue(item.MedicoId.Value, out var turno);
                item.Turno = turno + 1;
                turnosPorMedico[item.MedicoId.Value] = item.Turno;
            }

            return resultadoOrdenado;
        }

        private static int? CalcularEdad(DateTime? fechaNacimiento, DateTime hoy)
        {
            if (!fechaNacimiento.HasValue) return null;
            var edad = hoy.Year - fechaNacimiento.Value.Year;
            if (fechaNacimiento.Value.Date > hoy.AddYears(-edad)) edad--;
            return edad;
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
