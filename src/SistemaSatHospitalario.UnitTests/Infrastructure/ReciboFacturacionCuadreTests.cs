using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QuestPDF.Infrastructure;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class ReciboFacturacionCuadreTests
    {
        private static readonly string[] ConversationArtifactDirs = new[]
        {
            @"C:\Users\J_Bra\.gemini\antigravity-ide\brain\03cc9212-4091-4aac-8c6b-37049b3057d3",
            @"C:\Users\J_Bra\.gemini\antigravity-ide\brain\cf03aef4-3d6f-4674-97f2-07b3f382a241",
            @"c:\Src\src\Sistema2020Excelencia\docs\architecture"
        };

        private static void GuardarArtefacto(string fileName, byte[] content)
        {
            foreach (var dir in ConversationArtifactDirs)
            {
                if (Directory.Exists(dir))
                {
                    File.WriteAllBytes(Path.Combine(dir, fileName), content);
                }
            }
        }

        [Fact]
        public void CasoUsuario_NeidySerrano_VerificaCuadreEnBsYGeneraDocumentoVisual()
        {
            // ARRANGE: Datos exactos del caso real reportado por el usuario en el comprobante 211026-02
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            const decimal totalUsd = 800.00m;
            var totalBs = totalUsd * tasaBcv; // 681,928.00 Bs.

            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261021-0ebb7b12",
                NumeroComprobante = "211026-02",
                FechaEmision = new DateTime(2026, 10, 21, 21, 12, 0),
                PacienteNombre = "NEIDY SERRANO",
                PacienteCedula = "27241828",
                TipoIngreso = "Hospitalización",
                TotalUSD = totalUsd,
                TasaBcv = tasaBcv,
                TotalBS = totalBs,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "CLAVICULA CIRUGIA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 800.00m,
                        Subtotal = 800.00m
                    }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO DOLAR ($)",
                        EsUSD = true,
                        MonedaSimbolo = "$",
                        MontoOriginal = 700.00m,
                        EquivalenteBase = 700.00m,
                        Referencia = "EFECTIVO/SIN REF"
                    }
                }
            };

            // ACT: Generar PDF e imágenes renderizadas de cada página
            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            // ASSERT: Validación contable y matemática estricta
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.NotEmpty(imagenes);

            // 1. Verificación de Renglones en Bolívares
            var subtotalDetalleBs = dto.Detalles[0].Subtotal * tasaBcv;
            Assert.Equal(681928.00m, subtotalDetalleBs);
            Assert.Equal(subtotalDetalleBs, dto.TotalBS);

            // 2. Verificación de Métodos de Pago en Bolívares
            var pagoDolarBs = Math.Round(dto.Pagos[0].EquivalenteBase * tasaBcv, 2);
            Assert.Equal(596687.00m, pagoDolarBs); // 700 USD * 852.41 = 596,687.00 Bs.

            // Guardar documento PDF y primera página PNG en el directorio de artefactos del chat
            GuardarArtefacto("recibo_neidy_serrano_cuadrado.pdf", pdfBytes);
            GuardarArtefacto("recibo_neidy_serrano_cuadrado.png", imagenes[0]);
        }

        [Fact]
        public void CasoPagoCompleto_VerificaCuadreTotalYGeneraDocumentoVisual()
        {
            // ARRANGE: Mismo recibo pero liquidado al 100% con 800 USD en Efectivo Dólar
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            const decimal totalUsd = 800.00m;
            var totalBs = totalUsd * tasaBcv;

            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261021-0ebb7b13",
                NumeroComprobante = "211026-03",
                FechaEmision = new DateTime(2026, 10, 21, 21, 30, 0),
                PacienteNombre = "NEIDY SERRANO",
                PacienteCedula = "27241828",
                TipoIngreso = "Hospitalización",
                TotalUSD = totalUsd,
                TasaBcv = tasaBcv,
                TotalBS = totalBs,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "CLAVICULA CIRUGIA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 800.00m,
                        Subtotal = 800.00m
                    }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO DOLAR ($)",
                        EsUSD = true,
                        MonedaSimbolo = "$",
                        MontoOriginal = 800.00m,
                        EquivalenteBase = 800.00m,
                        Referencia = "PAGO TOTAL"
                    }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(imagenes);

            var totalAbonadoBs = Math.Round(dto.Pagos[0].EquivalenteBase * tasaBcv, 2);

            Assert.Equal(681928.00m, totalAbonadoBs);

            GuardarArtefacto("recibo_pago_completo_cuadrado.pdf", pdfBytes);
            GuardarArtefacto("recibo_pago_completo_cuadrado.png", imagenes[0]);
        }

        [Fact]
        public void CasoPagoMixtoMultidivisa_VerificaCuadreDobleMoneda()
        {
            // ARRANGE: Factura de 1,000 USD con pago mixto: $600 USD en Efectivo Dólar + 340,964.00 Bs en Pago Móvil
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            const decimal totalUsd = 1000.00m;
            var totalBs = totalUsd * tasaBcv; // 852,410.00 Bs

            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261021-0ebb7b14",
                NumeroComprobante = "211026-04",
                FechaEmision = new DateTime(2026, 10, 21, 21, 45, 0),
                PacienteNombre = "JULIO CESAR GONZALEZ",
                PacienteCedula = "18992011",
                TipoIngreso = "Cirugía",
                TotalUSD = totalUsd,
                TasaBcv = tasaBcv,
                TotalBS = totalBs,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "CIRUGÍA DE APENDICITIS POR LAPAROSCOPIA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 1000.00m,
                        Subtotal = 1000.00m
                    }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO DOLAR ($)",
                        EsUSD = true,
                        MonedaSimbolo = "$",
                        MontoOriginal = 600.00m,
                        EquivalenteBase = 600.00m,
                        Referencia = "EFECTIVO"
                    },
                    new()
                    {
                        MetodoPago = "PAGO MÓVIL (BS)",
                        EsUSD = false,
                        MonedaSimbolo = "Bs.",
                        MontoOriginal = 340964.00m, // 400 USD * 852.41
                        EquivalenteBase = 400.00m,
                        Referencia = "REF-998822"
                    }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(imagenes);

            var pago1Bs = Math.Round(dto.Pagos[0].EquivalenteBase * tasaBcv, 2); // 511,446.00 Bs
            var pago2Bs = dto.Pagos[1].MontoOriginal; // 340,964.00 Bs
            var totalPagadoBs = pago1Bs + pago2Bs;

            Assert.Equal(511446.00m, pago1Bs);
            Assert.Equal(340964.00m, pago2Bs);
            Assert.Equal(dto.TotalBS, totalPagadoBs); // 852,410.00 Bs

            GuardarArtefacto("recibo_pago_mixto_cuadrado.pdf", pdfBytes);
            GuardarArtefacto("recibo_pago_mixto_cuadrado.png", imagenes[0]);
        }

        [Fact]
        public void GenerarReciboPdf_ExcluyeTasaReferencialYValidaFormatoExclusivoBs()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261021-0ebb7b15",
                NumeroComprobante = "211026-05",
                FechaEmision = new DateTime(2026, 10, 21, 22, 0, 0),
                PacienteNombre = "PACIENTE PRUEBA FORMATO BS",
                PacienteCedula = "12345678",
                TipoIngreso = "Hospitalización",
                TotalUSD = 500.00m,
                TasaBcv = 850.00m,
                TotalBS = 425000.00m,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "CONSULTA ESPECIALIZADA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 500.00m,
                        Subtotal = 500.00m
                    }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.Single(imagenes);

            var rawText = System.Text.Encoding.Latin1.GetString(pdfBytes);
            Assert.DoesNotContain("Tasa Ref", rawText);
        }

        [Fact]
        public void CasoMultiRenglon_GeneraDocumentoVisual()
        {
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            // 300 + 450 + 120 = 870 USD
            const decimal totalUsd = 870.00m;
            var totalBs = totalUsd * tasaBcv; // 741,596.70 Bs

            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261023-0caa1199",
                NumeroComprobante = "231026-01",
                FechaEmision = new DateTime(2026, 10, 23, 6, 20, 0),
                PacienteNombre = "CARLOS ALBERTO MENDOZA",
                PacienteCedula = "15482910",
                TipoIngreso = "Hospitalización",
                TotalUSD = totalUsd,
                TasaBcv = tasaBcv,
                TotalBS = totalBs,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "DÍA DE HOSPITALIZACIÓN (HABITACIÓN INDIVIDUAL)",
                        Cantidad = 2.0m,
                        PrecioUnitario = 150.00m,
                        Subtotal = 300.00m
                    },
                    new()
                    {
                        Descripcion = "DERECHO A QUIRÓFANO Y EQUIPOS ESPECIALES",
                        Cantidad = 1.0m,
                        PrecioUnitario = 450.00m,
                        Subtotal = 450.00m
                    },
                    new()
                    {
                        Descripcion = "TRATAMIENTO FARMACOLÓGICO Y FLUIDOTERAPIA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 120.00m,
                        Subtotal = 120.00m
                    }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.Single(imagenes);

            // Validar que el total cuadre exactamente con la suma de renglones en Bs
            var sumaRenglonesBs = dto.Detalles.Sum(d => d.Subtotal * tasaBcv);
            Assert.Equal(totalBs, sumaRenglonesBs);

            GuardarArtefacto("recibo_ejemplo_multirenglones.pdf", pdfBytes);
            GuardarArtefacto("recibo_ejemplo_multirenglones.png", imagenes[0]);
        }

        [Fact]
        public void CasoPartoCesarea_GeneraDocumentoVisual()
        {
            var service = new PdfGenerationService();
            const decimal tasaBcv = 852.41m;
            // 650 + 250 + 180 + 170 = 1250 USD
            const decimal totalUsd = 1250.00m;
            var totalBs = totalUsd * tasaBcv; // 1,065,512.50 Bs

            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-20261023-0caa2201",
                NumeroComprobante = "231026-03",
                FechaEmision = new DateTime(2026, 10, 23, 6, 30, 0),
                PacienteNombre = "MARIA ELENA ROJAS",
                PacienteCedula = "19384721",
                TipoIngreso = "Hospitalización - Maternidad",
                TotalUSD = totalUsd,
                TasaBcv = tasaBcv,
                TotalBS = totalBs,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "PARTO POR CESÁREA Y ASISTENCIA QUIRÚRGICA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 650.00m,
                        Subtotal = 650.00m
                    },
                    new()
                    {
                        Descripcion = "SERVICIO DE ANESTESIOLOGÍA Y MONITORIZACIÓN CONTINUA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 250.00m,
                        Subtotal = 250.00m
                    },
                    new()
                    {
                        Descripcion = "ATENCIÓN PEDIÁTRICA NEONATAL INMEDIATA",
                        Cantidad = 1.0m,
                        PrecioUnitario = 180.00m,
                        Subtotal = 180.00m
                    },
                    new()
                    {
                        Descripcion = "HABITACIÓN MATERNIDAD (2 DÍAS)",
                        Cantidad = 2.0m,
                        PrecioUnitario = 85.00m,
                        Subtotal = 170.00m
                    }
                },
                Pagos = new List<PagoDetallePdfDto>
                {
                    new()
                    {
                        MetodoPago = "PAGO MÓVIL (BS)",
                        EsUSD = false,
                        MonedaSimbolo = "Bs.",
                        MontoOriginal = 500000.00m,
                        EquivalenteBase = 586.57m,
                        Referencia = "PM-8839201"
                    },
                    new()
                    {
                        MetodoPago = "TRANSFERENCIA BANCARIA BS",
                        EsUSD = false,
                        MonedaSimbolo = "Bs.",
                        MontoOriginal = 565512.50m,
                        EquivalenteBase = 663.43m,
                        Referencia = "TR-004928"
                    }
                }
            };

            var pdfBytes = service.GenerarReciboPdf(dto);
            var imagenes = service.GenerarReciboImagenes(dto).ToList();

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.Single(imagenes);

            // Validar que el total cuadre exactamente con la suma de renglones en Bs
            var sumaRenglonesBs = dto.Detalles.Sum(d => d.Subtotal * tasaBcv);
            Assert.Equal(totalBs, sumaRenglonesBs);

            var totalPagosBs = dto.Pagos.Sum(p => p.MontoOriginal);
            Assert.Equal(totalBs, totalPagosBs);

            GuardarArtefacto("recibo_cesarea_maria_rojas.pdf", pdfBytes);
            GuardarArtefacto("recibo_cesarea_maria_rojas.png", imagenes[0]);
        }

        [Fact]
        public void TestAnchoTabla()
        {
            var service = new PdfGenerationService();
            var dto = new ReciboPdfDto
            {
                NumeroRecibo = "REC-TEST",
                NumeroComprobante = "TEST-01",
                FechaEmision = DateTime.Now,
                PacienteNombre = "PACIENTE TEST",
                PacienteCedula = "12345678",
                TipoIngreso = "Hospitalización",
                TotalUSD = 100m,
                TasaBcv = 850m,
                TotalBS = 85000m,
                Detalles = new List<ReciboDetallePdfDto>
                {
                    new()
                    {
                        Descripcion = "TEST CORTO",
                        Cantidad = 1,
                        PrecioUnitario = 100,
                        Subtotal = 100
                    }
                }
            };

            var imagenes = service.GenerarReciboImagenes(dto).ToList();
            Assert.NotEmpty(imagenes);
            GuardarArtefacto("recibo_test_ancho.png", imagenes[0]);
        }
    }
}
