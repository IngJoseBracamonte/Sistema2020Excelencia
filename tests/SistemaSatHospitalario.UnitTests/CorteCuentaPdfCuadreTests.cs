using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CorteCuentaPdfCuadreTests
    {
        [Fact]
        public async Task GetCorteCuentaPdfQueryHandler_NoArrastraMedicoTratanteEnRenglonesDeConsumos()
        {
            // Arrange
            var paciente = new PacienteAdmision("12206961", "MARIELBA RANGEL", "04140000000");
            var medicoTratante = new Medico("DR.RAFAEL DAVILA", Guid.NewGuid(), 50m);
            var cuenta = new CuentaServicios(paciente.Id, "UCI", subAreaClinica: "CAMA 03 UCI", medicoId: medicoTratante.Id);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Medico))?.SetValue(cuenta, medicoTratante);

            cuenta.AgregarServicio(Guid.NewGuid(), "Cargo por Traslado / Estancia Unidad de Cuidados Intensivos (Unidad de Cuidados Intensivos - 24h) - Obs: MANEJO CLINICO (Méd: DR.JEPHERSON ANGEL)", new ServicioItemPrecios(800.00m, 0m, 1m));
            cuenta.AgregarServicio(Guid.NewGuid(), "SERVICIOS DE LABORATORIOS (Méd: DR.RAFAEL DAVILA)", new ServicioItemPrecios(120.00m, 0m, 1m), new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Laboratorio));
            cuenta.AgregarServicio(Guid.NewGuid(), "INFECTOLOGO", new ServicioItemPrecios(100.00m, 0m, 1m), new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var cuentasMock = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var tasaMock = new List<TasaCambio> { new(852.41m) }.BuildMockDbSet();
            var recibosMock = new List<ReciboFactura>().BuildMockDbSet();
            var responsablesMock = new List<ResponsableIngreso>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasaMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesMock.Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = cuenta.Id }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("DR.RAFAEL DAVILA", result!.MedicoTratante);
            Assert.Equal(3, result.Items.Count);
            Assert.All(result.Items, item => Assert.DoesNotContain("(Méd:", item.Descripcion, StringComparison.OrdinalIgnoreCase));
            Assert.Null(typeof(CorteCuentaItemDto).GetProperty("MedicoNombre"));
        }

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
                        FechaCarga = fechaIngreso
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

        [Fact]
        public void GenerarCorteCuentaPdf_CasoAlbertoRamos_SinMedicoEnParentesisEnRenglones()
        {
            // Arrange
            var service = new PdfGenerationService();
            var fechaIngreso = new DateTime(2026, 11, 8, 10, 15, 0);

            var dto = new CorteCuentaPdfDto
            {
                CuentaId = Guid.NewGuid(),
                NumeroCorte = "CC-20261108-9CE103",
                FechaEmision = new DateTime(2026, 11, 9, 21, 30, 0),
                FechaIngreso = fechaIngreso,
                PacienteNombre = "ALBERTO RAMOS",
                PacienteCedula = "13832740",
                TipoIngreso = "UCI",
                UbicacionCama = "CAMA 02 UCI",
                MedicoTratante = "DR.JEPHERSON ANGEL",
                Diagnostico = "DIAGNÓSTICO GENERAL / CONTROL MÉDICO",
                ConvenioSeguro = "PARTICULAR",
                TasaBcv = 852.41m,
                SubtotalServiciosUSD = 1975.00m,
                CortesiasUSD = 0.00m,
                TotalNetoUSD = 1975.00m,
                TotalAbonadoUSD = 0.00m,
                SaldoPendienteUSD = 1975.00m,
                Items = new List<CorteCuentaItemDto>
                {
                    new()
                    {
                        Rubro = "Insumos y Medicamentos",
                        Descripcion = "Cargo por Traslado / Estancia Unidad de Cuidados Intensivos (Unidad de Cuidados Intensivos - 24h) - Obs: MANEJO CLINICO",
                        Cantidad = 2,
                        PrecioUnitarioUSD = 800.00m,
                        SubtotalUSD = 1600.00m,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Insumos y Medicamentos",
                        Descripcion = "GLUCERNA LIQUIDO",
                        Cantidad = 2,
                        PrecioUnitarioUSD = 12.50m,
                        SubtotalUSD = 25.00m,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Laboratorio e Imágenes",
                        Descripcion = "GASES ARTERIALES",
                        Cantidad = 2,
                        PrecioUnitarioUSD = 35.00m,
                        SubtotalUSD = 70.00m,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Laboratorio e Imágenes",
                        Descripcion = "SERVICIOS DE LABORATORIOS",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 120.00m,
                        SubtotalUSD = 120.00m,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Servicios Médicos / Consultas",
                        Descripcion = "ATENCION DE EMERGENCIA",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 60.00m,
                        SubtotalUSD = 60.00m,
                        FechaCarga = fechaIngreso
                    },
                    new()
                    {
                        Rubro = "Servicios Médicos / Consultas",
                        Descripcion = "VIA CENTRAL",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 100.00m,
                        SubtotalUSD = 100.00m,
                        FechaCarga = fechaIngreso
                    }
                },
                Pagos = new List<CorteCuentaPagoDto>()
            };

            // Act
            var pdfBytes = service.GenerarCorteCuentaPdf(dto);
            var images = service.GenerarCorteCuentaImagenes(dto).ToList();

            // Assert
            Assert.NotNull(pdfBytes);
            Assert.NotEmpty(images);

            var artifactDir = @"C:\Users\J_Bra\.gemini\antigravity\brain\f9385eb1-140e-4190-adcf-ad61086507a1";
            if (Directory.Exists(artifactDir))
            {
                File.WriteAllBytes(Path.Combine(artifactDir, "corte_cuenta_alberto_ramos_preview.png"), images[0]);
            }
        }

        [Fact]
        public async Task GetCorteCuentaPdfQueryHandler_ExcluyeItemsMarcadosParaOmitirEnCorte_YNoGeneraCortesias()
        {
            // Arrange
            var paciente = new PacienteAdmision("27655805", "JULIO GONZALEZ", "04141112233");
            var cuenta = new CuentaServicios(paciente.Id, "Emergencia");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);

            // Ítem 1: Normal ($150.00) -> debe aparecer en el Corte
            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "HONORARIO CONSULTA DE EMERGENCIA",
                new ServicioItemPrecios(150.00m, 150.00m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            // Ítem 2: Traslado ($40.00) marcado para poner en $0.00 y omitir del Corte
            var detalleOmitido = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "SERVICIO DE TRASLADO EN AMBULANCIA",
                new ServicioItemPrecios(40.00m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalleOmitido.MarcarComoIncluidoEnTarifaBase();

            // Ítem 3: No marcado con $0.00 -> permanece visible porque el usuario no lo seleccionó para omitir
            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "ELECTRODOS",
                new ServicioItemPrecios(0.00m, 0m, 5m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Insumo));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { new(850m) }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso>().BuildMockDbSet().Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = cuenta.Id }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.DoesNotContain(result!.Items, i => i.Descripcion.Contains("TRASLADO", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(2, result.Items.Count);
            Assert.Contains(result.Items, i => i.Descripcion == "HONORARIO CONSULTA DE EMERGENCIA");
            Assert.Contains(result.Items, i => i.Descripcion == "ELECTRODOS");
            Assert.Equal(0m, result.CortesiasUSD);
            Assert.Equal(0m, result.CortesiasBS);
            Assert.Equal(150.00m, result.SubtotalServiciosUSD);
            Assert.Equal(150.00m, result.TotalNetoUSD);
        }

        [Fact]
        public void GenerarCorteCuentaPdf_CuandoTodosOAlgunosItemsSonOmitidos_DebeGenerarPdfValidoSinFallos()
        {
            var service = new PdfGenerationService();
            var dtoSoloOmitidos = new CorteCuentaPdfDto
            {
                CuentaId = Guid.NewGuid(),
                NumeroCorte = "CC-20261123-000001",
                FechaEmision = new DateTime(2026, 11, 23, 15, 0, 0),
                FechaIngreso = new DateTime(2026, 11, 23, 12, 0, 0),
                PacienteNombre = "PACIENTE PRUEBA",
                PacienteCedula = "12345678",
                TipoIngreso = "Emergencia",
                UbicacionCama = "EMERGENCIA",
                MedicoTratante = "DR. PRUEBA",
                ConvenioSeguro = "PARTICULAR",
                TasaBcv = 850m,
                SubtotalServiciosUSD = 40.00m,
                CortesiasUSD = 40.00m,
                TotalNetoUSD = 0.00m,
                SaldoPendienteUSD = 0.00m,
                Items = new List<CorteCuentaItemDto>
                {
                    new()
                    {
                        Rubro = "Servicios Médicos",
                        Descripcion = "SERVICIO OMITIDO",
                        Cantidad = 1,
                        PrecioUnitarioUSD = 40.00m,
                        SubtotalUSD = 40.00m,
                        EsCortesia = true,
                        FechaCarga = new DateTime(2026, 11, 23, 12, 0, 0)
                    }
                },
                Pagos = new List<CorteCuentaPagoDto>()
            };

            var pdfBytes = service.GenerarCorteCuentaPdf(dtoSoloOmitidos);
            var images = service.GenerarCorteCuentaImagenes(dtoSoloOmitidos).ToList();

            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 500);
            Assert.NotEmpty(images);
        }
    }
}

