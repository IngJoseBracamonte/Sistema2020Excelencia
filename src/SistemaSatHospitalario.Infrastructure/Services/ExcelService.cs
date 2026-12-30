using ClosedXML.Excel;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    public class ExcelService : IExcelService
    {
        private const string CurrencyFormatUsd = "$ #,##0.00";
        private const string CurrencyFormatBs = "\"Bs.\" #,##0.00";
        private const string CurrencyFormatTasaBs = "\"Bs.\" #,##0.0000";
        private const string DateTimeFormat = "dd/MM/yyyy HH:mm";

        private static void SafeAdjustColumnsToContents(IXLWorksheet worksheet, int columnCount)
        {
            try
            {
                worksheet.Columns().AdjustToContents();
            }
            catch
            {
                for (int col = 1; col <= columnCount; col++)
                {
                    worksheet.Column(col).Width = col == 2 ? 36 : 18;
                }
            }
        }

        public byte[] GenerateExcel(DataTable data, string sheetName = "Reporte")
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add(data, sheetName);
                
                // Formato Estándar "Pro"
                var headerRow = worksheet.Row(1);
                headerRow.Style.Font.Bold = true;
                headerRow.Style.Fill.BackgroundColor = XLColor.FromHtml("#1e293b"); // Slate 800
                headerRow.Style.Font.FontColor = XLColor.White;
                
                SafeAdjustColumnsToContents(worksheet, Math.Max(1, data.Columns.Count));
                
                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        public byte[] GenerateKardexReport(KardexResultDto data)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Kardex");
                worksheet.Cell(1, 1).Value = "KÁRDEX DE MOVIMIENTOS";
                worksheet.Range(1, 1, 1, 9).Merge();
                worksheet.Range(1, 1, 1, 9).Style.Font.Bold = true;
                worksheet.Range(1, 1, 1, 9).Style.Font.FontSize = 16;
                worksheet.Range(1, 1, 1, 9).Style.Fill.BackgroundColor = XLColor.FromHtml("#0f172a");
                worksheet.Range(1, 1, 1, 9).Style.Font.FontColor = XLColor.White;

                worksheet.Cell(2, 1).Value = "Balance inicial";
                worksheet.Cell(2, 2).Value = data.InitialBalance;
                worksheet.Cell(2, 3).Value = "Total entradas";
                worksheet.Cell(2, 4).Value = data.TotalEntradas;
                worksheet.Cell(2, 5).Value = "Total salidas";
                worksheet.Cell(2, 6).Value = data.TotalSalidas;
                worksheet.Cell(2, 7).Value = "Balance final";
                worksheet.Cell(2, 8).Value = data.FinalBalance;
                worksheet.Range(2, 1, 2, 8).Style.Font.Bold = true;
                worksheet.Range(2, 1, 2, 8).Style.Fill.BackgroundColor = XLColor.FromHtml("#dcfce7");
                worksheet.Range(2, 2, 2, 8).Style.NumberFormat.Format = "#,##0.00;[Red]-#,##0.00";

                var headers = new[]
                {
                    "Fecha / Hora", "Sede / Área", "Código", "Insumo / Material",
                    "Tipo de Movimiento", "Cantidad", "Unidad", "Motivo / Detalle", "Usuario"
                };
                for (var column = 0; column < headers.Length; column++)
                {
                    worksheet.Cell(4, column + 1).Value = headers[column];
                }

                var headerRange = worksheet.Range(4, 1, 4, headers.Length);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1e293b");
                headerRange.Style.Font.FontColor = XLColor.White;
                headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                var row = 5;
                foreach (var movimiento in data.Movimientos)
                {
                    worksheet.Cell(row, 1).Value = movimiento.Fecha;
                    worksheet.Cell(row, 1).Style.NumberFormat.Format = DateTimeFormat;
                    worksheet.Cell(row, 2).Value = movimiento.SedeNombre;
                    worksheet.Cell(row, 3).Value = movimiento.InsumoCodigo;
                    worksheet.Cell(row, 4).Value = movimiento.InsumoNombre;
                    worksheet.Cell(row, 5).Value = movimiento.TipoMovimiento;
                    worksheet.Cell(row, 6).Value = movimiento.CantidadBase;
                    worksheet.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00;[Red]-#,##0.00";
                    worksheet.Cell(row, 7).Value = movimiento.UnidadMedida;
                    worksheet.Cell(row, 8).Value = movimiento.Motivo;
                    worksheet.Cell(row, 9).Value = movimiento.Usuario;
                    row++;
                }

                worksheet.SheetView.FreezeRows(4);
                worksheet.Range(4, 1, Math.Max(4, row - 1), headers.Length).SetAutoFilter();
                SafeAdjustColumnsToContents(worksheet, headers.Length);

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        public byte[] GenerateFinancialReport(IEnumerable<FinancialReportItemDto> data, bool isAuditMode)
        {
            var items = data?.ToList() ?? new List<FinancialReportItemDto>();

            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Cartera y Auditoría");
                
                int currentRow = 1;
                int totalColumns = isAuditMode ? 18 : 14;

                // Encabezados
                worksheet.Cell(currentRow, 1).Value = "FECHA";
                worksheet.Cell(currentRow, 2).Value = "PACIENTE";
                worksheet.Cell(currentRow, 3).Value = "CEDULA";
                worksheet.Cell(currentRow, 4).Value = "CARTERA";
                worksheet.Cell(currentRow, 5).Value = "SEGURO / CONVENIO";
                worksheet.Cell(currentRow, 6).Value = "MONTO TOTAL";
                worksheet.Cell(currentRow, 7).Value = "ABONADO";
                worksheet.Cell(currentRow, 8).Value = "SALDO PENDIENTE";
                worksheet.Cell(currentRow, 9).Value = "ESTADO";
                worksheet.Cell(currentRow, 10).Value = "PLAZO (DÍAS)";
                worksheet.Cell(currentRow, 11).Value = "FECHA VENCIMIENTO";
                worksheet.Cell(currentRow, 12).Value = "DÍAS VENCIDOS";
                worksheet.Cell(currentRow, 13).Value = "COMENTARIOS / CONDICIONES";
                worksheet.Cell(currentRow, 14).Value = "AUDITADO";

                if (isAuditMode)
                {
                    worksheet.Cell(currentRow, 15).Value = "USUARIO INGRESO";
                    worksheet.Cell(currentRow, 16).Value = "FECHA INGRESO";
                    worksheet.Cell(currentRow, 17).Value = "USUARIO AUDITORIA";
                    worksheet.Cell(currentRow, 18).Value = "FECHA AUDITORIA";
                }

                var headerRange = worksheet.Range(currentRow, 1, currentRow, totalColumns);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#0f172a");
                headerRange.Style.Font.FontColor = XLColor.White;
                headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                if (isAuditMode)
                {
                    var auditHeaders = worksheet.Range(currentRow, 15, currentRow, 18);
                    auditHeaders.Style.Fill.BackgroundColor = XLColor.FromHtml("#fef3c7"); // Amber 100
                    auditHeaders.Style.Font.FontColor = XLColor.FromHtml("#92400e"); // Amber 800
                }

                currentRow++;

                foreach (var item in items)
                {
                    // Fila Maestro (Factura/Cuenta)
                    if (item.FechaEmision != default)
                    {
                        worksheet.Cell(currentRow, 1).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaEmision);
                        worksheet.Cell(currentRow, 1).Style.NumberFormat.Format = DateTimeFormat;
                    }
                    else
                    {
                        worksheet.Cell(currentRow, 1).Value = Blank.Value;
                    }

                    worksheet.Cell(currentRow, 2).Value = item.PacienteNombre;
                    worksheet.Cell(currentRow, 3).Value = item.PacienteCedula;
                    worksheet.Cell(currentRow, 4).Value = item.TipoCartera;
                    worksheet.Cell(currentRow, 5).Value = item.ConvenioNombre;
                    worksheet.Cell(currentRow, 6).Value = item.MontoTotal;
                    worksheet.Cell(currentRow, 7).Value = item.MontoAbonado;
                    worksheet.Cell(currentRow, 8).Value = item.SaldoPendiente;
                    worksheet.Cell(currentRow, 9).Value = item.Estado;

                    if (item.DiasLiquidar.HasValue && item.DiasLiquidar.Value > 0)
                    {
                        worksheet.Cell(currentRow, 10).Value = item.DiasLiquidar.Value;
                        worksheet.Cell(currentRow, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    else
                    {
                        worksheet.Cell(currentRow, 10).Value = "-";
                        worksheet.Cell(currentRow, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }

                    if (item.FechaVencimiento.HasValue && item.FechaVencimiento.Value != default)
                    {
                        worksheet.Cell(currentRow, 11).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaVencimiento.Value).Date;
                        worksheet.Cell(currentRow, 11).Style.NumberFormat.Format = "dd/MM/yyyy";
                        worksheet.Cell(currentRow, 11).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    else
                    {
                        worksheet.Cell(currentRow, 11).Value = "-";
                        worksheet.Cell(currentRow, 11).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }

                    if (item.DiasVencidos.HasValue)
                    {
                        worksheet.Cell(currentRow, 12).Value = item.DiasVencidos.Value;
                        worksheet.Cell(currentRow, 12).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        if (item.DiasVencidos.Value > 0)
                        {
                            worksheet.Cell(currentRow, 12).Style.Font.FontColor = XLColor.Red;
                            worksheet.Cell(currentRow, 12).Style.Font.Bold = true;
                        }
                    }
                    else
                    {
                        worksheet.Cell(currentRow, 12).Value = "-";
                        worksheet.Cell(currentRow, 12).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }

                    worksheet.Cell(currentRow, 13).Value = !string.IsNullOrWhiteSpace(item.InformacionAdicional)
                        ? item.InformacionAdicional
                        : "-";
                    worksheet.Cell(currentRow, 14).Value = item.IsAudited ? "SÍ" : "NO";
                    worksheet.Cell(currentRow, 14).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    if (isAuditMode)
                    {
                        worksheet.Cell(currentRow, 15).Value = string.IsNullOrWhiteSpace(item.UsuarioIngreso) ? "SISTEMA" : item.UsuarioIngreso;
                        if (item.FechaCreacion != default)
                        {
                            worksheet.Cell(currentRow, 16).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaCreacion);
                            worksheet.Cell(currentRow, 16).Style.NumberFormat.Format = DateTimeFormat;
                        }
                        else
                        {
                            worksheet.Cell(currentRow, 16).Value = Blank.Value;
                        }

                        worksheet.Cell(currentRow, 17).Value = string.IsNullOrWhiteSpace(item.UsuarioAuditoria) ? "-" : item.UsuarioAuditoria;
                        if (item.FechaAuditoria.HasValue && item.FechaAuditoria.Value != default)
                        {
                            worksheet.Cell(currentRow, 18).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaAuditoria.Value);
                            worksheet.Cell(currentRow, 18).Style.NumberFormat.Format = DateTimeFormat;
                        }
                        else
                        {
                            worksheet.Cell(currentRow, 18).Value = Blank.Value;
                        }
                    }

                    // Formato de moneda
                    worksheet.Cell(currentRow, 6).Style.NumberFormat.Format = CurrencyFormatUsd;
                    worksheet.Cell(currentRow, 7).Style.NumberFormat.Format = CurrencyFormatUsd;
                    worksheet.Cell(currentRow, 8).Style.NumberFormat.Format = CurrencyFormatUsd;

                    currentRow++;

                    // Filas Detalle (Pagos)
                    if (item.Pagos != null && item.Pagos.Count > 0)
                    {
                        // Sub-encabezado de pagos
                        worksheet.Cell(currentRow, 2).Value = "└─ DETALLE DE PAGOS:";
                        worksheet.Cell(currentRow, 2).Style.Font.Italic = true;
                        worksheet.Cell(currentRow, 2).Style.Font.FontSize = 9;
                        currentRow++;

                        foreach (var pago in item.Pagos)
                        {
                            var fechaTexto = pago.FechaPago != default
                                ? $" [{VenezuelaTimeHelper.ToVenezuelaTime(pago.FechaPago):dd/MM/yyyy HH:mm}]"
                                : string.Empty;
                            var referencia = string.IsNullOrWhiteSpace(pago.Referencia) ? "SIN REF" : pago.Referencia;
                            worksheet.Cell(currentRow, 2).Value = $"   • {pago.Metodo} - Ref: {referencia}{fechaTexto}";
                            worksheet.Cell(currentRow, 7).Value = pago.MontoBase;
                            worksheet.Cell(currentRow, 7).Style.NumberFormat.Format = CurrencyFormatUsd;
                            worksheet.Cell(currentRow, 7).Style.Font.FontColor = XLColor.Gray;
                            worksheet.Cell(currentRow, 7).Style.Font.FontSize = 9;
                            
                            currentRow++;
                        }
                    }
                }

                if (items.Count > 0)
                {
                    worksheet.Cell(currentRow, 2).Value = "TOTAL CARTERA";
                    worksheet.Cell(currentRow, 3).Value = $"{items.Count} cuentas";
                    worksheet.Cell(currentRow, 6).Value = items.Sum(x => x.MontoTotal);
                    worksheet.Cell(currentRow, 7).Value = items.Sum(x => x.MontoAbonado);
                    worksheet.Cell(currentRow, 8).Value = items.Sum(x => x.SaldoPendiente);

                    var totalRange = worksheet.Range(currentRow, 1, currentRow, totalColumns);
                    totalRange.Style.Font.Bold = true;
                    totalRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#f1f5f9"); // Slate 100
                    worksheet.Cell(currentRow, 6).Style.NumberFormat.Format = CurrencyFormatUsd;
                    worksheet.Cell(currentRow, 7).Style.NumberFormat.Format = CurrencyFormatUsd;
                    worksheet.Cell(currentRow, 8).Style.NumberFormat.Format = CurrencyFormatUsd;
                }

                SafeAdjustColumnsToContents(worksheet, totalColumns);

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        public byte[] GenerateFixedRateFinancialReport(IEnumerable<FinancialReportItemDto> data, bool isAuditMode)
        {
            var items = data?.ToList() ?? new List<FinancialReportItemDto>();

            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("CxC Tasa Fija");
                int totalColumns = isAuditMode ? 22 : 18;
                EscribirEncabezadosTasaFija(worksheet, isAuditMode, totalColumns);

                int currentRow = 2;
                foreach (var item in items)
                {
                    var tasaFija = item.TasaFijaBs ?? 0m;
                    EscribirFilaMaestraTasaFija(worksheet, currentRow, item, tasaFija, isAuditMode);
                    currentRow++;
                    currentRow = EscribirDetallePagosTasaFija(worksheet, currentRow, item.Pagos, tasaFija);
                }

                if (items.Count > 0)
                {
                    EscribirTotalTasaFija(worksheet, currentRow, items, totalColumns);
                }

                SafeAdjustColumnsToContents(worksheet, totalColumns);

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        private static void EscribirEncabezadosTasaFija(IXLWorksheet worksheet, bool isAuditMode, int totalColumns)
        {
            string[] headers =
            {
                "FECHA", "PACIENTE", "CEDULA", "CARTERA", "SEGURO / CONVENIO",
                "TASA FIJA (BS/$)", "MONTO TOTAL (BS)", "ABONADO (BS)", "SALDO PENDIENTE (BS)",
                "CANTIDAD ($ USD)", "ABONADO ($ USD)", "POR COBRAR ($ USD)",
                "ESTADO", "PLAZO (DÍAS)", "FECHA VENCIMIENTO", "DÍAS VENCIDOS",
                "COMENTARIOS / CONDICIONES", "AUDITADO"
            };

            for (int i = 0; i < headers.Length; i++)
            {
                worksheet.Cell(1, i + 1).Value = headers[i];
            }

            if (isAuditMode)
            {
                worksheet.Cell(1, 19).Value = "USUARIO INGRESO";
                worksheet.Cell(1, 20).Value = "FECHA INGRESO";
                worksheet.Cell(1, 21).Value = "USUARIO AUDITORIA";
                worksheet.Cell(1, 22).Value = "FECHA AUDITORIA";
            }

            var headerRange = worksheet.Range(1, 1, 1, totalColumns);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#0f172a");
            headerRange.Style.Font.FontColor = XLColor.White;
            headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            if (isAuditMode)
            {
                var auditHeaders = worksheet.Range(1, 19, 1, 22);
                auditHeaders.Style.Fill.BackgroundColor = XLColor.FromHtml("#fef3c7");
                auditHeaders.Style.Font.FontColor = XLColor.FromHtml("#92400e");
            }
        }

        private static void EscribirFilaMaestraTasaFija(IXLWorksheet worksheet, int row, FinancialReportItemDto item, decimal tasaFija, bool isAuditMode)
        {
            var montoTotalBs = item.MontoTotalBs ?? Math.Round(item.MontoTotal * tasaFija, 2);
            var montoAbonadoBs = item.MontoAbonadoBs ?? Math.Round(item.MontoAbonado * tasaFija, 2);
            var saldoPendienteBs = item.SaldoPendienteBs ?? Math.Round(item.SaldoPendiente * tasaFija, 2);

            if (item.FechaEmision != default)
            {
                worksheet.Cell(row, 1).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaEmision);
                worksheet.Cell(row, 1).Style.NumberFormat.Format = DateTimeFormat;
            }
            else
            {
                worksheet.Cell(row, 1).Value = Blank.Value;
            }

            worksheet.Cell(row, 2).Value = item.PacienteNombre;
            worksheet.Cell(row, 3).Value = item.PacienteCedula;
            worksheet.Cell(row, 4).Value = item.TipoCartera;
            worksheet.Cell(row, 5).Value = item.ConvenioNombre;
            worksheet.Cell(row, 6).Value = tasaFija;
            worksheet.Cell(row, 7).Value = montoTotalBs;
            worksheet.Cell(row, 8).Value = montoAbonadoBs;
            worksheet.Cell(row, 9).Value = saldoPendienteBs;
            worksheet.Cell(row, 10).Value = item.MontoTotal;
            worksheet.Cell(row, 11).Value = item.MontoAbonado;
            worksheet.Cell(row, 12).Value = item.SaldoPendiente;
            worksheet.Cell(row, 13).Value = item.Estado;

            worksheet.Cell(row, 14).Value = item.DiasLiquidar.HasValue && item.DiasLiquidar.Value > 0 ? item.DiasLiquidar.Value : "-";
            worksheet.Cell(row, 14).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            if (item.FechaVencimiento.HasValue && item.FechaVencimiento.Value != default)
            {
                worksheet.Cell(row, 15).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaVencimiento.Value).Date;
                worksheet.Cell(row, 15).Style.NumberFormat.Format = "dd/MM/yyyy";
            }
            else
            {
                worksheet.Cell(row, 15).Value = "-";
            }
            worksheet.Cell(row, 15).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            if (item.DiasVencidos.HasValue)
            {
                worksheet.Cell(row, 16).Value = item.DiasVencidos.Value;
                if (item.DiasVencidos.Value > 0)
                {
                    worksheet.Cell(row, 16).Style.Font.FontColor = XLColor.Red;
                    worksheet.Cell(row, 16).Style.Font.Bold = true;
                }
            }
            else
            {
                worksheet.Cell(row, 16).Value = "-";
            }
            worksheet.Cell(row, 16).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            worksheet.Cell(row, 17).Value = !string.IsNullOrWhiteSpace(item.InformacionAdicional) ? item.InformacionAdicional : "-";
            worksheet.Cell(row, 18).Value = item.IsAudited ? "SÍ" : "NO";
            worksheet.Cell(row, 18).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            if (isAuditMode)
            {
                worksheet.Cell(row, 19).Value = string.IsNullOrWhiteSpace(item.UsuarioIngreso) ? "SISTEMA" : item.UsuarioIngreso;
                if (item.FechaCreacion != default)
                {
                    worksheet.Cell(row, 20).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaCreacion);
                    worksheet.Cell(row, 20).Style.NumberFormat.Format = DateTimeFormat;
                }
                else
                {
                    worksheet.Cell(row, 20).Value = Blank.Value;
                }

                worksheet.Cell(row, 21).Value = string.IsNullOrWhiteSpace(item.UsuarioAuditoria) ? "-" : item.UsuarioAuditoria;
                if (item.FechaAuditoria.HasValue && item.FechaAuditoria.Value != default)
                {
                    worksheet.Cell(row, 22).Value = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaAuditoria.Value);
                    worksheet.Cell(row, 22).Style.NumberFormat.Format = DateTimeFormat;
                }
                else
                {
                    worksheet.Cell(row, 22).Value = Blank.Value;
                }
            }

            worksheet.Cell(row, 6).Style.NumberFormat.Format = CurrencyFormatTasaBs;
            worksheet.Cell(row, 7).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 8).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 9).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 10).Style.NumberFormat.Format = CurrencyFormatUsd;
            worksheet.Cell(row, 11).Style.NumberFormat.Format = CurrencyFormatUsd;
            worksheet.Cell(row, 12).Style.NumberFormat.Format = CurrencyFormatUsd;
        }

        private static int EscribirDetallePagosTasaFija(IXLWorksheet worksheet, int currentRow, List<FinancialReportPaymentDto>? pagos, decimal tasaFija)
        {
            if (pagos == null || pagos.Count == 0) return currentRow;

            worksheet.Cell(currentRow, 2).Value = "└─ DETALLE DE PAGOS:";
            worksheet.Cell(currentRow, 2).Style.Font.Italic = true;
            worksheet.Cell(currentRow, 2).Style.Font.FontSize = 9;
            currentRow++;

            foreach (var pago in pagos)
            {
                var fechaTexto = pago.FechaPago != default
                    ? $" [{VenezuelaTimeHelper.ToVenezuelaTime(pago.FechaPago):dd/MM/yyyy HH:mm}]"
                    : string.Empty;
                var referencia = string.IsNullOrWhiteSpace(pago.Referencia) ? "SIN REF" : pago.Referencia;
                worksheet.Cell(currentRow, 2).Value = $"   • {pago.Metodo} - Ref: {referencia}{fechaTexto}";

                worksheet.Cell(currentRow, 8).Value = pago.MontoBs ?? Math.Round(pago.MontoBase * tasaFija, 2);
                worksheet.Cell(currentRow, 8).Style.NumberFormat.Format = CurrencyFormatBs;
                worksheet.Cell(currentRow, 8).Style.Font.FontColor = XLColor.Gray;
                worksheet.Cell(currentRow, 8).Style.Font.FontSize = 9;

                worksheet.Cell(currentRow, 11).Value = pago.MontoBase;
                worksheet.Cell(currentRow, 11).Style.NumberFormat.Format = CurrencyFormatUsd;
                worksheet.Cell(currentRow, 11).Style.Font.FontColor = XLColor.Gray;
                worksheet.Cell(currentRow, 11).Style.Font.FontSize = 9;
                currentRow++;
            }

            return currentRow;
        }

        private static void EscribirTotalTasaFija(IXLWorksheet worksheet, int row, List<FinancialReportItemDto> items, int totalColumns)
        {
            worksheet.Cell(row, 2).Value = "TOTAL CARTERA TASA FIJA";
            worksheet.Cell(row, 3).Value = $"{items.Count} cuentas";
            worksheet.Cell(row, 7).Value = items.Sum(x => x.MontoTotalBs ?? Math.Round(x.MontoTotal * (x.TasaFijaBs ?? 0m), 2));
            worksheet.Cell(row, 8).Value = items.Sum(x => x.MontoAbonadoBs ?? Math.Round(x.MontoAbonado * (x.TasaFijaBs ?? 0m), 2));
            worksheet.Cell(row, 9).Value = items.Sum(x => x.SaldoPendienteBs ?? Math.Round(x.SaldoPendiente * (x.TasaFijaBs ?? 0m), 2));
            worksheet.Cell(row, 10).Value = items.Sum(x => x.MontoTotal);
            worksheet.Cell(row, 11).Value = items.Sum(x => x.MontoAbonado);
            worksheet.Cell(row, 12).Value = items.Sum(x => x.SaldoPendiente);

            var totalRange = worksheet.Range(row, 1, row, totalColumns);
            totalRange.Style.Font.Bold = true;
            totalRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#f1f5f9");
            worksheet.Cell(row, 7).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 8).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 9).Style.NumberFormat.Format = CurrencyFormatBs;
            worksheet.Cell(row, 10).Style.NumberFormat.Format = CurrencyFormatUsd;
            worksheet.Cell(row, 11).Style.NumberFormat.Format = CurrencyFormatUsd;
            worksheet.Cell(row, 12).Style.NumberFormat.Format = CurrencyFormatUsd;
        }

        public byte[] GenerateDetailedCashierReport(IEnumerable<CajeroReportDto> data, decimal grandTotalEsperado, decimal grandTotalRecaudado)
        {
            using (var workbook = new XLWorkbook())
            {
                var worksheet = workbook.Worksheets.Add("Cierres de Caja");
                
                int currentRow = 2;

                foreach (var cajero in data)
                {
                    // Título del Cajero
                    worksheet.Cell(currentRow, 1).Value = $"CAJERO: {cajero.FullName.ToUpper()} ({cajero.Username.ToUpper()})";
                    worksheet.Cell(currentRow, 1).Style.Font.Bold = true;
                    worksheet.Cell(currentRow, 1).Style.Font.FontSize = 14;
                    worksheet.Cell(currentRow, 1).Style.Font.FontColor = XLColor.FromHtml("#1e293b"); // Slate 800
                    currentRow++;

                    worksheet.Cell(currentRow, 1).Value = $"Estado de Caja: {cajero.EstadoCaja} | Total Cobrado: {cajero.TotalCobrado} USD | Total Declarado: {cajero.TotalIngresado} USD";
                    worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                    worksheet.Cell(currentRow, 1).Style.Font.FontSize = 10;
                    worksheet.Cell(currentRow, 1).Style.Font.FontColor = XLColor.FromHtml("#64748b"); // Slate 500
                    currentRow++;
                    
                    // Encabezados de Pagos
                    worksheet.Cell(currentRow, 1).Value = "FECHA/HORA";
                    worksheet.Cell(currentRow, 2).Value = "PACIENTE";
                    worksheet.Cell(currentRow, 3).Value = "CEDULA";
                    worksheet.Cell(currentRow, 4).Value = "CONCEPTO";
                    worksheet.Cell(currentRow, 5).Value = "METODO PAGO";
                    worksheet.Cell(currentRow, 6).Value = "MONTO ORIG.";
                    worksheet.Cell(currentRow, 7).Value = "EQV. USD";
                    worksheet.Cell(currentRow, 8).Value = "INGRESADO POR";
                    worksheet.Cell(currentRow, 9).Value = "VUELTO DADO POR";
                    worksheet.Cell(currentRow, 10).Value = "MONTO VUELTO";
                    worksheet.Cell(currentRow, 11).Value = "TOTAL CUENTA";
                    worksheet.Cell(currentRow, 12).Value = "PENDIENTE CUENTA";

                    var headerRange = worksheet.Range(currentRow, 1, currentRow, 12);
                    headerRange.Style.Font.Bold = true;
                    headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#475569"); // Slate 600
                    headerRange.Style.Font.FontColor = XLColor.White;
                    headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    currentRow++;

                    // Listar Pagos de este Cajero
                    if (cajero.Pagos != null && cajero.Pagos.Any())
                    {
                        foreach (var pago in cajero.Pagos)
                        {
                            worksheet.Cell(currentRow, 1).Value = pago.Fecha.ToString("HH:mm");
                            worksheet.Cell(currentRow, 2).Value = pago.PacienteNombre;
                            worksheet.Cell(currentRow, 3).Value = pago.PacienteCedula;
                            worksheet.Cell(currentRow, 4).Value = pago.Concepto;
                            worksheet.Cell(currentRow, 5).Value = pago.MetodoPago;
                            
                            // Formato de Monto Original
                            worksheet.Cell(currentRow, 6).Value = pago.MontoMonedaOriginal;
                            worksheet.Cell(currentRow, 6).Style.NumberFormat.Format = pago.Moneda == "$" ? CurrencyFormatUsd : CurrencyFormatBs;
                            
                            // Formato de Equivalente USD
                            worksheet.Cell(currentRow, 7).Value = pago.EquivalenteUSD;
                            worksheet.Cell(currentRow, 7).Style.NumberFormat.Format = CurrencyFormatUsd;

                            // Nuevos campos detallados
                            worksheet.Cell(currentRow, 8).Value = pago.IngresadoPor;
                            worksheet.Cell(currentRow, 9).Value = pago.VueltoDadoPor;

                            worksheet.Cell(currentRow, 10).Value = pago.VueltoUSD;
                            worksheet.Cell(currentRow, 10).Style.NumberFormat.Format = CurrencyFormatUsd;

                            worksheet.Cell(currentRow, 11).Value = pago.TotalCuentaUSD;
                            worksheet.Cell(currentRow, 11).Style.NumberFormat.Format = CurrencyFormatUsd;

                            worksheet.Cell(currentRow, 12).Value = pago.PendienteCuentaUSD;
                            worksheet.Cell(currentRow, 12).Style.NumberFormat.Format = CurrencyFormatUsd;

                            // Alineaciones
                            worksheet.Cell(currentRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            worksheet.Cell(currentRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            worksheet.Cell(currentRow, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            worksheet.Cell(currentRow, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            worksheet.Cell(currentRow, 8).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            worksheet.Cell(currentRow, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                            currentRow++;
                        }
                    }
                    else
                    {
                        worksheet.Cell(currentRow, 1).Value = "Sin transacciones de cobro registradas hoy.";
                        worksheet.Range(currentRow, 1, currentRow, 12).Merge();
                        worksheet.Cell(currentRow, 1).Style.Font.Italic = true;
                        worksheet.Cell(currentRow, 1).Style.Font.FontColor = XLColor.Gray;
                        currentRow++;
                    }

                    currentRow++;

                    // Tabla de Arqueo / Cierre por Método de Pago
                    worksheet.Cell(currentRow, 2).Value = "RESUMEN DE ARQUEO / CIERRE";
                    worksheet.Cell(currentRow, 2).Style.Font.Bold = true;
                    worksheet.Cell(currentRow, 2).Style.Font.FontSize = 10;
                    worksheet.Cell(currentRow, 2).Style.Font.FontColor = XLColor.FromHtml("#0f172a"); // Slate 900
                    currentRow++;

                    worksheet.Cell(currentRow, 2).Value = "BOLSILLO";
                    worksheet.Cell(currentRow, 3).Value = "MONEDA";
                    worksheet.Cell(currentRow, 4).Value = "METODO";
                    worksheet.Cell(currentRow, 5).Value = "ESPERADO (NATIVO)";
                    worksheet.Cell(currentRow, 6).Value = "DECLARADO (NATIVO)";
                    worksheet.Cell(currentRow, 7).Value = "DIFERENCIA (NATIVO)";
                    worksheet.Cell(currentRow, 8).Value = "ESPERADO (USD)";
                    worksheet.Cell(currentRow, 9).Value = "DECLARADO (USD)";
                    worksheet.Cell(currentRow, 10).Value = "DIFERENCIA (USD)";
                    worksheet.Cell(currentRow, 11).Value = "LOTE POS";
                    worksheet.Cell(currentRow, 12).Value = "OBSERVACIÓN";

                    var arqueoHeaderRange = worksheet.Range(currentRow, 2, currentRow, 12);
                    arqueoHeaderRange.Style.Font.Bold = true;
                    arqueoHeaderRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#cbd5e1");
                    arqueoHeaderRange.Style.Font.FontColor = XLColor.FromHtml("#0f172a");
                    arqueoHeaderRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    currentRow++;

                    if (cajero.Desglose != null && cajero.Desglose.Any())
                    {
                        foreach (var d in cajero.Desglose)
                        {
                            worksheet.Cell(currentRow, 2).Value = d.Bolsillo;
                            worksheet.Cell(currentRow, 3).Value = d.MonedaCodigo;
                            worksheet.Cell(currentRow, 4).Value = d.EsVuelto ? $"{d.Nombre} (VUELTO)" : d.Nombre;
                            worksheet.Cell(currentRow, 5).Value = d.Esperado;
                            worksheet.Cell(currentRow, 6).Value = d.Declarado;
                            worksheet.Cell(currentRow, 7).Value = d.Diferencia;
                            var nativeFormat = $"#,##0.00 \"{d.MonedaCodigo}\"";
                            worksheet.Cell(currentRow, 5).Style.NumberFormat.Format = nativeFormat;
                            worksheet.Cell(currentRow, 6).Style.NumberFormat.Format = nativeFormat;
                            worksheet.Cell(currentRow, 7).Style.NumberFormat.Format = nativeFormat;
                            worksheet.Cell(currentRow, 8).Value = d.EsperadoBaseUSD;
                            worksheet.Cell(currentRow, 9).Value = d.DeclaradoBaseUSD;
                            worksheet.Cell(currentRow, 10).Value = d.DiferenciaBaseUSD;
                            worksheet.Cell(currentRow, 8).Style.NumberFormat.Format = CurrencyFormatUsd;
                            worksheet.Cell(currentRow, 9).Style.NumberFormat.Format = CurrencyFormatUsd;
                            worksheet.Cell(currentRow, 10).Style.NumberFormat.Format = CurrencyFormatUsd;
                            worksheet.Cell(currentRow, 11).Value = d.NumeroLoteReferencia ?? string.Empty;
                            worksheet.Cell(currentRow, 12).Value = d.Observacion ?? string.Empty;
                            if (d.DiferenciaBaseUSD < 0) worksheet.Cell(currentRow, 10).Style.Font.FontColor = XLColor.Red;
                            else if (d.DiferenciaBaseUSD > 0) worksheet.Cell(currentRow, 10).Style.Font.FontColor = XLColor.Green;
                            currentRow++;
                        }
                    }

                    // Fila de separación
                    currentRow += 3;
                }

                // Gran Total Diario Consolidado
                worksheet.Cell(currentRow, 1).Value = "====================================================================================";
                currentRow++;
                worksheet.Cell(currentRow, 1).Value = "TOTAL DIARIO CONSOLIDADO GENERAL";
                worksheet.Cell(currentRow, 1).Style.Font.Bold = true;
                worksheet.Cell(currentRow, 1).Style.Font.FontSize = 14;
                worksheet.Cell(currentRow, 1).Style.Font.FontColor = XLColor.FromHtml("#9f1239"); // Rose 800
                currentRow++;

                worksheet.Cell(currentRow, 1).Value = "TOTAL ESPERADO GLOBAL:";
                worksheet.Cell(currentRow, 2).Value = grandTotalEsperado;
                worksheet.Cell(currentRow, 2).Style.NumberFormat.Format = CurrencyFormatUsd;
                worksheet.Cell(currentRow, 2).Style.Font.Bold = true;
                currentRow++;

                worksheet.Cell(currentRow, 1).Value = "TOTAL RECAUDADO GLOBAL:";
                worksheet.Cell(currentRow, 2).Value = grandTotalRecaudado;
                worksheet.Cell(currentRow, 2).Style.NumberFormat.Format = CurrencyFormatUsd;
                worksheet.Cell(currentRow, 2).Style.Font.Bold = true;
                currentRow++;

                decimal diffGlobal = grandTotalRecaudado - grandTotalEsperado;
                worksheet.Cell(currentRow, 1).Value = "DIFERENCIA NETA GLOBAL:";
                worksheet.Cell(currentRow, 2).Value = diffGlobal;
                worksheet.Cell(currentRow, 2).Style.NumberFormat.Format = CurrencyFormatUsd;
                worksheet.Cell(currentRow, 2).Style.Font.Bold = true;
                if (diffGlobal < 0) worksheet.Cell(currentRow, 2).Style.Font.FontColor = XLColor.Red;
                else if (diffGlobal > 0) worksheet.Cell(currentRow, 2).Style.Font.FontColor = XLColor.Green;

                SafeAdjustColumnsToContents(worksheet, 12);

                using (var stream = new MemoryStream())
                {
                    workbook.SaveAs(stream);
                    return stream.ToArray();
                }
            }
        }

        public byte[] GenerateCierreGuardiaReport(CierreGuardiaReportDto data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Cierre de Guardia");
            worksheet.Style.Font.FontName = "Arial";
            worksheet.Style.Font.FontSize = 9;

            worksheet.Cell("A1").Value = "FECHA DEL REPORTE";
            worksheet.Cell("A1").Style.Font.Bold = true;
            worksheet.Cell("A1").Style.Font.FontSize = 11;
            worksheet.Cell("A2").Value = data.FechaReporte;
            worksheet.Cell("A2").Style.DateFormat.Format = "dd/MM/yyyy";
            worksheet.Cell("A2").Style.Font.Bold = true;
            worksheet.Cell("A2").Style.Font.FontSize = 14;
            worksheet.Cell("A3").Value = data.Ventana;
            worksheet.Cell("A3").Style.Font.Italic = true;
            worksheet.Range("A1:B1").Merge();
            worksheet.Range("A2:B2").Merge();
            worksheet.Range("A3:B3").Merge();

            var logoBytes = DefaultClinicaLogo.Bytes;
            if (logoBytes != null && logoBytes.Length > 0)
            {
                using var logoStream = new MemoryStream(logoBytes);
                worksheet.AddPicture(logoStream, "LogoLaExcelencia")
                    .MoveTo(worksheet.Cell("A5"))
                    .WithSize(130, 72);
            }

            worksheet.Cell("C1").Value = "CIERRE DE CAJA";
            worksheet.Cell("D1").Value = "TOTAL";
            worksheet.Range("C1:D1").Style.Font.Bold = true;
            worksheet.Range("C1:D1").Style.Font.FontColor = XLColor.White;
            worksheet.Range("C1:D1").Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
            worksheet.Range("C1:D1").Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var resumen = new (string Etiqueta, decimal Monto, string Moneda, string Color)[]
            {
                ("TOTAL DIVISAS", data.TotalDivisasUsd, "USD", "#C6E0B4"),
                ("TOTAL PUNTO DE VENTA", data.TotalPuntoVentaBs, "VES", "#F4CCCC"),
                ("TOTAL PAGO MOVIL", data.TotalPagoMovilBs, "VES", "#FFF2CC"),
                ("TOTAL COMPROMISO DE PAGO", data.TotalCompromisoPagoUsd, "USD", "#D9D2E9"),
                ("TOTAL CONSUMO PERSONAL CLINICA", data.TotalConsumoPersonalBs, "VES", "#CFE2F3"),
                ("TOTAL FACTURADO A SEGURO", data.TotalFacturadoSeguroBs, "VES", "#FCE5CD"),
                ("TRANSFERENCIA", data.TotalTransferenciaBs, "VES", "#31869B"),
                ("TOTAL ZELLE", data.TotalZelleUsd, "USD", "#6D9EEB"),
                ("BIOPAGO", data.TotalBiopagoBs, "VES", "#2F75B5"),
                ("BINANCE", data.TotalBinanceUsd, "USD", "#FF9900")
            };

            var fila = 2;
            foreach (var item in resumen)
            {
                worksheet.Cell(fila, 3).Value = item.Etiqueta;
                worksheet.Cell(fila, 3).Style.Fill.BackgroundColor = XLColor.FromHtml(item.Color);
                worksheet.Cell(fila, 3).Style.Font.Bold = true;
                worksheet.Cell(fila, 3).Style.Font.FontColor =
                    item.Color == "#31869B" || item.Color == "#2F75B5" ? XLColor.White : XLColor.Black;

                if (item.Monto != 0m)
                {
                    worksheet.Cell(fila, 4).Value = item.Monto;
                    worksheet.Cell(fila, 4).Style.NumberFormat.Format =
                        item.Moneda == "USD" ? "$ #,##0.00;[Red]-$ #,##0.00" : "Bs. #,##0.00;[Red]-Bs. #,##0.00";
                }
                fila++;
            }

            foreach (var metodo in data.MetodosDinamicos ?? new List<CierreGuardiaMetodoTotalDto>())
            {
                worksheet.Cell(fila, 3).Value = string.IsNullOrWhiteSpace(metodo.Nombre)
                    ? "OTRO METODO"
                    : metodo.Nombre.Trim().ToUpperInvariant();
                worksheet.Cell(fila, 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#D9EAD3");
                worksheet.Cell(fila, 3).Style.Font.Bold = true;
                if (metodo.Total != 0m)
                {
                    worksheet.Cell(fila, 4).Value = metodo.Total;
                    worksheet.Cell(fila, 4).Style.NumberFormat.Format =
                        string.Equals(metodo.MonedaCodigo, "USD", StringComparison.OrdinalIgnoreCase)
                            ? "$ #,##0.00;[Red]-$ #,##0.00"
                            : "Bs. #,##0.00;[Red]-Bs. #,##0.00";
                }
                fila++;
            }

            var resumenFinal = fila - 1;
            worksheet.Range(1, 3, resumenFinal, 4).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            worksheet.Range(1, 3, resumenFinal, 4).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            worksheet.Column(3).Width = 34;
            worksheet.Column(4).Width = 20;

            var responsableRow = Math.Max(13, resumenFinal + 2);
            worksheet.Cell(responsableRow, 1).Value = "RESPONSABLE DE GUARDIA:";
            worksheet.Cell(responsableRow, 1).Style.Font.Bold = true;
            worksheet.Cell(responsableRow, 1).Style.Font.FontColor = XLColor.White;
            worksheet.Cell(responsableRow, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
            worksheet.Range(responsableRow, 2, responsableRow, 9).Merge();
            worksheet.Cell(responsableRow, 2).Value = (data.ResponsableGuardia ?? string.Empty).ToUpperInvariant();
            worksheet.Cell(responsableRow, 2).Style.Font.Bold = true;
            worksheet.Cell(responsableRow, 2).Style.Font.FontSize = 11;
            worksheet.Cell(responsableRow, 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#E2F0D9");

            var headerRow = responsableRow + 2;
            var headers = new[]
            {
                "HORA", "NOMBRE PX", "CEDULA", "SERVICIO", "MEDICO",
                "METODO / CONVENIO", "MONTO ($)", "MONTO (Bs.)", "REFERENCIA / OBS."
            };
            for (var col = 1; col <= headers.Length; col++)
            {
                worksheet.Cell(headerRow, col).Value = headers[col - 1];
            }

            var header = worksheet.Range(headerRow, 1, headerRow, headers.Length);
            header.Style.Fill.BackgroundColor = XLColor.Yellow;
            header.Style.Font.Bold = true;
            header.Style.Font.FontColor = XLColor.Black;
            header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            header.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            header.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            worksheet.Row(headerRow).Height = 24;

            var row = headerRow + 1;
            foreach (var item in data.Detalles ?? new List<CierreGuardiaDetalleDto>())
            {
                worksheet.Cell(row, 1).Value = item.Hora;
                worksheet.Cell(row, 1).Style.DateFormat.Format = "HH:mm";
                worksheet.Cell(row, 2).Value = item.NombrePaciente;
                worksheet.Cell(row, 3).Value = item.Cedula;
                worksheet.Cell(row, 4).Value = item.Servicio;
                worksheet.Cell(row, 5).Value = item.Medico;
                worksheet.Cell(row, 6).Value = item.MetodoConvenio;
                if (item.MontoUsd != 0m)
                {
                    worksheet.Cell(row, 7).Value = item.MontoUsd;
                    worksheet.Cell(row, 7).Style.NumberFormat.Format = "$ #,##0.00;[Red]-$ #,##0.00";
                }
                if (item.MontoBs != 0m)
                {
                    worksheet.Cell(row, 8).Value = item.MontoBs;
                    worksheet.Cell(row, 8).Style.NumberFormat.Format = "Bs. #,##0.00;[Red]-Bs. #,##0.00";
                }
                worksheet.Cell(row, 9).Value = item.ReferenciaObservacion;
                row++;
            }

            if (row == headerRow + 1)
            {
                worksheet.Cell(row, 1).Value = "SIN MOVIMIENTOS REGISTRADOS EN LA VENTANA SELECCIONADA";
                worksheet.Range(row, 1, row, 9).Merge();
                worksheet.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                worksheet.Cell(row, 1).Style.Font.Italic = true;
            }

            var lastRow = Math.Max(row - 1, headerRow + 1);
            var table = worksheet.Range(headerRow, 1, lastRow, 9);
            table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            table.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            worksheet.Column(1).Width = 10;
            worksheet.Column(2).Width = 26;
            worksheet.Column(3).Width = 16;
            worksheet.Column(4).Width = 30;
            worksheet.Column(5).Width = 24;
            worksheet.Column(6).Width = 28;
            worksheet.Column(7).Width = 16;
            worksheet.Column(8).Width = 18;
            worksheet.Column(9).Width = 34;
            worksheet.SheetView.FreezeRows(headerRow);
            worksheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            worksheet.PageSetup.FitToPages(1, 0);
            worksheet.PageSetup.Margins.Top = 0.35;
            worksheet.PageSetup.Margins.Bottom = 0.35;
            worksheet.PageSetup.Margins.Left = 0.25;
            worksheet.PageSetup.Margins.Right = 0.25;

            using var output = new MemoryStream();
            workbook.SaveAs(output);
            return output.ToArray();
        }
    }
}
