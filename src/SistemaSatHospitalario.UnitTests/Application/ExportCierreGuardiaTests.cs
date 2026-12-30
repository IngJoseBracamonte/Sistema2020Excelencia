using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ExportCierreGuardiaTests
    {
        [Fact]
        public void FromVenezuela_CalculatesNightShiftAcrossMidnightInUtc4()
        {
            var fecha = new DateTime(2026, 12, 23);
            var range = CierreGuardiaDateRange.FromVenezuela(
                fecha,
                new TimeSpan(19, 0, 0),
                fecha,
                new TimeSpan(7, 0, 0));

            Assert.Equal(new DateTime(2026, 12, 23, 19, 0, 0, DateTimeKind.Unspecified), range.DesdeLocal);
            Assert.Equal(new DateTime(2026, 12, 24, 7, 0, 0, DateTimeKind.Unspecified), range.HastaLocal);
            Assert.Equal(new DateTime(2026, 12, 23, 23, 0, 0, DateTimeKind.Utc), range.DesdeUtc);
            Assert.Equal(new DateTime(2026, 12, 24, 11, 0, 0, DateTimeKind.Utc), range.HastaUtc);
        }

        [Fact]
        public void Classifier_NetsReturnsAndKeepsUnknownActiveMethodsInDynamicRows()
        {
            var report = new CierreGuardiaReportDto();
            var dynamic = new Dictionary<string, CierreGuardiaMetodoTotalDto>(StringComparer.OrdinalIgnoreCase);

            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "EFECTIVO DIVISAS ($)", "USD", 100m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "VUELTO EFECTIVO DIVISAS ($)", "USD", 20m, true);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "PUNTO DE VENTA (Bs.)", "VES", 500m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "PUNTO DE VENTA (Bs.)", "VES", 50m, true);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "PAGO MOVIL (Bs.)", "VES", 200m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "PAGO MOVIL (Bs.)", "VES", 25m, true);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "BIOPAGO (Bs.)", "VES", 75m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "BINANCE ($)", "USD", 10m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "EFECTIVO Bs.", "VES", 100m, false);
            CierreGuardiaClassifier.ClasificarMetodo(report, dynamic, "VUELTO EFECTIVO Bs.", "VES", 5m, true);

            Assert.Equal(80m, report.TotalDivisasUsd);
            Assert.Equal(450m, report.TotalPuntoVentaBs);
            Assert.Equal(175m, report.TotalPagoMovilBs);
            Assert.Equal(75m, report.TotalBiopagoBs);
            Assert.Equal(10m, report.TotalBinanceUsd);

            var otroMetodo = Assert.Single(dynamic.Values);
            Assert.Equal("EFECTIVO Bs.", otroMetodo.Nombre);
            Assert.Equal("VES", otroMetodo.MonedaCodigo);
            Assert.Equal(95m, otroMetodo.Total);
        }

        [Theory]
        [InlineData("PERSONAL CLINICA", true)]
        [InlineData("CONVENIO TRABAJADORES", true)]
        [InlineData("NÓMINA LA EXCELENCIA", true)]
        [InlineData("SEGURO EXTERNO", false)]
        [InlineData("", false)]
        public void EsConvenioPersonal_RecognizesInstitutionalConventions(string nombre, bool esperado)
        {
            Assert.Equal(esperado, CierreGuardiaClassifier.EsConvenioPersonal(nombre));
        }

        [Fact]
        public void ExcelService_GeneratesInstitutionalGuardClosingWorkbook()
        {
            var reporte = new CierreGuardiaReportDto
            {
                FechaReporte = new DateTime(2026, 12, 24),
                Ventana = "23/12/2026 19:00 - 24/12/2026 07:00",
                ResponsableGuardia = "CAJERO DE TURNO",
                TotalDivisasUsd = 80m,
                TotalPuntoVentaBs = 450m,
                TotalCompromisoPagoUsd = 1200m,
                TotalConsumoPersonalBs = 250m,
                TotalFacturadoSeguroBs = 4500m,
                Detalles = new List<CierreGuardiaDetalleDto>
                {
                    new()
                    {
                        Hora = new DateTime(2026, 12, 23, 22, 15, 0),
                        NombrePaciente = "PACIENTE DE PRUEBA",
                        Cedula = "V-12345678",
                        Servicio = "HOSPITALIZACIÓN",
                        Medico = "DR. PRUEBA",
                        MetodoConvenio = "TRANSFERENCIA / PARTICULAR",
                        MontoUsd = 10m,
                        MontoBs = 500m,
                        ReferenciaObservacion = "REF-001"
                    }
                }
            };

            var bytes = new ExcelService().GenerateCierreGuardiaReport(reporte);
            Assert.NotEmpty(bytes);

            using var stream = new MemoryStream(bytes);
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet("Cierre de Guardia");

            Assert.Equal("CIERRE DE CAJA", sheet.Cell("C1").GetString());
            Assert.Equal("TOTAL", sheet.Cell("D1").GetString());
            Assert.Equal("TOTAL DIVISAS", sheet.Cell("C2").GetString());
            Assert.Equal(80d, sheet.Cell("D2").GetDouble(), 2);
            Assert.Equal("TOTAL COMPROMISO DE PAGO", sheet.Cell("C5").GetString());
            Assert.Equal(1200d, sheet.Cell("D5").GetDouble(), 2);
            Assert.Equal("$ #,##0.00;[Red]-$ #,##0.00", sheet.Cell("D5").Style.NumberFormat.Format);
            Assert.Equal("RESPONSABLE DE GUARDIA:", sheet.Cell("A13").GetString());
            Assert.Equal("CAJERO DE TURNO", sheet.Cell("B13").GetString());
            Assert.Equal("HORA", sheet.Cell("A15").GetString());
            Assert.Equal("NOMBRE PX", sheet.Cell("B15").GetString());
            Assert.Equal("PACIENTE DE PRUEBA", sheet.Cell("B16").GetString());
        }
    }
}
