using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class AbonoReconocidoCompromisoDto
    {
        public DateTime FechaPago { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string? Referencia { get; set; }
        public decimal MontoEquivalenteUSD { get; set; }
    }

    public class CompromisoPagoDto
    {
        public string NombreResponsable { get; set; }
        public string RelacionResponsable { get; set; }
        public string CedulaResponsable { get; set; }
        public string DireccionResponsable { get; set; }
        public string TelefonoResponsable { get; set; }
        public Guid? CuentaPorCobrarId { get; set; }
        public List<Guid>? CuentasPorCobrarIds { get; set; }
        
        public string Conceptos { get; set; } // Ej: HC, Rx Torax
        
        public string NombrePaciente { get; set; }
        public int EdadPaciente { get; set; }
        public string CedulaPaciente { get; set; }
        public string? DireccionPaciente { get; set; }
        public string? TelefonoPaciente { get; set; }
        
        public decimal MontoTotal { get; set; }
        public decimal MontoAbonado { get; set; }
        public decimal? SaldoPendiente { get; set; }
        public List<AbonoReconocidoCompromisoDto> AbonosReconocidos { get; set; } = new();
        public int DiasLiquidar { get; set; }
        public int Cuotas { get; set; }
        // [V12.8] Campos legacy – se mantienen por retrocompatibilidad
        public decimal MontoGarantia { get; set; }
        public string? DescripcionGarantia { get; set; }
        // [V12.8] Lista de ítems de garantía prendaria (reemplaza los campos legacy)
        public List<GarantiaItemDto> GarantiasItems { get; set; } = new();
        
        public string? QuienAutorizo { get; set; }
        public string? DoctorProcedimiento { get; set; }
        public string? InformacionAdicional { get; set; }
        public bool EsPagoCompletado { get; set; }

        public DateTime FechaCompromiso { get; set; }
        public DateTime FechaVencimiento { get; set; }
        public bool AnexarGarantia { get; set; }
        public string? NroFactura { get; set; }

        public string? NombreFiador { get; set; }
        public string? CedulaFiador { get; set; }
        public string? TelefonoFiador { get; set; }
        public string? DireccionFiador { get; set; }
    }
}
