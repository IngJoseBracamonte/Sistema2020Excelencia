using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CargarServicioACuentaCommandHandlerTests
    {
        private readonly Mock<IBillingRepository> _mockBillingRepo;
        private readonly Mock<IOrdenExternaService> _mockExternaService;
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<IHonorariumMapperService> _mockMapperService;
        private readonly Mock<IInventoryService> _mockInventoryService;
        private readonly Mock<ILegacyLabRepository> _mockLegacyLabRepo;
        private readonly Mock<ILogger<CargarServicioACuentaCommandHandler>> _mockLogger;
        private readonly Mock<ICurrentUserService> _mockUserService;
        private readonly Mock<IAreaClinicaValidationService> _mockAreaValidationService;
        private readonly Mock<IServiceLoadingStrategyFactory> _mockStrategyFactory;

        public CargarServicioACuentaCommandHandlerTests()
        {
            _mockBillingRepo = new Mock<IBillingRepository>();
            _mockExternaService = new Mock<IOrdenExternaService>();
            _mockContext = new Mock<IApplicationDbContext>();
            _mockMapperService = new Mock<IHonorariumMapperService>();
            _mockInventoryService = new Mock<IInventoryService>();
            _mockLegacyLabRepo = new Mock<ILegacyLabRepository>();
            _mockLogger = new Mock<ILogger<CargarServicioACuentaCommandHandler>>();
            _mockUserService = new Mock<ICurrentUserService>();
            _mockAreaValidationService = new Mock<IAreaClinicaValidationService>();
            _mockStrategyFactory = new Mock<IServiceLoadingStrategyFactory>();

            _mockUserService.Setup(u => u.UserId).Returns(Guid.NewGuid());
            _mockAreaValidationService.Setup(v => v.ValidateAreaClinicaExistsOrThrowAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task Handle_Should_ChargeService_Without_SupervisorKey_EvenIfPriceDiffers()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            var sedeId = SeedConstants.SedeId_Emergencia;

            var paciente = new PacienteAdmision("V-12345678", "JOSE BRACAMONTE", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Emergencia", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var servicioClinico = new ServicioClinico("INS-001", "COMPRESA SUMEDIB", 0m, "Insumo");
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioClinico, serviceId);

            var mockPacientesDbSet = CreateMockDbSet(new List<PacienteAdmision> { paciente });
            var mockServiciosDbSet = CreateMockDbSet(new List<ServicioClinico> { servicioClinico });
            var mockInsumosDbSet = CreateMockDbSet(new List<Insumo>());
            var mockAreasDbSet = CreateMockDbSet(new List<AreaClinica>());
            var mockSedesDbSet = CreateMockDbSet(new List<Sede>());
            var mockDetallesDbSet = CreateMockDbSet(new List<DetalleServicioCuenta>());
            var mockMedicosDbSet = CreateMockDbSet(new List<Medico>());
            var mockConfigDbSet = CreateMockDbSet(new List<ConfiguracionGeneral> { new ConfiguracionGeneral("HOSP", "J-0", 16m, "1234", false, false) });

            _mockContext.Setup(c => c.PacientesAdmision).Returns(mockPacientesDbSet.Object);
            _mockContext.Setup(c => c.ServiciosClinicos).Returns(mockServiciosDbSet.Object);
            _mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            _mockContext.Setup(c => c.AreasClinicas).Returns(mockAreasDbSet.Object);
            _mockContext.Setup(c => c.Sedes).Returns(mockSedesDbSet.Object);
            _mockContext.Setup(c => c.DetallesServicioCuenta).Returns(mockDetallesDbSet.Object);
            _mockContext.Setup(c => c.Medicos).Returns(mockMedicosDbSet.Object);
            _mockContext.Setup(c => c.ConfiguracionGeneral).Returns(mockConfigDbSet.Object);

            _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            var mockStrategy = new Mock<IServiceLoadingStrategy>();
            mockStrategy.Setup(s => s.ExecuteAsync(It.IsAny<CargarServicioACuentaCommand>(), It.IsAny<CuentaServicios>(), It.IsAny<PacienteAdmision>(), It.IsAny<DetalleServicioCuenta>(), It.IsAny<ServicioClinico>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _mockStrategyFactory.Setup(f => f.GetStrategy(It.IsAny<string>(), It.IsAny<ServicioClinico>()))
                .Returns(mockStrategy.Object);

            var handler = new CargarServicioACuentaCommandHandler(
                _mockBillingRepo.Object,
                _mockExternaService.Object,
                _mockContext.Object,
                _mockMapperService.Object,
                _mockInventoryService.Object,
                _mockLegacyLabRepo.Object,
                _mockLogger.Object,
                _mockUserService.Object,
                _mockAreaValidationService.Object,
                _mockStrategyFactory.Object
            );

            var command = new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                ServicioId = serviceId.ToString(),
                Descripcion = "COMPRESA SUMEDIB",
                Precio = 2.50m,
                Honorario = 0m,
                Cantidad = 1,
                TipoServicio = "Medicamento",
                SedeId = sedeId,
                SupervisorKey = null, // Sin clave de supervisor
                IsPrivilegedUser = false
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(cuentaId, result.CuentaId);
            _mockInventoryService.Verify(i => i.DeductInventoryForServiceDetailAsync(
                It.Is<DeductServiceContext>(ctx => ctx.CantidadServicio == 1m && ctx.CuentaId == cuentaId && ctx.SedeId == sedeId),
                It.IsAny<CancellationToken>()
            ), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_Use_Exact_SedeId_For_Inventory_Deduction_When_SedeId_Is_Provided()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var exactSedeId = SeedConstants.SedeId_Emergencia;

            var paciente = new PacienteAdmision("V-87654321", "PACIENTE TEST", null);
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Emergencia", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var mockPacientesDbSet = CreateMockDbSet(new List<PacienteAdmision> { paciente });
            var mockServiciosDbSet = CreateMockDbSet(new List<ServicioClinico>());
            var mockInsumosDbSet = CreateMockDbSet(new List<Insumo>());
            var mockAreasDbSet = CreateMockDbSet(new List<AreaClinica>());
            var mockSedesDbSet = CreateMockDbSet(new List<Sede>());
            var mockDetallesDbSet = CreateMockDbSet(new List<DetalleServicioCuenta>());
            var mockMedicosDbSet = CreateMockDbSet(new List<Medico>());
            var mockConfigDbSet = CreateMockDbSet(new List<ConfiguracionGeneral>());

            _mockContext.Setup(c => c.PacientesAdmision).Returns(mockPacientesDbSet.Object);
            _mockContext.Setup(c => c.ServiciosClinicos).Returns(mockServiciosDbSet.Object);
            _mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            _mockContext.Setup(c => c.AreasClinicas).Returns(mockAreasDbSet.Object);
            _mockContext.Setup(c => c.Sedes).Returns(mockSedesDbSet.Object);
            _mockContext.Setup(c => c.DetallesServicioCuenta).Returns(mockDetallesDbSet.Object);
            _mockContext.Setup(c => c.Medicos).Returns(mockMedicosDbSet.Object);
            _mockContext.Setup(c => c.ConfiguracionGeneral).Returns(mockConfigDbSet.Object);

            _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            var mockStrategy = new Mock<IServiceLoadingStrategy>();
            mockStrategy.Setup(s => s.ExecuteAsync(It.IsAny<CargarServicioACuentaCommand>(), It.IsAny<CuentaServicios>(), It.IsAny<PacienteAdmision>(), It.IsAny<DetalleServicioCuenta>(), It.IsAny<ServicioClinico>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _mockStrategyFactory.Setup(f => f.GetStrategy(It.IsAny<string>(), It.IsAny<ServicioClinico>()))
                .Returns(mockStrategy.Object);

            var handler = new CargarServicioACuentaCommandHandler(
                _mockBillingRepo.Object,
                _mockExternaService.Object,
                _mockContext.Object,
                _mockMapperService.Object,
                _mockInventoryService.Object,
                _mockLegacyLabRepo.Object,
                _mockLogger.Object,
                _mockUserService.Object,
                _mockAreaValidationService.Object,
                _mockStrategyFactory.Object
            );

            var command = new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                ServicioId = Guid.NewGuid().ToString(),
                Descripcion = "INSUMO GENERAL",
                Precio = 5m,
                Cantidad = 2,
                TipoServicio = "Insumo",
                SedeId = exactSedeId
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            _mockInventoryService.Verify(i => i.DeductInventoryForServiceDetailAsync(
                It.Is<DeductServiceContext>(ctx => ctx.CantidadServicio == 2m && ctx.CuentaId == cuentaId && ctx.SedeId == exactSedeId),
                It.IsAny<CancellationToken>()
            ), Times.Once);
        }

        [Fact]
         public async Task Handle_Should_Create_DetalleServicioCuenta_With_Valid_TipoServicioId_And_UsuarioCargaId_Without_Relying_On_Legacy_Strings()
         {
             // Arrange
             var pacienteId = Guid.NewGuid();
             var cuentaId = Guid.NewGuid();
             var serviceId = Guid.NewGuid();
             var userId = Guid.NewGuid();

             _mockUserService.Setup(u => u.UserId).Returns(userId);

             var paciente = new PacienteAdmision("V-11223344", "TEST NORMALIZACION", null);
             typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

             var cuenta = new CuentaServicios(pacienteId, "Emergencia", null, null, null, null, userId);
             typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

             var servicioClinico = new ServicioClinico("MED-001", "PARACETAMOL 500MG", 10m, "Medicamento");
             typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioClinico, serviceId);

             DetalleServicioCuenta? addedDetalle = null;
             var mockDetallesList = new List<DetalleServicioCuenta>();
             var mockDetallesDbSet = CreateMockDbSet(mockDetallesList);
             mockDetallesDbSet.Setup(d => d.Add(It.IsAny<DetalleServicioCuenta>()))
                 .Callback<DetalleServicioCuenta>(d => {
                     addedDetalle = d;
                     mockDetallesList.Add(d);
                 });

             _mockContext.Setup(c => c.PacientesAdmision).Returns(CreateMockDbSet(new List<PacienteAdmision> { paciente }).Object);
             _mockContext.Setup(c => c.ServiciosClinicos).Returns(CreateMockDbSet(new List<ServicioClinico> { servicioClinico }).Object);
             _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo>()).Object);
             _mockContext.Setup(c => c.AreasClinicas).Returns(CreateMockDbSet(new List<AreaClinica>()).Object);
             _mockContext.Setup(c => c.Sedes).Returns(CreateMockDbSet(new List<Sede>()).Object);
             _mockContext.Setup(c => c.DetallesServicioCuenta).Returns(mockDetallesDbSet.Object);
             _mockContext.Setup(c => c.Medicos).Returns(CreateMockDbSet(new List<Medico>()).Object);
             _mockContext.Setup(c => c.ConfiguracionGeneral).Returns(CreateMockDbSet(new List<ConfiguracionGeneral>()).Object);

             _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(cuenta);

             var mockStrategy = new Mock<IServiceLoadingStrategy>();
             mockStrategy.Setup(s => s.ExecuteAsync(It.IsAny<CargarServicioACuentaCommand>(), It.IsAny<CuentaServicios>(), It.IsAny<PacienteAdmision>(), It.IsAny<DetalleServicioCuenta>(), It.IsAny<ServicioClinico>(), It.IsAny<CancellationToken>()))
                 .Returns(Task.CompletedTask);

             _mockStrategyFactory.Setup(f => f.GetStrategy(It.IsAny<string>(), It.IsAny<ServicioClinico>()))
                 .Returns(mockStrategy.Object);

             var handler = new CargarServicioACuentaCommandHandler(
                 _mockBillingRepo.Object,
                 _mockExternaService.Object,
                 _mockContext.Object,
                 _mockMapperService.Object,
                 _mockInventoryService.Object,
                 _mockLegacyLabRepo.Object,
                 _mockLogger.Object,
                 _mockUserService.Object,
                 _mockAreaValidationService.Object,
                 _mockStrategyFactory.Object
             );

             var command = new CargarServicioACuentaCommand
             {
                 CuentaId = cuentaId,
                 PacienteId = pacienteId,
                 ServicioId = serviceId.ToString(),
                 Descripcion = "PARACETAMOL 500MG",
                 Precio = 10m,
                 Cantidad = 1,
                 TipoServicio = "Medicamento"
             };

             // Act
             var result = await handler.Handle(command, CancellationToken.None);

             // Assert: DetalleServicioCuenta debe tener TipoServicioId relacional válido y UsuarioCargaId
             Assert.NotNull(result);
             Assert.NotNull(addedDetalle);
             Assert.Equal(TipoServicioConstants.Insumo, addedDetalle.TipoServicioId);
             Assert.Equal(userId, addedDetalle.UsuarioCargaId);
         }

        [Fact]
        public async Task Handle_Should_Load_Legacy_Bom_Service_Without_Requiring_Doctor()
        {
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            var insumoId = Guid.NewGuid();
            var sedeId = SeedConstants.SedeId_Emergencia;

            var paciente = new PacienteAdmision("V-99887766", "PACIENTE COMBO BOM", null);
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Emergencia", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var servicio = new ServicioClinico("KIT01", "KIT ANESTESIA EPIDURAL", 25m, "SERVICIO")
            {
                TipoServicioId = TipoServicioConstants.Medico,
                Category = SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Other,
                RequiereInventario = false
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicio, serviceId);

            var receta = new ServicioInsumoReceta(
                serviceId,
                insumoId,
                2m,
                SistemaSatHospitalario.Core.Domain.Enums.UnidadMedidaEnum.UNIDAD);

            DetalleServicioCuenta? addedDetalle = null;
            var detalles = new List<DetalleServicioCuenta>();
            var detallesDbSet = CreateMockDbSet(detalles);
            detallesDbSet.Setup(d => d.Add(It.IsAny<DetalleServicioCuenta>()))
                .Callback<DetalleServicioCuenta>(detalle =>
                {
                    addedDetalle = detalle;
                    detalles.Add(detalle);
                });

            _mockContext.Setup(c => c.PacientesAdmision).Returns(CreateMockDbSet(new List<PacienteAdmision> { paciente }).Object);
            _mockContext.Setup(c => c.ServiciosClinicos).Returns(CreateMockDbSet(new List<ServicioClinico> { servicio }).Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(CreateMockDbSet(new List<ServicioInsumoReceta> { receta }).Object);
            _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo>()).Object);
            _mockContext.Setup(c => c.AreasClinicas).Returns(CreateMockDbSet(new List<AreaClinica>()).Object);
            _mockContext.Setup(c => c.Sedes).Returns(CreateMockDbSet(new List<Sede>()).Object);
            _mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesDbSet.Object);
            _mockContext.Setup(c => c.Medicos).Returns(CreateMockDbSet(new List<Medico>()).Object);
            _mockContext.Setup(c => c.ConfiguracionGeneral).Returns(CreateMockDbSet(new List<ConfiguracionGeneral>()).Object);

            _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            var mockStrategy = new Mock<IServiceLoadingStrategy>();
            mockStrategy.Setup(s => s.ExecuteAsync(
                    It.IsAny<CargarServicioACuentaCommand>(),
                    It.IsAny<CuentaServicios>(),
                    It.IsAny<PacienteAdmision>(),
                    It.IsAny<DetalleServicioCuenta>(),
                    It.IsAny<ServicioClinico>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _mockStrategyFactory.Setup(f => f.GetStrategy(It.IsAny<string>(), It.IsAny<ServicioClinico>()))
                .Returns(mockStrategy.Object);

            var handler = new CargarServicioACuentaCommandHandler(
                _mockBillingRepo.Object,
                _mockExternaService.Object,
                _mockContext.Object,
                _mockMapperService.Object,
                _mockInventoryService.Object,
                _mockLegacyLabRepo.Object,
                _mockLogger.Object,
                _mockUserService.Object,
                _mockAreaValidationService.Object,
                _mockStrategyFactory.Object);

            var command = new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                ServicioId = serviceId.ToString(),
                Descripcion = "KIT ANESTESIA EPIDURAL",
                Precio = 25m,
                Honorario = 0m,
                Cantidad = 2m,
                TipoServicio = "SERVICIO",
                SedeId = sedeId,
                MedicoId = null
            };

            var result = await handler.Handle(command, CancellationToken.None);

            Assert.NotNull(result);
            Assert.NotNull(addedDetalle);
            Assert.Equal(TipoServicioConstants.Insumo, addedDetalle!.TipoServicioId);
            Assert.True(servicio.RequiereInventario);
            _mockStrategyFactory.Verify(f => f.GetStrategy(
                "SERVICIO",
                It.Is<ServicioClinico>(s => s.RequiereInventario && s.TipoServicioId == TipoServicioConstants.Medico)),
                Times.Once);
            _mockInventoryService.Verify(i => i.DeductInventoryForServiceDetailAsync(
                It.Is<DeductServiceContext>(ctx => ctx.CantidadServicio == 2m && ctx.CuentaId == cuentaId && ctx.SedeId == sedeId),
                It.IsAny<CancellationToken>()),
                Times.Once);
        }

        private static Mock<DbSet<T>> CreateMockDbSet<T>(List<T> elements) where T : class
        {
            return elements.BuildMockDbSet();
        }
    }
}
