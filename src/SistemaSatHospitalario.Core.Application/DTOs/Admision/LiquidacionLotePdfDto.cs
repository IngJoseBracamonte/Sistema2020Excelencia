using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class LiquidacionLotePdfDto
    {
        public Guid LiquidacionLoteId { get; set; }
        public string CodigoLote { get; set; } = string.Empty;
        public DateTime FechaLiquidacion { get; set; }
        public string TipoAgrupacion { get; set; } = "PACIENTE";
        public string NombrePagador { get; set; } = string.Empty;
        public string IdentificacionPagador { get; set; } = string.Empty;
        public bool EsTasaFija { get; set; }
        public decimal MontoTotalAplicadoUSD { get; set; }
        public decimal MontoTotalAplicadoBs { get; set; }
        public int CantidadCuentas { get; set; }
        public string? ReferenciaPrincipal { get; set; }
        public string? Observaciones { get; set; }
        public bool Anulado { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string? UsuarioOperador { get; set; }
        public string? LogoBase64 { get; set; }

        public List<LiquidacionLoteCuentaPdfItem> Cuentas { get; set; } = new();
        public List<LiquidacionLoteInstrumentoPdfItem> Instrumentos { get; set; } = new();
    }

    public class LiquidacionLoteCuentaPdfItem
    {
        public string NumeroRecibo { get; set; } = string.Empty;
        public DateTime FechaEmision { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string SeguroNombre { get; set; } = string.Empty;
        public string ConceptoResumen { get; set; } = string.Empty;
        public decimal TasaAplicadaBs { get; set; }
        public decimal MontoAplicadoUSD { get; set; }
        public decimal MontoAplicadoBs { get; set; }
        public decimal SaldoRestanteBs { get; set; }
        public string EstadoFinal { get; set; } = string.Empty;
    }

    public class LiquidacionLoteInstrumentoPdfItem
    {
        public string MetodoPagoNombre { get; set; } = string.Empty;
        public string ReferenciaBancaria { get; set; } = string.Empty;
        public int GrupoMoneda { get; set; }
        public decimal MontoBs { get; set; }
        public decimal TasaCambioAplicada { get; set; }
    }
}
