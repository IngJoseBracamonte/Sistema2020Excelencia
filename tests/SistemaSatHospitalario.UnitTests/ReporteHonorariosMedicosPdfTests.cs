using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Infrastructure.Services;
using SistemaSatHospitalario.WebAPI.Controllers.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ReporteHonorariosMedicosPdfTests
    {
        [Fact]
        public void ReporteHonorariosMedicosPdfDto_CalculosTotalesYPromedios_DebenSerPrecisos()
        {
            // Arrange
            var dto = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = new DateTime(2026, 11, 2),
                PeriodoHasta = new DateTime(2026, 11, 2),
                Medicos = new List<DoctorHonorariumSummaryDto>
                {
                    new DoctorHonorariumSummaryDto
                    {
                        MedicoId = Guid.NewGuid(),
                        MedicoNombre = "DR. ANGEL VILLASMIL",
                        Especialidad = "Traumatología",
                        CantidadServicios = 1,
                        TotalHonorarios = 40.00m,
                        Desglose = new List<HonorarioDesgloseCategoriaDto>
                        {
                            new HonorarioDesgloseCategoriaDto { Categoria = "Consulta", Cantidad = 1, Total = 40.00m }
                        }
                    },
                    new DoctorHonorariumSummaryDto
                    {
                        MedicoId = Guid.NewGuid(),
                        MedicoNombre = "RAUL HERRERA",
                        Especialidad = "Medicina General",
                        CantidadServicios = 1,
                        TotalHonorarios = 50.00m,
                        Desglose = new List<HonorarioDesgloseCategoriaDto>
                        {
                            new HonorarioDesgloseCategoriaDto { Categoria = "Consulta", Cantidad = 1, Total = 50.00m }
                        }
                    }
                }
            };

            // Act & Assert
            Assert.Equal(2, dto.TotalMedicos);
            Assert.Equal(2, dto.TotalServicios);
            Assert.Equal(90.00m, dto.TotalHonorariosAcumulados);
            Assert.Equal(45.00m, dto.PromedioPorServicio);
        }

        [Fact]
        public void ReporteHonorariosMedicosPdfDto_SinMedicos_PromedioDebeSerCero()
        {
            // Arrange
            var dto = new ReporteHonorariosMedicosPdfDto
            {
                Medicos = new List<DoctorHonorariumSummaryDto>()
            };

            // Act & Assert
            Assert.Equal(0, dto.TotalMedicos);
            Assert.Equal(0, dto.TotalServicios);
            Assert.Equal(0m, dto.TotalHonorariosAcumulados);
            Assert.Equal(0m, dto.PromedioPorServicio);
        }

        [Fact]
        public void GenerarReporteHonorariosMedicosPdf_ConDatosValidos_DebeRetornarBytesValidosDePdf()
        {
            // Arrange
            var service = new PdfGenerationService();
            var data = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = new DateTime(2026, 11, 2),
                PeriodoHasta = new DateTime(2026, 11, 2),
                FechaEmision = new DateTime(2026, 11, 4, 10, 0, 0),
                GeneradoPor = "Lic. Administrador SAT",
                Medicos = new List<DoctorHonorariumSummaryDto>
                {
                    new DoctorHonorariumSummaryDto
                    {
                        MedicoId = Guid.NewGuid(),
                        MedicoNombre = "DR. ANGEL VILLASMIL",
                        Especialidad = "Traumatología",
                        CantidadServicios = 1,
                        TotalHonorarios = 40.00m,
                        Desglose = new List<HonorarioDesgloseCategoriaDto>
                        {
                            new HonorarioDesgloseCategoriaDto { Categoria = "Consulta", Cantidad = 1, Total = 40.00m }
                        }
                    },
                    new DoctorHonorariumSummaryDto
                    {
                        MedicoId = Guid.NewGuid(),
                        MedicoNombre = "RAUL HERRERA",
                        Especialidad = "Medicina General",
                        CantidadServicios = 1,
                        TotalHonorarios = 50.00m,
                        Desglose = new List<HonorarioDesgloseCategoriaDto>
                        {
                            new HonorarioDesgloseCategoriaDto { Categoria = "Consulta", Cantidad = 1, Total = 50.00m }
                        }
                    }
                }
            };

            // Act
            var pdfBytes = service.GenerarReporteHonorariosMedicosPdf(data);

            // Assert
            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 1000, "El PDF generado debe contener un tamaño de archivo representativo.");
            var header = Encoding.ASCII.GetString(pdfBytes, 0, 5);
            Assert.Equal("%PDF-", header);
        }

        [Fact]
        public void GenerarReporteHonorariosMedicosPdf_ConListaVacia_DebeGenerarDocumentoSinExcepcion()
        {
            // Arrange
            var service = new PdfGenerationService();
            var data = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = new DateTime(2026, 11, 1),
                PeriodoHasta = new DateTime(2026, 11, 1),
                Medicos = new List<DoctorHonorariumSummaryDto>()
            };

            // Act
            var pdfBytes = service.GenerarReporteHonorariosMedicosPdf(data);

            // Assert
            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 500);
            var header = Encoding.ASCII.GetString(pdfBytes, 0, 5);
            Assert.Equal("%PDF-", header);
        }

        [Fact]
        public async Task MedicosController_DescargarReporteHonorariosPdf_DebeRetornarArchivoPdf()
        {
            // Arrange
            var mockMediator = new Mock<IMediator>();
            var mockPdfService = new Mock<IPdfService>();

            var doctorsList = new List<DoctorHonorariumSummaryDto>
            {
                new DoctorHonorariumSummaryDto
                {
                    MedicoId = Guid.NewGuid(),
                    MedicoNombre = "DR. ANGEL VILLASMIL",
                    Especialidad = "Traumatología",
                    CantidadServicios = 1,
                    TotalHonorarios = 40.00m
                }
            };

            mockMediator
                .Setup(m => m.Send(It.IsAny<GetDoctorHonorariumSummaryQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(doctorsList);

            var fakePdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4 Fake PDF Content for Unit Test");
            mockPdfService
                .Setup(s => s.GenerarReporteHonorariosMedicosPdf(It.IsAny<ReporteHonorariosMedicosPdfDto>(), It.IsAny<string?>()))
                .Returns(fakePdfBytes);

            var controller = new MedicosController(mockMediator.Object, mockPdfService.Object);

            var startDate = new DateTime(2026, 11, 2);
            var endDate = new DateTime(2026, 11, 2);

            // Act
            var result = await controller.DescargarReporteHonorariosPdf(startDate, endDate);

            // Assert
            var fileResult = Assert.IsType<FileContentResult>(result);
            Assert.Equal("application/pdf", fileResult.ContentType);
            Assert.Equal(fakePdfBytes, fileResult.FileContents);
            Assert.Contains("Reporte_Honorarios_20261102_20261102.pdf", fileResult.FileDownloadName);
        }
    }
}

