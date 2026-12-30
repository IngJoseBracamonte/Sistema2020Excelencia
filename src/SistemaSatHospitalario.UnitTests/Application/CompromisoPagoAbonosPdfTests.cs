using System;
using System.Text;
using System.Text.RegularExpressions;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CompromisoPagoAbonosPdfTests
    {
        [Fact]
        public void NormalizarMontos_ConAbonoParcial_CalculaSaldoPendienteExacto()
        {
            var dto = new CompromisoPagoDto { MontoTotal = 198.00m, MontoAbonado = 100.00m };

            var result = CompromisoPagoMontosHelper.NormalizarMontos(dto);

            Assert.Equal(198.00m, result.MontoTotal);
            Assert.Equal(100.00m, result.MontoAbonado);
            Assert.Equal(98.00m, result.SaldoPendiente);
            Assert.False(result.EsPagoCompletado);
        }

        [Fact]
        public void NormalizarMontos_Regla16ToleranciaCentavos_MarcaSaldado()
        {
            var dto = new CompromisoPagoDto { MontoTotal = 198.00m, MontoAbonado = 197.997m };

            var result = CompromisoPagoMontosHelper.NormalizarMontos(dto);

            Assert.Equal(198.00m, result.MontoTotal);
            Assert.Equal(198.00m, result.MontoAbonado);
            Assert.Equal(0m, result.SaldoPendiente);
            Assert.True(result.EsPagoCompletado);
        }

        [Fact]
        public void NormalizarMontos_SinAbonosPrevios_MantieneDeudaTotal()
        {
            var dto = new CompromisoPagoDto { MontoTotal = 198.00m };

            var result = CompromisoPagoMontosHelper.NormalizarMontos(dto);

            Assert.Equal(198.00m, result.MontoTotal);
            Assert.Equal(0m, result.MontoAbonado);
            Assert.Equal(198.00m, result.SaldoPendiente);
            Assert.False(result.EsPagoCompletado);
        }

        [Fact]
        public void GenerarCompromisoPagoPdf_ConAbonoParcial_GeneraPdfValidoEnUnaPagina()
        {
            var service = new PdfGenerationService();
            var dto = new CompromisoPagoDto
            {
                NombreResponsable = "RESPONSABLE DE PRUEBA",
                RelacionResponsable = "Titular",
                CedulaResponsable = "V-12345678",
                DireccionResponsable = "Barinas",
                TelefonoResponsable = "0414-1234567",
                Conceptos = "APLICACION DE TRATAMIENTO, SERVICIO DE LABORATORIOS DE EMERGENCIA",
                NombrePaciente = "PACIENTE DE PRUEBA",
                EdadPaciente = 35,
                CedulaPaciente = "V-12345678",
                MontoTotal = 198.00m,
                MontoAbonado = 100.00m,
                SaldoPendiente = 98.00m,
                DiasLiquidar = 21,
                Cuotas = 1,
                FechaCompromiso = new DateTime(2026, 12, 30),
                FechaVencimiento = new DateTime(2027, 1, 20),
                EsPagoCompletado = false
            };

            var pdfBytes = service.GenerarCompromisoPagoPdf(dto, null);

            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(pdfBytes));
            Assert.Matches(new Regex(@"/Type\s*/Pages[\s\S]*?/Count\s+1\b"), Encoding.Latin1.GetString(pdfBytes));
        }
    }
}
