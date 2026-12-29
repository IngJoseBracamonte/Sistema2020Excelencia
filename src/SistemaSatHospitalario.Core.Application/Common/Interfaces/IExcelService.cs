using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface IExcelService
    {
        /// <summary>
        /// Genera un archivo Excel (.xlsx) a partir de un DataTable.
        /// </summary>
        byte[] GenerateExcel(DataTable data, string sheetName = "Reporte");

        /// <summary>
        /// Genera un reporte de Kárdex con resumen de balances y detalle de movimientos.
        /// </summary>
        byte[] GenerateKardexReport(KardexResultDto data);

        /// <summary>
        /// Genera un archivo Excel complejo (Maestro-Detalle) para reportes financieros.
        /// </summary>
        byte[] GenerateFinancialReport(IEnumerable<FinancialReportItemDto> data, bool isAuditMode);

        /// <summary>
        /// Genera un archivo Excel maestro-detalle para Cuentas por Cobrar bajo régimen de Tasa Fija (Bs. + USD).
        /// </summary>
        byte[] GenerateFixedRateFinancialReport(IEnumerable<FinancialReportItemDto> data, bool isAuditMode);

        /// <summary>
        /// Genera un reporte detallado de arqueo y transacciones agrupado por cajero.
        /// </summary>
        byte[] GenerateDetailedCashierReport(IEnumerable<CajeroReportDto> data, decimal grandTotalEsperado, decimal grandTotalRecaudado);

        /// <summary>Genera el cierre institucional de guardia, con resumen multidivisa y sábana de movimientos.</summary>
        byte[] GenerateCierreGuardiaReport(CierreGuardiaReportDto data);
    }

    public class FinancialReportItemDto
    {
        public DateTime FechaEmision { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string TipoCartera { get; set; } = string.Empty;
        public string ConvenioNombre { get; set; } = string.Empty;
        public decimal MontoTotal { get; set; }
        public decimal MontoAbonado { get; set; }
        public decimal SaldoPendiente { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int? DiasLiquidar { get; set; }
        public DateTime? FechaCompromiso { get; set; }
        public DateTime? FechaVencimiento { get; set; }
        public int? DiasVencidos { get; set; }
        public string? InformacionAdicional { get; set; }
        public bool IsAudited { get; set; }
        public string UsuarioIngreso { get; set; } = "SISTEMA";
        public DateTime FechaCreacion { get; set; }
        public string UsuarioAuditoria { get; set; } = "N/A";
        public DateTime? FechaAuditoria { get; set; }
        public decimal? TasaFijaBs { get; set; }
        public decimal? MontoTotalBs { get; set; }
        public decimal? MontoAbonadoBs { get; set; }
        public decimal? SaldoPendienteBs { get; set; }
        public List<FinancialReportPaymentDto> Pagos { get; set; } = new();
    }

    public class FinancialReportPaymentDto
    {
        public string Metodo { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public decimal MontoBase { get; set; }
        public decimal? MontoBs { get; set; }
        public DateTime FechaPago { get; set; }
    }

    public class CajeroReportDto
    {
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string EstadoCaja { get; set; } = string.Empty;
        public decimal TotalCobrado { get; set; }
        public decimal TotalIngresado { get; set; }
        public decimal Diferencia { get; set; }
        public List<PagoDetalladoDto> Pagos { get; set; } = new();
        public List<DesgloseMetodoDto> Desglose { get; set; } = new();
    }

    public class PagoDetalladoDto
    {
        public DateTime Fecha { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string Concepto { get; set; } = string.Empty;
        public string MetodoPago { get; set; } = string.Empty;
        public string Moneda { get; set; } = string.Empty;
        public decimal MontoMonedaOriginal { get; set; }
        public decimal EquivalenteUSD { get; set; }
        public string IngresadoPor { get; set; } = string.Empty;
        public string VueltoDadoPor { get; set; } = string.Empty;
        public decimal TotalCuentaUSD { get; set; }
        public decimal PendienteCuentaUSD { get; set; }
        public decimal VueltoUSD { get; set; }
        public string CategoriaBolsillo { get; set; } = string.Empty;
        public bool EsVuelto { get; set; }
        public bool Anulado { get; set; }
    }

    public class DesgloseMetodoDto
    {
        public string Metodo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public decimal Esperado { get; set; }
        public decimal Declarado { get; set; }
        public decimal Diferencia { get; set; }
        public bool EsUSD { get; set; }
        public string MonedaCodigo { get; set; } = "USD";
        public string Bolsillo { get; set; } = string.Empty;
        public decimal EsperadoBaseUSD { get; set; }
        public decimal DeclaradoBaseUSD { get; set; }
        public decimal DiferenciaBaseUSD { get; set; }
        public string? NumeroLoteReferencia { get; set; }
        public string? Observacion { get; set; }
        public bool EsVuelto { get; set; }
    }
}
