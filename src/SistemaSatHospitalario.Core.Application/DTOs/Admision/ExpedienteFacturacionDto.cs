using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ExpedienteFacturacionDto
    {
        public Guid Id { get; set; } // Detalle Id
        public DateTime Fecha { get; set; }
        public string PacienteNombre { get; set; }
        public string PacienteCedula { get; set; }
        public string PacienteTelefono { get; set; }
        public string Estudio { get; set; }
        public string TipoIngreso { get; set; } // Particular / Seguro
        public string SeguroNombre { get; set; }
        public string MetodoPago { get; set; }
        public decimal MontoUSD { get; set; }
        public decimal? CuentaMontoTotalUSD { get; set; }
        public decimal? CuentaMontoAbonadoUSD { get; set; }
        public decimal? CuentaSaldoPendienteUSD { get; set; }
        public string FacturadoPor { get; set; } // Nombre Real, Rol
        public string Estado { get; set; } // Pendiente / Facturado
        public string TipoServicio { get; set; } // RX, Tomografia, Laboratorio
        public Guid? CuentaPorCobrarId { get; set; }
        public string? QuienAutorizo { get; set; }
        public string? DoctorProcedimiento { get; set; }
        public string? InformacionAdicional { get; set; }
        public bool CompromisoGenerado { get; set; }
        public bool GarantiaGenerada { get; set; }
        public int? DiasLiquidar { get; set; }
        public int? Cuotas { get; set; }
        public DateTime? FechaCompromiso { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public DateTime? FechaNacimiento { get; set; }
        public string? ResponsableNombre { get; set; }
        public string? ResponsableCedula { get; set; }
        public string? ResponsableParentesco { get; set; }
        public string? ResponsableTelefono { get; set; }
        public string? ResponsableDireccion { get; set; }
    }
}
