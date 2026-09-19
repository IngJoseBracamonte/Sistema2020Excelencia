using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class UpdateTasaCambioCommandHandlerTests
    {
        [Fact]
        public async Task Handle_Should_DeactivateExistingRates_And_AddNewRate_When_MontoIsValid()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockNotificationService = new Mock<ITasaNotificationService>();

            var tasaPrevia1 = new TasaCambio(36.50m);
            var tasaPrevia2 = new TasaCambio(40.00m);
            var tasasList = new List<TasaCambio> { tasaPrevia1, tasaPrevia2 };
            var mockDbSet = tasasList.BuildMockDbSet();

            mockContext.Setup(c => c.TasaCambio).Returns(mockDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                       .ReturnsAsync(1);

            var handler = new UpdateTasaCambioCommandHandler(mockContext.Object, mockNotificationService.Object);
            var command = new UpdateTasaCambioCommand { Monto = 849.56m };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.False(tasaPrevia1.Activo);
            Assert.False(tasaPrevia2.Activo);

            mockDbSet.Verify(m => m.Add(It.Is<TasaCambio>(t => t.Monto == 849.56m && t.Activo)), Times.Once);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            mockNotificationService.Verify(n => n.NotifyTasaUpdatedAsync(849.56m, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(-849.56)]
        public async Task Handle_Should_ThrowArgumentException_When_MontoIsZeroOrNegative(decimal montoInvalido)
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockNotificationService = new Mock<ITasaNotificationService>();

            var handler = new UpdateTasaCambioCommandHandler(mockContext.Object, mockNotificationService.Object);
            var command = new UpdateTasaCambioCommand { Monto = montoInvalido };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<ArgumentException>(() => handler.Handle(command, CancellationToken.None));
            Assert.Contains("mayor a cero", ex.Message, StringComparison.OrdinalIgnoreCase);

            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
            mockNotificationService.Verify(n => n.NotifyTasaUpdatedAsync(It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Handle_Should_WorkSuccessfully_When_NoPreviousRatesExist()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockNotificationService = new Mock<ITasaNotificationService>();

            var tasasVacias = new List<TasaCambio>();
            var mockDbSet = tasasVacias.BuildMockDbSet();

            mockContext.Setup(c => c.TasaCambio).Returns(mockDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                       .ReturnsAsync(1);

            var handler = new UpdateTasaCambioCommandHandler(mockContext.Object, mockNotificationService.Object);
            var command = new UpdateTasaCambioCommand { Monto = 849.56m };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            mockDbSet.Verify(m => m.Add(It.Is<TasaCambio>(t => t.Monto == 849.56m && t.Activo)), Times.Once);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            mockNotificationService.Verify(n => n.NotifyTasaUpdatedAsync(849.56m, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
