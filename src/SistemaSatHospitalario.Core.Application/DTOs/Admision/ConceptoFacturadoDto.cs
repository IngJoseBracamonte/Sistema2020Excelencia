using System;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ConceptoFacturadoDto
    {
        public string Descripcion { get; set; } = string.Empty;
        public decimal MontoBase { get; set; }
        public bool MostrarEnCompromiso { get; set; } = false;
        public Guid? AreaClinicaId { get; set; }
        public string? AreaOrigen { get; set; }
    }
}
