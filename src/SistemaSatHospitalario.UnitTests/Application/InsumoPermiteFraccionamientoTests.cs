using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class InsumoPermiteFraccionamientoTests
    {
        [Fact]
        public void Insumo_CreatedWithUnidad_ShouldForcePermiteFraccionamientoFalse()
        {
            // Arrange & Act
            var insumo = new Insumo(
                codigo: "INS-JERINGA-10",
                nombre: "Jeringa 10cc Descartable",
                stockActual: 100m,
                unidadMedidaBase: UnidadMedidaEnum.UNIDAD,
                costoUnitarioBaseUSD: 0.50m,
                permiteFraccionamiento: true // Se intenta pasar true para una unidad indivisible
            );

            // Assert: Las unidades indivisibles deben ser siempre PermiteFraccionamiento = false
            Assert.False(insumo.PermiteFraccionamiento);
        }

        [Fact]
        public void Insumo_CreatedWithMlOrMg_ShouldPreservePermiteFraccionamientoTrue()
        {
            // Arrange & Act
            var insumoLiquido = new Insumo(
                codigo: "MED-DIPIRONA-AMP",
                nombre: "Dipirona 1g/2ml",
                stockActual: 50m,
                unidadMedidaBase: UnidadMedidaEnum.ML,
                costoUnitarioBaseUSD: 1.20m,
                permiteFraccionamiento: true
            );

            // Assert: Líquidos y polvos sí permiten fraccionamiento
            Assert.True(insumoLiquido.PermiteFraccionamiento);
        }

        [Fact]
        public void UnidadMedidaConstants_EsUnidadEntera_ShouldIdentifyUnitTokensCorrectly()
        {
            // Assert
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("UNIDAD"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("UND"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("UD"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("U"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("PZA"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("PIEZA"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("CAJA"));
            Assert.True(UnidadMedidaConstants.EsUnidadEntera("AMPOLLA"));

            Assert.False(UnidadMedidaConstants.EsUnidadEntera("ML"));
            Assert.False(UnidadMedidaConstants.EsUnidadEntera("L"));
            Assert.False(UnidadMedidaConstants.EsUnidadEntera("MG"));
            Assert.False(UnidadMedidaConstants.EsUnidadEntera("G"));
            Assert.False(UnidadMedidaConstants.EsUnidadEntera("KG"));
            Assert.False(UnidadMedidaConstants.EsUnidadEntera(null));
        }

        [Fact]
        public async Task GetUnifiedCatalog_ShouldSetPermiteFraccionamientoFalse_WhenInsumoIsPorUnidad()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<GetUnifiedCatalogQueryHandler>>();

            var insumoUnidad = new Insumo(
                codigo: "INS-GUANTE-M",
                nombre: "Guantes Quirúrgicos M",
                stockActual: 20m,
                unidadMedidaBase: UnidadMedidaEnum.UNIDAD,
                costoUnitarioBaseUSD: 2.0m,
                permiteFraccionamiento: false
            );

            var insumosList = new List<Insumo> { insumoUnidad }.BuildMockDbSet();
            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var sugerenciasList = new List<ServicioSugerencia>().BuildMockDbSet();
            var preciosConvenioList = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetasDbSet = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var tasasDbSet = new List<TasaCambio> { new TasaCambio(60.0m) }.BuildMockDbSet();

            mockContext.Setup(c => c.Insumos).Returns(insumosList.Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(sugerenciasList.Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenioList.Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetasDbSet.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasasDbSet.Object);

            var handler = new GetUnifiedCatalogQueryHandler(mockContext.Object, mockLegacyRepo.Object, mockLogger.Object);

            // Act
            var result = await handler.Handle(new GetUnifiedCatalogQuery(), CancellationToken.None);

            // Assert
            var item = result.FirstOrDefault(x => x.Codigo == "INS-GUANTE-M");
            Assert.NotNull(item);
            Assert.False(item.PermiteFraccionamiento);
        }

        [Fact]
        public async Task GetUnifiedCatalog_ShouldSetPermiteFraccionamientoFalse_WhenServicioClinicoIsPorUnidad()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<GetUnifiedCatalogQueryHandler>>();

            var servicio = new ServicioClinico("SRV-CURA-01", "Curación Simple", 15m, "Servicio")
            {
                UnidadMedida = "UND",
                PermiteFraccionamiento = true // Legacy flag en true, pero es unidad entera
            };

            var insumosList = new List<Insumo>().BuildMockDbSet();
            var serviciosList = new List<ServicioClinico> { servicio }.BuildMockDbSet();
            var sugerenciasList = new List<ServicioSugerencia>().BuildMockDbSet();
            var preciosConvenioList = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetasDbSet = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var tasasDbSet = new List<TasaCambio> { new TasaCambio(60.0m) }.BuildMockDbSet();

            mockContext.Setup(c => c.Insumos).Returns(insumosList.Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(sugerenciasList.Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenioList.Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetasDbSet.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasasDbSet.Object);

            var handler = new GetUnifiedCatalogQueryHandler(mockContext.Object, mockLegacyRepo.Object, mockLogger.Object);

            // Act
            var result = await handler.Handle(new GetUnifiedCatalogQuery(), CancellationToken.None);

            // Assert
            var item = result.FirstOrDefault(x => x.Codigo == "SRV-CURA-01");
            Assert.NotNull(item);
            Assert.False(item.PermiteFraccionamiento);
        }

        [Fact]
        public async Task CargarServicioACuenta_ShouldThrow_WhenInsumoIsPorUnidadAndQuantityHasDecimals()
        {
            // Arrange
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockExternaService = new Mock<IOrdenExternaService>();
            var mockContext = new Mock<IApplicationDbContext>();
            var mockMapperService = new Mock<IHonorariumMapperService>();
            var mockInventoryService = new Mock<IInventoryService>();
            var mockLegacyLabRepo = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<CargarServicioACuentaCommandHandler>>();
            var mockUserService = new Mock<ICurrentUserService>();
            var mockAreaValidationService = new Mock<IAreaClinicaValidationService>();
            var mockStrategyFactory = new Mock<IServiceLoadingStrategyFactory>();

            mockUserService.Setup(u => u.UserId).Returns(Guid.NewGuid());
            mockAreaValidationService.Setup(v => v.ValidateAreaClinicaExistsOrThrowAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141112233");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var svcId = Guid.NewGuid();
            var insumoUnidad = new Insumo(
                codigo: "INS-JERINGA-5",
                nombre: "Jeringa 5cc",
                stockActual: 10m,
                unidadMedidaBase: UnidadMedidaEnum.UNIDAD,
                costoUnitarioBaseUSD: 0.8m,
                permiteFraccionamiento: false
            );
            typeof(Insumo).GetProperty("Id")!.SetValue(insumoUnidad, svcId);

            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            var insumosDbSet = new List<Insumo> { insumoUnidad }.BuildMockDbSet();
            var serviciosDbSet = new List<ServicioClinico>().BuildMockDbSet();
            var cuentasDbSet = new List<CuentaServicios>().BuildMockDbSet();

            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);
            mockContext.Setup(c => c.Insumos).Returns(insumosDbSet.Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosDbSet.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            var handler = new CargarServicioACuentaCommandHandler(
                mockBillingRepo.Object,
                mockExternaService.Object,
                mockContext.Object,
                mockMapperService.Object,
                mockInventoryService.Object,
                mockLegacyLabRepo.Object,
                mockLogger.Object,
                mockUserService.Object,
                mockAreaValidationService.Object,
                mockStrategyFactory.Object
            );

            var command = new CargarServicioACuentaCommand
            {
                PacienteId = pacienteId,
                ServicioId = svcId.ToString(),
                Descripcion = "Jeringa 5cc",
                Precio = 0.8m,
                Honorario = 0m,
                Cantidad = 1.5m, // Intento de cargar decimal en insumo por unidad
                TipoServicio = "Insumo"
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
            Assert.Contains("se dispensa por unidad entera y no permite cantidades decimales", ex.Message);
        }
    }
}
