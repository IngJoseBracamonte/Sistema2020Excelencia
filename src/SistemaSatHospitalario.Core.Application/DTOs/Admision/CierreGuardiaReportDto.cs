using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class CierreGuardiaReportDto
    {
        public DateTime FechaReporte { get; set; }
        public string ResponsableGuardia { get; set; } = string.Empty;
        public string Ventana { get; set; } = string.Empty;
        public decimal TotalDivisasUsd { get; set; }
        public decimal TotalPuntoVentaBs { get; set; }
        public decimal TotalPagoMovilBs { get; set; }
        public decimal TotalCompromisoPagoUsd { get; set; }
        public decimal TotalConsumoPersonalBs { get; set; }
        public decimal TotalFacturadoSeguroBs { get; set; }
        public decimal TotalTransferenciaBs { get; set; }
        public decimal TotalZelleUsd { get; set; }
        public decimal TotalBiopagoBs { get; set; }
        public decimal TotalBinanceUsd { get; set; }
        public List<CierreGuardiaMetodoTotalDto> MetodosDinamicos { get; set; } = new();
        public List<CierreGuardiaDetalleDto> Detalles { get; set; } = new();
    }

    public class CierreGuardiaMetodoTotalDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string MonedaCodigo { get; set; } = "VES";
        public decimal Total { get; set; }
    }

    public class CierreGuardiaDetalleDto
    {
        public DateTime Hora { get; set; }
        public string NombrePaciente { get; set; } = string.Empty;
        public string Cedula { get; set; } = string.Empty;
        public string Servicio { get; set; } = string.Empty;
        public string Medico { get; set; } = string.Empty;
        public string MetodoConvenio { get; set; } = string.Empty;
        public decimal MontoUsd { get; set; }
        public decimal MontoBs { get; set; }
        public string ReferenciaObservacion { get; set; } = string.Empty;
    }
}
