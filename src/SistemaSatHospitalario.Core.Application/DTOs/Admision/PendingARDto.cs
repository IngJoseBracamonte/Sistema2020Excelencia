using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class PaymentHistoryDto
    {
        public DateTime Fecha { get; set; }
        public string Metodo { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public decimal MontoBase { get; set; }
        public decimal MontoCambiario { get; set; }
        public Guid? LiquidacionLoteId { get; set; }
        public string? CodigoLote { get; set; }
    }

    public class PendingARDto
    {
        public Guid Id { get; set; }
        public Guid CuentaId { get; set; }
        public Guid? ReciboId { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string TipoIngreso { get; set; } = string.Empty;
        public Guid? AreaClinicaId { get; set; }
        public string? AreaClinicaNombre { get; set; }
        public string? SubAreaClinica { get; set; }
        public string SeguroNombre { get; set; } = string.Empty;
        public decimal MontoTotal { get; set; }
        public decimal MontoAbonado { get; set; }
        public decimal SaldoPendiente { get; set; }
        public DateTime FechaEmision { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool IsAudited { get; set; }
        public string? QuienAutorizo { get; set; }
        public string? DoctorProcedimiento { get; set; }
        public string? InformacionAdicional { get; set; }
        public bool CompromisoGenerado { get; set; }
        public bool GarantiaGenerada { get; set; }
        public int? DiasLiquidar { get; set; }
        public int? Cuotas { get; set; }
        public DateTime? FechaCompromiso { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public int? DiasVencidos { get; set; }
        public DateTime? FechaNacimiento { get; set; }
        public string TelefonoContact { get; set; } = string.Empty;
        public string? ResponsableNombre { get; set; }
        public string? ResponsableCedula { get; set; }
        public string? ResponsableParentesco { get; set; }
        public string? ResponsableTelefono { get; set; }
        public string? ResponsableDireccion { get; set; }
        public int? ConvenioId { get; set; }
        public bool EsTasaFija { get; set; }
        public decimal? TasaFijaBs { get; set; }
        public decimal? MontoTotalBs { get; set; }
        public decimal? MontoAbonadoBs { get; set; }
        public decimal? SaldoPendienteBs { get; set; }
        public List<GarantiaItemDto> GarantiasItems { get; set; } = new();
        public decimal MontoTotalGarantias { get; set; }
        public List<ConceptoFacturadoDto> Conceptos { get; set; } = new();
        public List<PaymentHistoryDto> Pagos { get; set; } = new();
    }
}
