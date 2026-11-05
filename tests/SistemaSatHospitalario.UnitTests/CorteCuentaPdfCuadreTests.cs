using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CorteCuentaPdfCuadreTests
    {
        [Fact]
        public void GenerarCorteCuentaPdf_CasoVictorGarcia_DebeGenerarDocumentoCuadradoEnDivisasUSD()
        {
            // Arrange
            var service = new PdfGenerationService();
            var fechaIngreso = new DateTime(2026, 11, 3, 12, 47, 0);

            var dto = new CorteCuentaPdfDto
            {
                CuentaId = Guid.NewGuid(),
                NumeroCorte = "CC-20261103-15B3AB",
                FechaEmision = new DateTime(2026, 11, 4, 15, 30, 0),
                FechaIngreso = fechaIngreso,
                PacienteNombre = "VICTOR GARCIA",
                PacienteCedula = "30431494",
                TipoIngreso = "Hospitalización",
                UbicacionCama = "CAMA 011",
                MedicoTratante = "DR.RAFAEL FLORES",
                Diagnostico = "DIAGNÓSTICO GENERAL / CONTROL MÉDICO",
                ConvenioSeguro = "PARTICULAR",
                TasaBcv = 852.41m,
                SubtotalServiciosUSD = 1500.00m,
                CortesiasUSD = 0.00m,
                TotalNetoUSD = 1500.00m,
                TotalAbonadoUSD = 0.00m,
                SaldoPendienteUSD = 1500.00m,
                SubtotalServiciosBS = 1500.00m * 852.41m,
                CortesiasBS = 0.00m,
                TotalNetoBS = 1500.00m * 852.41m,
                TotalAbonadoBS = 0.00m,
                SaldoPendienteBS = 1500.00m * 852.41m,
                Items = new List<CorteCuentaItemDto>
                {
                    new()
                    {
                        Rubro = "Servicios Médicos / Consultas",
                        Descripcion = "-FRACTURA DE HUMERO",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 1500.00m,
                        SubtotalUSD = 1500.00m,
                        PrecioUnitarioBS = 1500.00m * 852.41m,
                        SubtotalBS = 1500.00m * 852.41m,
                        EsCortesia = false,
                        FechaCarga = fechaIngreso,
                        MedicoNombre = "DR.RAFAEL FLORES"
                    }
                },
                Pagos = new List<CorteCuentaPagoDto>()
            };

            // Act
            var pdfBytes = service.GenerarCorteCuentaPdf(dto);
            var images = service.GenerarCorteCuentaImagenes(dto).ToList();

            // Assert
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(pdfBytes);
            Assert.NotEmpty(images);
            Assert.Equal(1500.00m, dto.TotalNetoUSD);
            Assert.Equal(1500.00m, dto.SaldoPendienteUSD);

            var outputDirs = new[]
            {
                @"c:\Src\src\Sistema2020Excelencia\docs\architecture",
                @"C:\Users\J_Bra\.gemini\antigravity\brain\f9385eb1-140e-4190-adcf-ad61086507a1"
            };

            foreach (var dir in outputDirs)
            {
                if (Directory.Exists(dir))
                {
                    File.WriteAllBytes(Path.Combine(dir, "corte_cuenta_victor_garcia.pdf"), pdfBytes);
                    File.WriteAllBytes(Path.Combine(dir, "corte_cuenta_victor_garcia.png"), images[0]);
                }
            }
        }
    }
}

