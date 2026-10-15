using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public static class CirugiaMappingExtensions
    {
        public static UbicacionPacienteDto MapearUbicacion(this CuentaServicios? cuenta, string? sedeFallback = null, string? salaQuirofanoFallback = null)
        {
            var areaNombre = cuenta?.AreaClinica?.Nombre ?? (!string.IsNullOrWhiteSpace(sedeFallback) ? sedeFallback : "Sin Asignar");
            var camaNombre = cuenta?.CamaRetenida != null
                ? cuenta.CamaRetenida.Nombre
                : (!string.IsNullOrWhiteSpace(cuenta?.SubAreaClinica) 
                    ? cuenta.SubAreaClinica 
                    : (!string.IsNullOrWhiteSpace(salaQuirofanoFallback) ? salaQuirofanoFallback : "Sin Cama"));

            string ubicacionFormateada;
            if (cuenta?.CamaRetenida != null)
            {
                ubicacionFormateada = $"{areaNombre} - {cuenta.CamaRetenida.Nombre}";
            }
            else if (!string.IsNullOrWhiteSpace(sedeFallback) && !string.IsNullOrWhiteSpace(camaNombre) && camaNombre != "Sin Cama")
            {
                ubicacionFormateada = $"{sedeFallback} - {camaNombre}";
            }
            else if (!string.IsNullOrWhiteSpace(cuenta?.SubAreaClinica))
            {
                ubicacionFormateada = cuenta.SubAreaClinica;
            }
            else
            {
                ubicacionFormateada = areaNombre;
            }

            return new UbicacionPacienteDto
            {
                AreaClinicaId = cuenta?.AreaClinicaId,
                AreaClinicaNombre = areaNombre,
                CamaId = cuenta?.CamaRetenidaId,
                CamaNombre = camaNombre,
                CamaCodigo = cuenta?.CamaRetenida?.Codigo ?? string.Empty,
                DescripcionCompleta = ubicacionFormateada
            };
        }

        public static TipoIngresoCoberturaDto MapearIngresoCobertura(this CuentaServicios? cuenta)
        {
            var convenioId = cuenta?.ConvenioId;
            var tieneConvenio = convenioId.HasValue && convenioId.Value > 0;

            return new TipoIngresoCoberturaDto
            {
                Tipo = cuenta?.TipoIngresoNav?.Nombre ?? "Hospitalizacion",
                ConvenioId = convenioId,
                ConvenioNombre = cuenta?.Convenio?.Nombre,
                EsAsegurado = tieneConvenio
            };
        }

        public static T MapearOrdenCirugiaBase<T>(this OrdenCirugia o, T dto) where T : OrdenCirugiaDto
        {
            dto.Id = o.Id;
            dto.CuentaServicioId = o.CuentaServicioId;
            dto.PacienteId = o.PacienteId;
            dto.PacienteNombre = o.Paciente?.NombreCorto ?? string.Empty;
            dto.PacienteCedula = o.Paciente?.CedulaPasaporte ?? string.Empty;
            dto.DescripcionCirugia = o.DescripcionCirugia;
            dto.PrecioBaseUsd = o.PrecioBaseUsd;
            dto.MedicoId = o.MedicoId;
            dto.MedicoNombre = o.Medico?.Nombre ?? string.Empty;
            dto.FechaHoraProgramada = o.FechaHoraProgramada;
            dto.Estado = o.Estado;
            dto.MotivoCancelacion = o.MotivoCancelacion;
            dto.FechaCreacion = o.FechaCreacion;
            dto.Requisitos = o.Requisitos != null ? o.Requisitos.Select(r => new OrdenCirugiaRequisitoDto
            {
                Id = r.Id,
                RequisitoCirugiaId = r.RequisitoCirugiaId,
                Nombre = r.RequisitoCirugia?.Nombre ?? string.Empty,
                Descripcion = r.RequisitoCirugia?.Descripcion ?? string.Empty,
                Cumplido = r.Cumplido,
                FechaVerificacion = r.FechaVerificacion,
                VerificadoPor = r.VerificadoPor
            }).ToList() : new List<OrdenCirugiaRequisitoDto>();
            dto.HistorialObservaciones = o.HistorialObservaciones != null ? o.HistorialObservaciones.Select(h => new CirugiaObservacionHistorialDto
            {
                Id = h.Id,
                Observacion = h.Observacion,
                Tipo = h.Tipo.ToString(),
                FechaRegistro = h.FechaRegistro,
                UsuarioRegistroId = h.UsuarioRegistroId,
            }).OrderByDescending(h => h.FechaRegistro).ToList() : new List<CirugiaObservacionHistorialDto>();

            return dto;
        }

        public static async Task ResolverNombresUsuariosHistorialAsync(
            IEnumerable<OrdenCirugiaDto> ordenes,
            IIdentityService identityService)
        {
            var historiales = ordenes.SelectMany(o => o.HistorialObservaciones).ToList();
            if (historiales.Count == 0) return;

            var userIds = historiales
                .Where(h => h.UsuarioRegistroId.HasValue)
                .Select(h => h.UsuarioRegistroId!.Value)
                .Distinct()
                .ToHashSet();

            if (userIds.Count == 0) return;

            var users = await identityService.GetUsersAsync();
            var userMap = users.Where(u => userIds.Contains(u.Id))
                .ToDictionary(u => u.Id, u => !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.Username);

            foreach (var h in historiales)
            {
                if (h.UsuarioRegistroId.HasValue && userMap.TryGetValue(h.UsuarioRegistroId.Value, out var nombre))
                {
                    h.UsuarioRegistroNombre = nombre;
                }
            }
        }
    }
}
