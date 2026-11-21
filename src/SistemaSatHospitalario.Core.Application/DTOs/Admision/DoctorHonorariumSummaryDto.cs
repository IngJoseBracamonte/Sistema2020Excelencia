using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class DoctorHonorariumSummaryDto
    {
        public Guid MedicoId { get; set; }
        public string MedicoNombre { get; set; } = string.Empty;
        public string Especialidad { get; set; } = string.Empty;
        public int CantidadServicios { get; set; }
        public decimal TotalHonorarios { get; set; }
        public List<HonorarioDesgloseCategoriaDto> Desglose { get; set; } = new();
        public List<HonorarioServicioDetalleDto> Detalles { get; set; } = new();
    }

    public class HonorarioDesgloseCategoriaDto
    {
        public string Categoria { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public decimal Total { get; set; }
    }

    public class HonorarioServicioDetalleDto
    {
        public Guid DetalleId { get; set; }
        public DateTime Fecha { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public string Categoria { get; set; } = string.Empty;
        public decimal PrecioServicio { get; set; }
        public decimal Cantidad { get; set; }
        public decimal MontoHonorario { get; set; }
    }
}
