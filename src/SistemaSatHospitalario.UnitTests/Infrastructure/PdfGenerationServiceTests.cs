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

            SavePdfForInspection("recibo_standard.pdf", pdfBytes);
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

            SavePdfForInspection("recibo_max_capacity.pdf", pdfBytes);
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

            SavePdfForInspection("recibo_julio_gonzalez_service.pdf", pdfBytes);
        }

        [Fact]
        public void GenerarReciboPdf_ReciboHospitalizacionJulioGonzalez_TotalmenteEnBs()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261013-f2c09994",
                NumeroComprobante = "131026-02",
                FechaEmision = new DateTime(2026, 10, 13, 15, 29, 0),
                PacienteNombre = "JULIO GONZALEZ",
                PacienteCedula = "27655085",
                TipoIngreso = "Hospitalización",
                TotalUSD = 570.00m,
                TasaBcv = 852.41m,
                TotalBS = 485873.70m,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new() { Descripcion = "COMPRESA PARA LAPARATOMIA SUMEDIB", Cantidad = 1.0000m, PrecioUnitario = 10.00m, Subtotal = 10.00m },
                    new() { Descripcion = "Cargo por Traslado / Estancia Hospitalización (Área de Hospitalización - 24h)", Cantidad = 1.0000m, PrecioUnitario = 450.00m, Subtotal = 450.00m },
                    new() { Descripcion = "Ingreso - Emergencia (Box Emergencia 1)", Cantidad = 1.0000m, PrecioUnitario = 60.00m, Subtotal = 60.00m },
                    new() { Descripcion = "CONSULTA CARDIOLOGIA", Cantidad = 1.0000m, PrecioUnitario = 50.00m, Subtotal = 50.00m }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new() { MetodoPago = "EFECTIVO (BS)", MontoOriginal = 485873.70m, EquivalenteBase = 570.00m }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);

            SavePdfForInspection("recibo_hospitalizacion_julio_gonzalez_bs.pdf", pdfBytes);
        }

        [Fact]
        public void GenerarCorteCuentaPdf_CasoVictorGarcia_HospitalizacionCama011_ValidaFormatoExclusivoBs()
        {
            // ARRANGE: Datos del paciente de la imagen del usuario (Victor Garcia, Cama 011, Hospitalización)
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            var fechaIngreso = new DateTime(2026, 11, 3, 8, 47, 0);

            var dto = new CorteCuentaPdfDto
            {
                CuentaId = Guid.NewGuid(),
                NumeroCorte = "CC-20261103-001",
                FechaEmision = new DateTime(2026, 11, 3, 22, 15, 0),
                FechaIngreso = fechaIngreso,
                PacienteNombre = "VICTOR GARCIA",
                PacienteCedula = "20431404",
                TipoIngreso = "Hospitalización",
                UbicacionCama = "ÁREA DE HOSPITALIZACIÓN - CAMA 011",
                MedicoTratante = "DR. RAFAEL FLORES",
                Diagnostico = "DIAGNÓSTICO GENERAL / CONTROL MÉDICO",
                ConvenioSeguro = "PARTICULAR",
                ResponsableNombre = "MARIA GARCIA",
                ResponsableCedula = "18234567",
                ResponsableTelefono = "0414-1234567",
                ResponsableRelacion = "Familiar Responsable",
                TasaBcv = tasaBcv,
                SubtotalServiciosUSD = 1550.00m,
                CortesiasUSD = 50.00m,
                TotalNetoUSD = 1500.00m,
                TotalAbonadoUSD = 500.00m,
                SaldoPendienteUSD = 1000.00m,
                SubtotalServiciosBS = 1550.00m * tasaBcv,
                CortesiasBS = 50.00m * tasaBcv,
                TotalNetoBS = 1500.00m * tasaBcv,
                TotalAbonadoBS = 500.00m * tasaBcv,
                SaldoPendienteBS = 1000.00m * tasaBcv,
                Items = new List<CorteCuentaItemDto>
                {
                    new()
                    {
                        Rubro = "Servicios Médicos / Consultas",
                        Descripcion = "-FRACTURA DE HUMERO",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 1500.00m,
                        SubtotalUSD = 1500.00m,
                        PrecioUnitarioBS = 1500.00m * tasaBcv,
                        SubtotalBS = 1500.00m * tasaBcv,
                        EsCortesia = false,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Insumos y Medicamentos",
                        Descripcion = "SOLUCION FISIOLOGICA 0.9% 500ML",
                        Cantidad = 2,
                        PrecioUnitarioUSD = 25.00m,
                        SubtotalUSD = 50.00m,
                        PrecioUnitarioBS = 25.00m * tasaBcv,
                        SubtotalBS = 50.00m * tasaBcv,
                        EsCortesia = true, // Ítem de cortesía/exento
                        FechaCarga = fechaIngreso
                    }
                },
                Pagos = new List<CorteCuentaPagoDto>
                {
                    new()
                    {
                        Fecha = fechaIngreso.AddHours(2),
                        MetodoPago = "PUNTO DE VENTA (BS)",
                        Referencia = "REF-987654",
                        MontoUSD = 500.00m,
                        MontoBS = 500.00m * tasaBcv
                    }
                }
            };

            // ACT
            var pdfBytes = service.GenerarCorteCuentaPdf(dto);

            // ASSERT
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);

            SavePdfForInspection("corte_cuenta_victor_garcia.pdf", pdfBytes);

            // La generación de imágenes se reserva para inspección manual optativa.
            var outputDirectory = Environment.GetEnvironmentVariable("PDF_TEST_OUTPUT_DIR");
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                var firstPage = System.Linq.Enumerable.FirstOrDefault(service.GenerarCorteCuentaImagenes(dto));
                if (firstPage != null)
                {
                    Directory.CreateDirectory(outputDirectory);
                    File.WriteAllBytes(Path.Combine(outputDirectory, "corte_cuenta_victor_garcia.png"), firstPage);
                }
            }
        }

        private static void SavePdfForInspection(string fileName, byte[] pdfBytes)
        {
            var outputDirectory = Environment.GetEnvironmentVariable("PDF_TEST_OUTPUT_DIR");
            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                return;
            }

            Directory.CreateDirectory(outputDirectory);
            File.WriteAllBytes(Path.Combine(outputDirectory, fileName), pdfBytes);
        }
    }
}
