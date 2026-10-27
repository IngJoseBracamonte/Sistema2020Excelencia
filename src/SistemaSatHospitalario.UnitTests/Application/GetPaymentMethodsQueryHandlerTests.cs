using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetPaymentMethodsQueryHandlerTests
    {
        [Fact]
        public async Task Handle_Should_ReturnPaymentMethods_WithCurrencyMetadata_FromDatabase()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();

            var metodoUSD = new CatalogoMetodoPago("Efectivo Dólar ($)", "Efectivo Dolar", 1, esVuelto: false, orden: 1);
            var metodoVES = new CatalogoMetodoPago("Pago Móvil (Bs.)", "Pago Movil", 2, esVuelto: true, orden: 2);

            var metodos = new List<CatalogoMetodoPago> { metodoUSD, metodoVES };
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodos.BuildMockDbSet().Object);

            var handler = new GetPaymentMethodsQueryHandler(mockContext.Object);
            var query = new GetPaymentMethodsQuery { SoloActivos = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);

            var itemUSD = result[0];
            Assert.Equal("Efectivo Dólar ($)", itemUSD.Name);
            Assert.Equal("Efectivo Dólar ($)", itemUSD.Nombre);
            Assert.True(itemUSD.IsUSD);
            Assert.True(itemUSD.EsUSD);
            Assert.False(itemUSD.IsVuelto);
            Assert.False(itemUSD.EsVuelto);
            Assert.Equal(1, itemUSD.GrupoMoneda);
            Assert.Equal("USD", itemUSD.MonedaCodigo);
            Assert.Equal("$", itemUSD.MonedaSimbolo);
            Assert.True(itemUSD.EsBaseUsd);

            var itemVES = result[1];
            Assert.Equal("Pago Móvil (Bs.)", itemVES.Name);
            Assert.False(itemVES.IsUSD);
            Assert.True(itemVES.IsVuelto);
            Assert.True(itemVES.EsVuelto);
            Assert.Equal(2, itemVES.GrupoMoneda);
            Assert.Equal("VES", itemVES.MonedaCodigo);
            Assert.Equal("Bs.", itemVES.MonedaSimbolo);
            Assert.False(itemVES.EsBaseUsd);

            // Validar que la serialización JSON no provoque recursión infinita (StackOverflowException)
            var json = JsonSerializer.Serialize(result);
            Assert.Contains("\"EsVuelto\":true", json);
        }

        [Fact]
        public void PaymentMethodDto_AliasProperties_Should_MapCorrectlyWithoutRecursion()
        {
            // Arrange
            var dto = new PaymentMethodDto();

            // Act
            dto.Nombre = "Transferencia Bs";
            dto.Valor = "Transferencia";
            dto.EsUSD = false;
            dto.EsVuelto = true;

            // Assert
            Assert.Equal("Transferencia Bs", dto.Name);
            Assert.Equal("Transferencia Bs", dto.Nombre);
            Assert.Equal("Transferencia", dto.Value);
            Assert.Equal("Transferencia", dto.Valor);
            Assert.False(dto.IsUSD);
            Assert.False(dto.EsUSD);
            Assert.True(dto.IsVuelto);
            Assert.True(dto.EsVuelto);
        }
    }
}
