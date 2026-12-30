using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    /// <summary>Clasificación determinista de los medios de pago del cierre institucional de guardia.</summary>
    public static class CierreGuardiaClassifier
    {
        public static bool EsConvenioPersonal(string? convenio)
        {
            if (string.IsNullOrWhiteSpace(convenio))
                return false;

            var nombre = convenio.Trim().ToUpperInvariant();
            return nombre.Contains("PERSONAL") ||
                   nombre.Contains("TRABAJADOR") ||
                   nombre.Contains("NOMINA") ||
                   nombre.Contains("NÓMINA") ||
                   nombre.Contains("LA EXCELENCIA");
        }

        public static void ClasificarMetodo(
            CierreGuardiaReportDto reporte,
            IDictionary<string, CierreGuardiaMetodoTotalDto> dinamicos,
            string nombreMetodo,
            string moneda,
            decimal monto,
            bool esVuelto)
        {
            if (reporte == null) throw new ArgumentNullException(nameof(reporte));
            if (dinamicos == null) throw new ArgumentNullException(nameof(dinamicos));

            var nombre = (nombreMetodo ?? string.Empty).Trim().ToUpperInvariant();
            var codigoMoneda = (moneda ?? string.Empty).Trim().ToUpperInvariant();
            var total = esVuelto ? -Math.Abs(monto) : Math.Abs(monto);

            if (codigoMoneda == "USD" && (nombre.Contains("EFECTIVO") || nombre.Contains("DIVISA")))
            {
                reporte.TotalDivisasUsd += total;
                return;
            }
            if (codigoMoneda == "VES" && (nombre.Contains("PUNTO DE VENTA") || nombre.Contains("PUNTO VENTA") || nombre.Contains("POS")))
            {
                reporte.TotalPuntoVentaBs += total;
                return;
            }
            if (codigoMoneda == "VES" && (nombre.Contains("PAGO MOVIL") || nombre.Contains("PAGO MÓVIL")))
            {
                reporte.TotalPagoMovilBs += total;
                return;
            }
            if (nombre.Contains("TRANSFERENCIA") && codigoMoneda == "VES")
            {
                reporte.TotalTransferenciaBs += total;
                return;
            }
            if (nombre.Contains("ZELLE") && codigoMoneda == "USD")
            {
                reporte.TotalZelleUsd += total;
                return;
            }
            if (nombre.Contains("BIOPAGO") && codigoMoneda == "VES")
            {
                reporte.TotalBiopagoBs += total;
                return;
            }
            if (nombre.Contains("BINANCE") && codigoMoneda == "USD")
            {
                reporte.TotalBinanceUsd += total;
                return;
            }

            var nombreOriginal = string.IsNullOrWhiteSpace(nombreMetodo) ? "OTRO METODO" : nombreMetodo.Trim();
            if (nombreOriginal.StartsWith("VUELTO ", StringComparison.OrdinalIgnoreCase))
            {
                var baseNombre = nombreOriginal[7..].Trim();
                if (!string.IsNullOrWhiteSpace(baseNombre))
                    nombreOriginal = baseNombre;
            }

            var key = $"{nombreOriginal}|{codigoMoneda}";
            if (!dinamicos.TryGetValue(key, out var registro))
            {
                registro = new CierreGuardiaMetodoTotalDto
                {
                    Nombre = nombreOriginal,
                    MonedaCodigo = codigoMoneda,
                    Total = 0m
                };
                dinamicos[key] = registro;
            }

            registro.Total += total;
        }
    }
}
