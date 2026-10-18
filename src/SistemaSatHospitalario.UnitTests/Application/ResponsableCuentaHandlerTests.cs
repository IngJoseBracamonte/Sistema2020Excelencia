using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ResponsableCuentaHandlerTests
    {
        [Fact]
        public async Task RegistrarOActualizar_DeberiaCrearResponsable_CuandoCuentaNoTeniaResponsable()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var cuenta = new CuentaServicios(Guid.NewGuid(), "Emergencia");
            var cuentasList = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var responsablesList = new List<ResponsableIngreso>().BuildMockDbSet();

            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesList.Object);

            var handler = new RegistrarOActualizarResponsableCuentaCommandHandler(mockContext.Object);

            var command = new RegistrarOActualizarResponsableCuentaCommand
            {
                CuentaId = cuenta.Id,
                Responsable = new ResponsableIngresoDto
                {
                    NombresApellidos = "Roberto Carlos",
                    CedulaPasaporte = "V-12345678",
                    Parentesco = "Padre",
                    TelefonoPrincipal = "0414-5555555",
                    TelefonoSecundario = "0424-6666666",
                    DireccionHabitacion = "Barinas Centro",
                    EsGaranteFinanciero = true,
                    EsContactoEmergencia = true
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Roberto Carlos", result.NombresApellidos);
            Assert.Equal("0414-5555555", result.TelefonoPrincipal);
            Assert.Equal("Padre", result.Parentesco);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RegistrarOActualizar_DeberiaActualizarResponsable_CuandoCuentaYaTeniaResponsable()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var cuenta = new CuentaServicios(Guid.NewGuid(), "Emergencia");
            cuenta.RegistrarResponsableIngreso("Nombre Viejo", "V-000", "Tio", "0412-0000000");

            var cuentasList = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.Object);

            var handler = new RegistrarOActualizarResponsableCuentaCommandHandler(mockContext.Object);

            var command = new RegistrarOActualizarResponsableCuentaCommand
            {
                CuentaId = cuenta.Id,
                Responsable = new ResponsableIngresoDto
                {
                    NombresApellidos = "Nombre Nuevo",
                    CedulaPasaporte = "V-999999",
                    Parentesco = "Madre",
                    TelefonoPrincipal = "0414-7777777",
                    EsGaranteFinanciero = true,
                    EsContactoEmergencia = true
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Nombre Nuevo", result.NombresApellidos);
            Assert.Equal("0414-7777777", result.TelefonoPrincipal);
            Assert.Equal("Madre", result.Parentesco);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetResponsablePorCuenta_DeberiaRetornarDto_CuandoExiste()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var cuentaId = Guid.NewGuid();
            var responsable = new ResponsableIngreso(
                cuentaId,
                "Laura Sanchez",
                "V-17888999",
                "Cónyuge",
                "0416-8889999",
                "0273-5511223",
                "Urb. Alto Barinas",
                true,
                true
            );
            var responsablesList = new List<ResponsableIngreso> { responsable }.BuildMockDbSet();
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesList.Object);

            var handler = new GetResponsablePorCuentaQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetResponsablePorCuentaQuery { CuentaId = cuentaId }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Laura Sanchez", result!.NombresApellidos);
            Assert.Equal("V-17888999", result.CedulaPasaporte);
            Assert.Equal("Cónyuge", result.Parentesco);
            Assert.Equal("0416-8889999", result.TelefonoPrincipal);
        }

        [Fact]
        public async Task GetResponsablePorCuenta_DeberiaRetornarNull_CuandoNoExiste()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var responsablesList = new List<ResponsableIngreso>().BuildMockDbSet();
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesList.Object);

            var handler = new GetResponsablePorCuentaQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetResponsablePorCuentaQuery { CuentaId = Guid.NewGuid() }, CancellationToken.None);

            // Assert
            Assert.Null(result);
        }
    }
}
