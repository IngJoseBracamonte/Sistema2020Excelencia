using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Common
{
    public class TestDetallePago : DetallePago
    {
        public TestDetallePago(Guid reciboId, CatalogoMetodoPago metodoNav, decimal monto, decimal equivBase)
            : base(reciboId, metodoNav.Nombre, "REF-123", monto, equivBase, 1m, Guid.NewGuid(), metodoNav.Id)
        {
            MetodoPagoNav = metodoNav;
        }
    }

    public class CajaCalculationHelperTests
    {
        [Theory]
        [InlineData("Dolar Efectivo", "Vuelto Efectivo USD")]
        [InlineData("Efectivo BS", "Vuelto Efectivo BS")]
        [InlineData("Pago Movil", "Vuelto Pago Movil")]
        [InlineData("Zelle", "")]
        [InlineData("Punto de Venta", "")]
        public void ObtenerMetodoVueltoAsociado_ReturnsCorrectAssociatedVuelto(string metodo, string expectedVuelto)
        {
            // Act
            var result = CajaCalculationHelper.ObtenerMetodoVueltoAsociado(metodo);

            // Assert
            Assert.Equal(expectedVuelto, result);
        }

        [Fact]
        public void CalcularMetodosEsperados_CalculatesNetAmountsCorrectly()
        {
            // Arrange
            // Note: MetodoPagoNav.Nombre is matched against metodo.Valor in legacy closure logic
            var metodoDolar = new CatalogoMetodoPago("Dólar en Efectivo", "Dolar Efectivo", 1, false, 1);
            var catalogo = new List<CatalogoMetodoPago> { metodoDolar };

            var metodoNav = new CatalogoMetodoPago("Dolar Efectivo", "Dolar Efectivo", 1, false, 1);
            var reciboId = Guid.NewGuid();
            var pagos = new List<DetallePago>
            {
                new TestDetallePago(reciboId, metodoNav, 100m, 100m),
                new TestDetallePago(reciboId, metodoNav, 50m, 50m)
            };

            // Act
            var result = CajaCalculationHelper.CalcularMetodosEsperados(catalogo, pagos);

            // Assert
            Assert.Single(result);
            var resumen = result[0];
            Assert.Equal(150m, resumen.EsperadoIngresoOriginal);
            Assert.Equal(150m, resumen.EsperadoIngresoBase);
            Assert.Equal(0m, resumen.EsperadoVueltosOriginal);
            Assert.Equal(150m, resumen.EsperadoNetoBase);
        }
    }
}
