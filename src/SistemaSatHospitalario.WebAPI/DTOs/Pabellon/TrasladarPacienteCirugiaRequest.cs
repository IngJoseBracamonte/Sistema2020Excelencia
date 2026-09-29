using System;

namespace SistemaSatHospitalario.WebAPI.DTOs.Pabellon
{
    public class TrasladarPacienteCirugiaRequest
    {
        public Guid SedeDestinoId { get; set; }
        public Guid AreaClinicaCamaId { get; set; }
        public string? Observacion { get; set; }
        public decimal? MontoEstanciaUsd { get; set; }
    }
}
