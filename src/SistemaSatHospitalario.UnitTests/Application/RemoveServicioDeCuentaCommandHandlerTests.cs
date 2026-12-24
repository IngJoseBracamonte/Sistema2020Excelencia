using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class RemoveServicioDeCuentaCommandHandlerTests
    {
        [Fact]
        public async Task Handle_Should_RestoreInventoryForParentAndChildDetails_BeforeRemovingThem()
        {
            // Arrange
            var cuenta = new CuentaServicios(Guid.NewGuid(), "Particular");
            var parent = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "KIT MEDICAMENTO COMPUESTO",
                new ServicioItemPrecios(25m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioTexto: "MEDICAMENTO"));

            var child = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "COMPONENTE DEL KIT",
                new ServicioItemPrecios(0m, 0m, 1m),
                new DetalleServicioConfig(
                    DetallePadreId: parent.Id,
                    TipoServicioTexto: "INSUMO"));

            var repository = new Mock<IBillingRepository>();
            repository
                .Setup(x => x.ObtenerCuentaPorIdAsync(cuenta.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);
            repository
                .Setup(x => x.GuardarCambiosAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var inventory = new Mock<IInventoryService>();
            inventory
                .Setup(x => x.RestoreInventoryForServiceDetailAsync(
                    It.IsAny<Guid>(),
                    cuenta.Id,
                    null,
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            var handler = new RemoveServicioDeCuentaCommandHandler(
                repository.Object,
                context: null,
                inventoryService: inventory.Object);

            // Act
            var result = await handler.Handle(
                new RemoveServicioDeCuentaCommand
                {
                    CuentaId = cuenta.Id,
                    DetalleId = parent.Id
                },
                CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Empty(cuenta.Detalles);
            inventory.Verify(
                x => x.RestoreInventoryForServiceDetailAsync(
                    parent.Id,
                    cuenta.Id,
                    null,
                    It.IsAny<CancellationToken>()),
                Times.Once);
            inventory.Verify(
                x => x.RestoreInventoryForServiceDetailAsync(
                    child.Id,
                    cuenta.Id,
                    null,
                    It.IsAny<CancellationToken>()),
                Times.Once);
            repository.Verify(
                x => x.GuardarCambiosAsync(It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
