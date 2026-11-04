using SistemaSatHospitalario.Core.Application.Common.Helpers;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class TelefonoVenezolanoHelperTests
    {
        [Theory]
        [InlineData("0414", "3519889", "0414-3519889")]
        [InlineData("0416", "3519889", "0416-3519889")]
        [InlineData("0424", "3519889", "0424-3519889")]
        [InlineData("0412", "7654321", "0412-7654321")]
        [InlineData("0273", "5320000", "0273-5320000")]
        public void Formatear_ConCodigoYNumero_DebeConcatenarConGuion(string codigo, string numero, string esperado)
        {
            // Arrange & Act
            var resultado = TelefonoVenezolanoHelper.Formatear(codigo, numero);

            // Assert
            Assert.Equal(esperado, resultado);
        }

        [Fact]
        public void Formatear_NumeroDe7DigitosSinCodigo_DebeAnteponerPrefijo0414()
        {
            // Arrange
            var numeroLocal = "3519889";

            // Act
            var resultado = TelefonoVenezolanoHelper.Formatear(null, numeroLocal);

            // Assert
            Assert.Equal("0414-3519889", resultado);
        }

        [Fact]
        public void Formatear_NumeroCompleto11Digitos_DebeInsertarGuion()
        {
            // Arrange
            var numero11 = "04143519889";

            // Act
            var resultado = TelefonoVenezolanoHelper.Formatear(numero11);

            // Assert
            Assert.Equal("0414-3519889", resultado);
        }

        [Fact]
        public void Formatear_NumeroCompleto10DigitosSinCero_DebeInsertarCeroYGuion()
        {
            // Arrange
            var numero10 = "4143519889";

            // Act
            var resultado = TelefonoVenezolanoHelper.Formatear(numero10);

            // Assert
            Assert.Equal("0414-3519889", resultado);
        }

        [Fact]
        public void Formatear_NumeroYaFormateado_DebeMantenerseIntacto()
        {
            // Arrange
            var formateado = "0416-3519889";

            // Act
            var resultado = TelefonoVenezolanoHelper.Formatear(formateado);

            // Assert
            Assert.Equal("0416-3519889", resultado);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Formatear_VacioONulo_DebeRetornarNoEspecificado(string? entrada)
        {
            // Act
            var resultado = TelefonoVenezolanoHelper.Formatear(entrada);

            // Assert
            Assert.Equal("No especificado", resultado);
        }
    }
}

