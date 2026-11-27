using System;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class SedeDto
    {
        public Guid Id { get; set; }
        public string Codigo { get; set; }
        public string Nombre { get; set; }
        public bool EsPrincipal { get; set; }
        public bool Activo { get; set; }
        public int? TipoIngresoId { get; set; }
        public string? TipoIngresoNombre { get; set; }
        public string? TipoIngresoCodigo { get; set; }
        public bool EsAreaAtencion { get; set; }
        public System.Collections.Generic.List<AreaClinicaDto> AreasClinicas { get; set; } = new System.Collections.Generic.List<AreaClinicaDto>();
    }
}
