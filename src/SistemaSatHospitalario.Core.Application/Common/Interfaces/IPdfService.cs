using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface IPdfService
    {
        /// <summary>
        /// Genera el comprobante de facturación en formato PDF.
        /// </summary>
        /// <param name="data">Datos del recibo normalizados.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarReciboPdf(ReciboPdfDto data);

        /// <summary>
        /// Genera las imágenes PNG de las páginas del comprobante de facturación.
        /// </summary>
        /// <param name="data">Datos del recibo normalizados.</param>
        /// <returns>Secuencia de bytes de cada página renderizada en formato PNG.</returns>
        System.Collections.Generic.IEnumerable<byte[]> GenerarReciboImagenes(ReciboPdfDto data);
        
        /// <summary>
        /// Genera el documento de Compromiso de Pago en formato PDF.
        /// </summary>
        /// <param name="data">Datos del compromiso de pago y logo en base64 opcional.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarCompromisoPagoPdf(CompromisoPagoDto data, string? logoBase64);

        /// <summary>
        /// Genera el documento de Garantía de Pago en formato PDF.
        /// </summary>
        /// <param name="data">Datos de la garantía y logo en base64 opcional.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarGarantiaPdf(CompromisoPagoDto data, string? logoBase64);

        /// <summary>
        /// Genera el documento de Conformidad de Servicios en formato PDF.
        /// </summary>
        /// <param name="data">Datos del compromiso y logo en base64 opcional.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarConformidadServiciosPdf(CompromisoPagoDto data, string? logoBase64);

        /// <summary>
        /// Genera el documento de Corte de Cuenta Hospitalario (Estado de Cuenta Parcial) en formato PDF.
        /// Conforme a la Regla 21, todos los montos visibles se proyectan estrictamente en Bolívares (Bs.).
        /// </summary>
        /// <param name="data">Datos consolidados del corte de cuenta, paciente y consumos.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarCorteCuentaPdf(CorteCuentaPdfDto data);

        /// <summary>
        /// Genera el Reporte Administrativo de Cálculo de Honorarios Médicos en formato PDF.
        /// Presenta la auditoría de servicios por profesional médico y totales acumulados.
        /// </summary>
        /// <param name="data">Datos consolidados del reporte de honorarios.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarReporteHonorariosMedicosPdf(ReporteHonorariosMedicosPdfDto data, string? logoBase64 = null);

        /// <summary>
        /// Genera el Reporte de Inventario en formato PDF (Horizontal) con filtros por sede, división/categoría y existencia.
        /// </summary>
        /// <param name="data">Datos consolidados del reporte de inventario.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarReporteInventarioPdf(ReporteInventarioPdfDto data, string? logoBase64 = null);

        /// <summary>
        /// Genera la Relación de Liquidación Agrupada (Pago Múltiple CxC) en formato PDF.
        /// Conforme a la Regla 21, todos los montos visibles se proyectan estrictamente en Bolívares (Bs.).
        /// </summary>
        /// <param name="data">Datos consolidados del lote de liquidación CxC.</param>
        /// <param name="logoBase64">Logo opcional en Base64.</param>
        /// <returns>Bytes del archivo PDF generado.</returns>
        byte[] GenerarLiquidacionLotePdf(LiquidacionLotePdfDto data, string? logoBase64 = null);
        byte[] GenerarActaCierreCajaPdf(ActaCierreCajaPdfDto data);

        /// <summary>Genera el acta formal de arqueo y entrega de caja por bolsillo y moneda.</summary>
        byte[] GenerarActaCierreCajaPdf(ActaCierreCajaPdfDto data);
    }
}
