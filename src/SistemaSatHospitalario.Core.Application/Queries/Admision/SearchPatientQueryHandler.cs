using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class SearchPatientQueryHandler : IRequestHandler<SearchPatientQuery, List<PatientDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly ILegacyLabRepository _legacyRepository;
        private readonly ILogger<SearchPatientQueryHandler> _logger;

        public SearchPatientQueryHandler(IApplicationDbContext context, ILegacyLabRepository legacyRepository, ILogger<SearchPatientQueryHandler> logger)
        {
            _context = context;
            _legacyRepository = legacyRepository;
            _logger = logger;
        }

        public async Task<List<PatientDto>> Handle(SearchPatientQuery request, CancellationToken cancellationToken)
        {
            var results = new List<PatientDto>();
            var term = request.SearchTerm?.Trim() ?? "";
            
            if (string.IsNullOrEmpty(term)) return results;

            // EXCLUSIVIDAD LEGACY: Según requerimiento Corporativo Pachón Pro, 
            // no se busca en el sistema nativo para evitar duplicidad o colisión de Cédulas.
            try
            {
                var legacyPatients = await _legacyRepository.SearchPatientsLimitedAsync(term, cancellationToken);
                
                // V11.0: Recuperamos mapeos existents para vinculación inmediata
                var legacyIds = legacyPatients.Select(p => p.IdPersona).ToList();
                var nativeMappings = await _context.PacientesAdmision
                    .AsNoTracking()
                    .Where(p => p.IdPacienteLegacy.HasValue && legacyIds.Contains(p.IdPacienteLegacy.Value))
                    .Select(p => new { p.IdPacienteLegacy, p.Id })
                    .ToDictionaryAsync(p => p.IdPacienteLegacy!.Value, p => p.Id, cancellationToken);

                bool changes = false;
                foreach (var p in legacyPatients)
                {
                    Guid nativeId = Guid.Empty;
                    
                    if (nativeMappings.ContainsKey(p.IdPersona))
                    {
                        nativeId = nativeMappings[p.IdPersona];
                    }
                    else 
                    {
                        // Evitar Duplicación por Cédula/Pasaporte si ya está registrado en local
                        var existingLocal = await _context.PacientesAdmision
                            .FirstOrDefaultAsync(pat => pat.CedulaPasaporte == p.Cedula, cancellationToken);

                        if (existingLocal != null)
                        {
                            nativeId = existingLocal.Id;
                            if (!existingLocal.IdPacienteLegacy.HasValue || existingLocal.IdPacienteLegacy != p.IdPersona)
                            {
                                existingLocal.VincularLegacy(p.IdPersona);
                                _context.PacientesAdmision.Update(existingLocal);
                                changes = true;
                            }
                        }
                        else
                        {
                            // AUTOMATIC ONBOARDING (V11.8 Requirement)
                            // Si no existe localmente, lo creamos de inmediato para garantizar consistencia GUID
                            var fullName = $"{p.Nombre} {p.Apellidos}".Trim();
                            var mainPhone = !string.IsNullOrEmpty(p.Celular) ? p.Celular : p.Telefono;
                            
                            DateTime? dob = null;
                            if (DateTime.TryParse(p.Fecha, CultureInfo.InvariantCulture, out var parsedDob)) dob = parsedDob;

                            var newNativePatient = new PacienteAdmision(p.Cedula, fullName, mainPhone ?? "", p.IdPersona, dob, p.Direccion);
                            await _context.PacientesAdmision.AddAsync(newNativePatient, cancellationToken);
                            nativeId = newNativePatient.Id;
                            changes = true;
                        }
                    }

                    results.Add(new PatientDto
                    {
                        Id = nativeId,
                        IdPacienteLegacy = p.IdPersona,
                        Cedula = p.Cedula,
                        Nombre = p.Nombre,
                        Apellidos = p.Apellidos,
                        Sexo = p.Sexo,
                        Correo = p.Correo ?? "",
                        TipoCorreo = p.TipoCorreo ?? "",
                        Celular = p.Celular ?? "",
                        CodigoCelular = !string.IsNullOrWhiteSpace(p.CodigoCelular) ? p.CodigoCelular : "0414",
                        Telefono = p.Telefono ?? "",
                        CodigoTelefono = !string.IsNullOrWhiteSpace(p.CodigoTelefono) ? p.CodigoTelefono : "0273",
                        FechaNacimiento = p.Fecha ?? "",
                        Direccion = p.Direccion ?? "",
                        Source = "Legacy",
                        EsLegacy = true
                    });
                }

                if (changes) {
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError(ex, "[LEGACY SEARCH ERROR] {Message}", ex.Message);
            }

            // 2. Búsqueda en Sistema Nativo (PacientesAdmision) para garantizar que pacientes registrados
            // o ingresados en el sistema moderno siempre sean encontrados por Cédula o Nombre.
            try
            {
                var existingCedulas = results.Select(r => r.Cedula).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var existingIds = results.Select(r => r.Id).ToHashSet();

                var cleanTerm = term.Replace(".", "").Replace("-", "").Trim();

                var nativeQuery = _context.PacientesAdmision.AsNoTracking();
                if (!string.IsNullOrEmpty(cleanTerm) && cleanTerm != term)
                {
                    nativeQuery = nativeQuery.Where(p =>
                        p.CedulaPasaporte.Contains(term) ||
                        p.CedulaPasaporte.Contains(cleanTerm) ||
                        p.NombreCorto.Contains(term));
                }
                else
                {
                    nativeQuery = nativeQuery.Where(p =>
                        p.CedulaPasaporte.Contains(term) ||
                        p.NombreCorto.Contains(term));
                }

                var nativePatients = await nativeQuery
                    .OrderBy(p => p.NombreCorto)
                    .Take(20)
                    .ToListAsync(cancellationToken);

                foreach (var np in nativePatients)
                {
                    if (existingCedulas.Contains(np.CedulaPasaporte) || existingIds.Contains(np.Id))
                    {
                        continue;
                    }

                    var telFormateado = TelefonoVenezolanoHelper.Formatear(np.TelefonoContact);
                    var codCel = "0414";
                    var numCel = np.TelefonoContact ?? "";
                    if (telFormateado.Contains('-'))
                    {
                        var parts = telFormateado.Split('-');
                        codCel = parts[0];
                        numCel = parts[1];
                    }

                    results.Add(new PatientDto
                    {
                        Id = np.Id,
                        IdPacienteLegacy = np.IdPacienteLegacy,
                        Cedula = np.CedulaPasaporte,
                        Nombre = np.NombreCorto,
                        Apellidos = "",
                        Sexo = "ND",
                        Correo = "",
                        TipoCorreo = "",
                        Celular = numCel,
                        CodigoCelular = codCel,
                        Telefono = numCel,
                        CodigoTelefono = "0273",
                        FechaNacimiento = np.FechaNacimiento?.ToString("yyyy-MM-dd") ?? "",
                        Direccion = np.Direccion ?? "",
                        Source = "Nativo",
                        EsLegacy = np.IdPacienteLegacy.HasValue
                    });
                }
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError(ex, "[NATIVE PATIENT SEARCH ERROR] {Message}", ex.Message);
            }

            return results;
        }
    }
}
