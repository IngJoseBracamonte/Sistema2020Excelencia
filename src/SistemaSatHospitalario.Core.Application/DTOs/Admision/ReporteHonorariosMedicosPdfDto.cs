using System;
using System.Collections.Generic;
using System.Linq;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ReporteHonorariosMedicosPdfDto
    {
        public DateTime PeriodoDesde { get; set; }
        public DateTime PeriodoHasta { get; set; }
        public DateTime FechaEmision { get; set; } = DateTime.Now;
        public string? GeneradoPor { get; set; } = "Administración";
        public bool EsIndividual { get; set; }
        public string? MedicoNombreFiltro { get; set; }
        public List<DoctorHonorariumSummaryDto> Medicos { get; set; } = new();

        public int TotalMedicos => Medicos?.Count ?? 0;
        public int TotalServicios => Medicos?.Sum(m => m.CantidadServicios) ?? 0;
        public decimal TotalHonorariosAcumulados => Medicos?.Sum(m => m.TotalHonorarios) ?? 0m;
        public decimal PromedioPorServicio => TotalServicios > 0 ? TotalHonorariosAcumulados / TotalServicios : 0m;
    }
}

