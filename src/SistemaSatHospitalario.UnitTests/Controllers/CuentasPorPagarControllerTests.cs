using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.WebAPI.Controllers.Inventario;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Controllers
{
    public class CuentasPorPagarControllerTests
    {
        private readonly Mock<IMediator> _mockMediator;
        private readonly Mock<ILogger<CuentasPorPagarController>> _mockLogger;
        private readonly CuentasPorPagarController _controller;

        public CuentasPorPagarControllerTests()
        {
            _mockMediator = new Mock<IMediator>();
            _mockLogger = new Mock<ILogger<CuentasPorPagarController>>();
            _controller = new CuentasPorPagarController(_mockMediator.Object, _mockLogger.Object);
        }

        [Fact]
        public async Task RegistrarPago_WhenDbUpdateExceptionOccurs_ReturnsStatusCode500WithDetailedInnerExceptionMessage()
        {
            // Arrange
            var innerDbError = new Exception("Field 'MontoAbonadoBs' doesn't have a default value");
            var dbUpdateException = new DbUpdateException("An error occurred while saving the entity changes. See the inner exception for details.", innerDbError);

            _mockMediator.Setup(m => m.Send(It.IsAny<RegistrarPagoProveedorCommand>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(dbUpdateException);

            var request = new RegistrarPagoProveedorRequest
            {
                OrdenCompraId = Guid.NewGuid(),
                MontoAbonadoUSD = 0.04m,
                TasaCambio = 852.41m,
                MetodoPago = "Pago Móvil",
                Referencia = "123",
                Observaciones = "Prueba de abono con excepción DB"
            };

            // Act
            var actionResult = await _controller.RegistrarPago(request);

            // Assert
            var objectResult = Assert.IsType<ObjectResult>(actionResult.Result);
            Assert.Equal(500, objectResult.StatusCode);

            // Verificar que no se devuelve el mensaje genérico opaco sino el detalle real de BD
            var responseString = objectResult.Value?.ToString() ?? string.Empty;
            Assert.Contains("Field 'MontoAbonadoBs' doesn't have a default value", responseString);
        }

        [Fact]
        public async Task RegistrarPago_WhenCommandSucceeds_ReturnsOkWithPagoProveedorDto()
        {
            // Arrange
            var expectedDto = new PagoProveedorDto
            {
                Id = Guid.NewGuid(),
                OrdenCompraId = Guid.NewGuid(),
                NumeroFactura = "FAC-20260921111100",
                ProveedorNombre = "PROVEEDOR GENERAL / SIN ASIGNAR",
                MontoAbonadoUSD = 0.04m,
                TasaCambio = 852.41m,
                MontoAbonadoBs = 34.10m,
                MetodoPago = "Pago Móvil",
                Referencia = "123",
                UsuarioId = "admin"
            };

            _mockMediator.Setup(m => m.Send(It.IsAny<RegistrarPagoProveedorCommand>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedDto);

            var request = new RegistrarPagoProveedorRequest
            {
                OrdenCompraId = expectedDto.OrdenCompraId,
                MontoAbonadoUSD = expectedDto.MontoAbonadoUSD,
                TasaCambio = expectedDto.TasaCambio,
                MetodoPago = expectedDto.MetodoPago,
                Referencia = expectedDto.Referencia
            };

            // Act
            var actionResult = await _controller.RegistrarPago(request);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            var resultDto = Assert.IsType<PagoProveedorDto>(okResult.Value);
            Assert.Equal(expectedDto.Id, resultDto.Id);
            Assert.Equal(0.04m, resultDto.MontoAbonadoUSD);
        }

        [Fact]
        public async Task RegistrarPago_WhenInvalidOperationExceptionOccurs_ReturnsBadRequestWithMessage()
        {
            // Arrange
            _mockMediator.Setup(m => m.Send(It.IsAny<RegistrarPagoProveedorCommand>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("El monto abonado excede el saldo pendiente actual."));

            var request = new RegistrarPagoProveedorRequest
            {
                OrdenCompraId = Guid.NewGuid(),
                MontoAbonadoUSD = 500.00m,
                TasaCambio = 852.41m,
                MetodoPago = "Transferencia"
            };

            // Act
            var actionResult = await _controller.RegistrarPago(request);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(actionResult.Result);
            Assert.NotNull(badRequestResult.Value);
            var responseString = badRequestResult.Value.ToString();
            Assert.Contains("El monto abonado excede el saldo pendiente actual.", responseString);
        }

        [Fact]
        public async Task RegistrarPago_WhenRequestIsNull_ReturnsBadRequest()
        {
            // Act
            var actionResult = await _controller.RegistrarPago(null!);

            // Assert
            var badRequestResult = Assert.IsType<BadRequestObjectResult>(actionResult.Result);
            Assert.NotNull(badRequestResult.Value);
        }
    }
}
