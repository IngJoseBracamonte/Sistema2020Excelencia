using System;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ResponsableIngresoDto
    {
        public Guid? Id { get; set; }
        public Guid? CuentaServicioId { get; set; }
        public string NombresApellidos { get; set; } = string.Empty;
        public string CedulaPasaporte { get; set; } = string.Empty;
        public string Parentesco { get; set; } = string.Empty;
        public string TelefonoPrincipal { get; set; } = string.Empty;
        public string? TelefonoSecundario { get; set; }
        public string? DireccionHabitacion { get; set; }
        public bool EsGaranteFinanciero { get; set; } = true;
        public bool EsContactoEmergencia { get; set; } = true;
    }
}
