using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class RegistrarPagoProveedorCommandHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ICurrentUserService> _mockCurrentUser;
        private readonly RegistrarPagoProveedorCommandHandler _handler;

        public RegistrarPagoProveedorCommandHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockCurrentUser = new Mock<ICurrentUserService>();
            _handler = new RegistrarPagoProveedorCommandHandler(_mockContext.Object, _mockCurrentUser.Object);
        }

        [Fact]
        public async Task Handle_WithValidPartialPayment_CalculatesUSDAndReducesSaldoPendiente()
        {
            // Arrange
            var currentUserId = Guid.NewGuid();
            _mockCurrentUser.Setup(u => u.UserId).Returns(currentUserId);
            _mockCurrentUser.Setup(u => u.UserName).Returns("admin");

            var proveedor = new Proveedor("DROGUERIA CENTRAL", "J-30111222-1", "02125554433", "Caracas");
            var orden = new OrdenCompraInventario("FAC-20260901", DateTime.UtcNow, 100.00m, proveedor.Id, "Compra insumos");
            orden.AsignarProveedor(proveedor);

            var ordenesList = new List<OrdenCompraInventario> { orden };
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = orden.Id,
                MontoAbonadoUSD = 4.00m, // Equivalente de 3400 Bs a tasa 850
                TasaCambio = 850.00m,
                MetodoPago = "Pago Móvil",
                Referencia = "12333252",
                Observaciones = "Abono parcial vía Pago Móvil"
            };

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(4.00m, result.MontoAbonadoUSD);
            Assert.Equal(850.00m, result.TasaCambio);
            Assert.Equal(3400.00m, result.MontoAbonadoBs);
            Assert.Equal("Pago Móvil", result.MetodoPago);
            Assert.Equal("12333252", result.Referencia);
            Assert.Equal(orden.Id, result.OrdenCompraId);
            Assert.Equal(currentUserId.ToString(), result.UsuarioId);

            Assert.Equal(4.00m, orden.TotalAbonadoUSD);
            Assert.Equal(96.00m, orden.SaldoPendienteUSD);
            Assert.Equal("PorPagar", orden.Estado);

            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_WithFullPayment_MarksOrderAsPagado()
        {
            // Arrange
            var currentUserId = Guid.NewGuid();
            _mockCurrentUser.Setup(u => u.UserId).Returns(currentUserId);

            var orden = new OrdenCompraInventario("FAC-20260902", DateTime.UtcNow, 50.00m);
            var ordenesList = new List<OrdenCompraInventario> { orden };
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = orden.Id,
                MontoAbonadoUSD = 50.00m,
                TasaCambio = 850.00m,
                MetodoPago = "Transferencia",
                Referencia = "REF-FULL-50"
            };

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(50.00m, orden.TotalAbonadoUSD);
            Assert.Equal(0.00m, orden.SaldoPendienteUSD);
            Assert.Equal("Pagado", orden.Estado);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_WhenOrderNotFound_ThrowsInvalidOperationException()
        {
            // Arrange
            var ordenesList = new List<OrdenCompraInventario>();
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = Guid.NewGuid(),
                MontoAbonadoUSD = 10.00m,
                TasaCambio = 800.00m,
                MetodoPago = "Transferencia",
                Referencia = "REF-999"
            };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => _handler.Handle(command, CancellationToken.None));
        }

        [Fact]
        public async Task Handle_WhenAmountExceedsPendingBalance_ThrowsInvalidOperationException()
        {
            // Arrange
            var orden = new OrdenCompraInventario("FAC-EXCESS", DateTime.UtcNow, 10.00m);
            var ordenesList = new List<OrdenCompraInventario> { orden };
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = orden.Id,
                MontoAbonadoUSD = 15.00m, // Supera saldo de 10.00m
                TasaCambio = 800.00m,
                MetodoPago = "Zelle",
                Referencia = "REF-OVER"
            };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => _handler.Handle(command, CancellationToken.None));
        }

        [Theory]
        [InlineData(0, 850)]
        [InlineData(-5, 850)]
        [InlineData(10, 0)]
        [InlineData(10, -100)]
        public async Task Handle_WhenAmountOrRateIsNonPositive_ThrowsArgumentOutOfRangeException(decimal amountUSD, decimal rate)
        {
            // Arrange
            var orden = new OrdenCompraInventario("FAC-INVALID", DateTime.UtcNow, 50.00m);
            var ordenesList = new List<OrdenCompraInventario> { orden };
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = orden.Id,
                MontoAbonadoUSD = amountUSD,
                TasaCambio = rate,
                MetodoPago = "Transferencia",
                Referencia = "REF-1"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _handler.Handle(command, CancellationToken.None));
        }

        [Fact]
        public async Task Handle_WhenMetodoPagoIsWhiteSpace_ThrowsArgumentException()
        {
            // Arrange
            var orden = new OrdenCompraInventario("FAC-NOMETODO", DateTime.UtcNow, 50.00m);
            var ordenesList = new List<OrdenCompraInventario> { orden };
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var command = new RegistrarPagoProveedorCommand
            {
                OrdenCompraId = orden.Id,
                MontoAbonadoUSD = 10.00m,
                TasaCambio = 800.00m,
                MetodoPago = "   ",
                Referencia = "REF-1"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(() => _handler.Handle(command, CancellationToken.None));
        }
    }
}
