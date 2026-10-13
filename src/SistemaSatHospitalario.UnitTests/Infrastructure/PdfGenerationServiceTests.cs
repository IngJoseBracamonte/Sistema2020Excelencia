using System;
using System.Collections.Generic;
using System.IO;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class PdfGenerationServiceTests
    {
        [Fact]
        public void GenerarReciboPdf_ShouldGenerateValidPdf_WithStandardValues()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "051026-01",
                NumeroComprobante = "051026-01",
                FechaEmision = new DateTime(2026, 10, 5, 19, 48, 0),
                PacienteNombre = "JULIO GONZALEZ",
                PacienteCedula = "27655085",
                TipoIngreso = "Hospitalización",
                TotalUSD = 522.00m,
                TasaBcv = 852.41m,
                TotalBS = 444958.02m,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new() { Descripcion = "Consulta Medica General", Cantidad = 1.0000m, PrecioUnitario = 20.00m, Subtotal = 20.00m },
                    new() { Descripcion = "ELECTRODOS", Cantidad = 1.0000m, PrecioUnitario = 2.00m, Subtotal = 2.00m },
                    new() { Descripcion = "CONSULTA CARDIOLOGIA", Cantidad = 1.0000m, PrecioUnitario = 50.00m, Subtotal = 50.00m },
                    new() { Descripcion = "Ingreso - Hospitalizacion (hab 03)", Cantidad = 1.0000m, PrecioUnitario = 450.00m, Subtotal = 450.00m }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new() { MetodoPago = "Transferencia", MontoOriginal = 444958.02m }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);

            var scratchDir = @"C:\Users\J_Bra\.gemini\antigravity-ide\brain\0d302b59-928b-45a0-a807-0f644be9eefd\scratch";
            Directory.CreateDirectory(scratchDir);
            File.WriteAllBytes(Path.Combine(scratchDir, "recibo_standard.pdf"), pdfBytes);
        }

        [Fact]
        public void GenerarReciboPdf_ShouldAccommodateMaxCapacities_999MillionUnidad_And_999BillionTotal()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "051026-99",
                NumeroComprobante = "051026-99",
                FechaEmision = new DateTime(2026, 10, 5, 20, 00, 0),
                PacienteNombre = "PACIENTE MAX CAPACIDAD",
                PacienteCedula = "V-99999999",
                TipoIngreso = "Hospitalización",
                TotalUSD = 999999999999.99m,   // 999.999.999.999,99 USD
                TasaBcv = 1000.00m,
                TotalBS = 999999999999.99m,    // 999.999.999.999,99 Bs
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new() { Descripcion = "Procedimiento Alta Complejidad", Cantidad = 1.0000m, PrecioUnitario = 999999999.99m, Subtotal = 999999999.99m }, // 999.999.999,99
                    new() { Descripcion = "Insumo Especializado Quirurgico", Cantidad = 1.0000m, PrecioUnitario = 888888888.88m, Subtotal = 888888888.88m }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new() { MetodoPago = "Transferencia Bancaria", MontoOriginal = 999999999999.99m }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);

            var scratchDir = @"C:\Users\J_Bra\.gemini\antigravity-ide\brain\0d302b59-928b-45a0-a807-0f644be9eefd\scratch";
            Directory.CreateDirectory(scratchDir);
            File.WriteAllBytes(Path.Combine(scratchDir, "recibo_max_capacity.pdf"), pdfBytes);
        }

        [Fact]
        public void GenerarReciboPdf_ReciboJulioGonzalez_InspectLayout()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261013-fb845481",
                NumeroComprobante = "131026-01",
                FechaEmision = new DateTime(2026, 10, 13, 14, 55, 0),
                PacienteNombre = "JULIO GONZALEZ",
                PacienteCedula = "27655085",
                TipoIngreso = "Particular",
                TotalUSD = 20.00m,
                TasaBcv = 852.41m,
                TotalBS = 17048.20m,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new() { Descripcion = "Consulta Medica General", Cantidad = 1.0000m, PrecioUnitario = 20.00m, Subtotal = 20.00m }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new() { MetodoPago = "PUNTO DE VENTA BS", MontoOriginal = 17048.20m, EquivalenteBase = 20.00m }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);

            var scratchDir = @"C:\Users\J_Bra\.gemini\antigravity-ide\brain\10baf212-836b-4ec5-8fd5-ef16adc6bdf6\scratch";
            Directory.CreateDirectory(scratchDir);
            File.WriteAllBytes(Path.Combine(scratchDir, "recibo_julio_gonzalez_service.pdf"), pdfBytes);
        }
    }
}
