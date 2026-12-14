using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using QuestPDF.Fluent;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ClinicaLogoPdfGenerationTests
    {
        [Fact]
        public void DefaultClinicaLogo_DebeProveerBytesJpegYDataUriValidos()
        {
            var bytes = DefaultClinicaLogo.Bytes;
            var dataUri = DefaultClinicaLogo.DataUri;

            Assert.NotNull(bytes);
            Assert.True(bytes.Length > 10_000, "El logo embebido debe tener contenido de imagen válido.");
            // Cabecera JPEG: FF D8 FF
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(0xD8, bytes[1]);
            Assert.Equal(0xFF, bytes[2]);
            Assert.StartsWith("data:image/jpeg;base64,", dataUri);
        }

        [Fact]
        public void GenerarConformidadServiciosPdf_SinLogoConfigurado_IncluyeLogoInstitucionalPorDefecto()
        {
            var service = new PdfGenerationService();
            var dto = new CompromisoPagoDto
            {
                NombrePaciente = "JULIO GONZALEZ",
                CedulaPaciente = "27655085",
                NombreResponsable = "JULIO GONZALEZ",
                CedulaResponsable = "27655085",
                RelacionResponsable = "Titular",
                MontoTotal = 60.00m,
                Conceptos = "Consulta y Estudios Diagnósticos"
            };

            var pdfBytes = service.GenerarConformidadServiciosPdf(dto, logoBase64: null);
            var images = service.ConstruirDocumentoConformidadServicios(dto, logoBase64: null).GenerateImages().ToList();

            Assert.NotNull(pdfBytes);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
            Assert.True(pdfBytes.Length > DefaultClinicaLogo.Bytes.Length, "El PDF generado debe contener la imagen embebida del logo.");
            Assert.Single(images);
        }

        [Fact]
        public void GenerarCompromisoGarantiaYReportes_ConLogoNuloOInvalido_UsaRespaldoInstitucionalSinExcepcion()
        {
            var service = new PdfGenerationService();
            var dto = new CompromisoPagoDto
            {
                NombrePaciente = "JULIO GONZALEZ",
                CedulaPaciente = "27655085",
                EdadPaciente = 35,
                TelefonoPaciente = "0414-3519889",
                DireccionPaciente = "Barinas",
                NombreResponsable = "JULIO GONZALEZ",
                CedulaResponsable = "27655085",
                RelacionResponsable = "Titular",
                TelefonoResponsable = "0414-3519889",
                DireccionResponsable = "Barinas",
                MontoTotal = 250.00m,
                DiasLiquidar = 21,
                Cuotas = 1,
                Conceptos = "Servicios Clínicos",
                AnexarGarantia = true,
                GarantiasItems = new List<GarantiaItemDto>
                {
                    new() { Descripcion = "Garantía Mobiliaria", ValorEstimado = 300.00m }
                }
            };

            // 1. Con logoBase64 nulo
            var compromisoPdf = service.GenerarCompromisoPagoPdf(dto, null);
            var garantiaPdf = service.GenerarGarantiaPdf(dto, null);

            // 2. Con base64 corrupto o formato no raster (ej. SVG)
            var conformidadConSvg = service.GenerarConformidadServiciosPdf(dto, "data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=");
            var conformidadConTextoInvalido = service.GenerarConformidadServiciosPdf(dto, "no-es-base64-valido!!!");

            // 3. Reporte de Inventario sin logo explícito
            var inventarioPdf = service.GenerarReporteInventarioPdf(new ReporteInventarioPdfDto
            {
                FechaEmision = DateTime.UtcNow,
                SedeFiltro = "Consolidado Global",
                CategoriaFiltro = "Todas las Divisiones",
                Items = new List<ReporteInventarioItemDto>()
            }, null);

            Assert.True(compromisoPdf.Length > DefaultClinicaLogo.Bytes.Length);
            Assert.True(garantiaPdf.Length > DefaultClinicaLogo.Bytes.Length);
            Assert.True(conformidadConSvg.Length > DefaultClinicaLogo.Bytes.Length);
            Assert.True(conformidadConTextoInvalido.Length > DefaultClinicaLogo.Bytes.Length);
            Assert.True(inventarioPdf.Length > DefaultClinicaLogo.Bytes.Length);
        }
    }
}
