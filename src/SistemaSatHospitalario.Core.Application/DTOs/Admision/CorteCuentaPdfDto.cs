using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class CorteCuentaPdfDto
    {
        public Guid CuentaId { get; set; }
        public string NumeroCorte { get; set; } = string.Empty;
        public DateTime FechaEmision { get; set; } = DateTime.Now;
        public DateTime FechaIngreso { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string? PacienteEdad { get; set; }
        public string TipoIngreso { get; set; } = string.Empty;
        public string UbicacionCama { get; set; } = string.Empty;
        public string MedicoTratante { get; set; } = string.Empty;
        public string Diagnostico { get; set; } = string.Empty;
        public string ConvenioSeguro { get; set; } = "PARTICULAR";
        public string? ResponsableNombre { get; set; }
        public string? ResponsableCedula { get; set; }
        public string? ResponsableTelefono { get; set; }
        public string? ResponsableRelacion { get; set; }

        public decimal TasaBcv { get; set; }
        public decimal SubtotalServiciosUSD { get; set; }
        public decimal CortesiasUSD { get; set; }
        public decimal TotalNetoUSD { get; set; }
        public decimal TotalAbonadoUSD { get; set; }
        public decimal SaldoPendienteUSD { get; set; }

        public decimal SubtotalServiciosBS { get; set; }
        public decimal CortesiasBS { get; set; }
        public decimal TotalNetoBS { get; set; }
        public decimal TotalAbonadoBS { get; set; }
        public decimal SaldoPendienteBS { get; set; }

        public List<CorteCuentaItemDto> Items { get; set; } = new();
        public List<CorteCuentaPagoDto> Pagos { get; set; } = new();
    }

    public class CorteCuentaItemDto
    {
        public string Rubro { get; set; } = "Servicios Médicos / Consultas";
        public string Descripcion { get; set; } = string.Empty;
        public decimal Cantidad { get; set; }
        public decimal PrecioUnitarioUSD { get; set; }
        public decimal SubtotalUSD { get; set; }
        public decimal PrecioUnitarioBS { get; set; }
        public decimal SubtotalBS { get; set; }
        public bool EsCortesia { get; set; }
        public DateTime FechaCarga { get; set; }
        public string? MedicoNombre { get; set; }
        public string? AreaOrigen { get; set; }
    }

    public class CorteCuentaPagoDto
    {
        public DateTime Fecha { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public decimal MontoUSD { get; set; }
        public decimal MontoBS { get; set; }
    }
}
