using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Domain;

public class ProveedorRetencionTests
{
    [Fact]
    public void Constructor_ConValoresPorDefecto_AsignaRetencion75Porciento()
    {
        // Arrange & Act
        var proveedor = new Proveedor("J-12345678-0", "DROGUERIA TEST C.A.");

        // Assert
        Assert.NotNull(proveedor);
        Assert.Equal("J-12345678-0", proveedor.RIF);
        Assert.Equal("DROGUERIA TEST C.A.", proveedor.RazonSocial);
        Assert.Equal(75.00m, proveedor.PorcentajeRetencionIva);
        Assert.True(proveedor.Activo);
    }

    [Theory]
    [InlineData(0.00)]
    [InlineData(75.00)]
    [InlineData(100.00)]
    public void Constructor_ConPorcentajeRetencionPersonalizado_AsignaValorCorrecto(decimal porcentaje)
    {
        // Arrange & Act
        var proveedor = new Proveedor("J-99887766-5", "FARMACEUTICA ESPECIAL", "Av. Principal", "0212-5551234", porcentaje);

        // Assert
        Assert.Equal(porcentaje, proveedor.PorcentajeRetencionIva);
    }

    [Fact]
    public void Constructor_ConPorcentajeInvalido_LanzaArgumentOutOfRangeException()
    {
        // Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => 
            new Proveedor("J-11111111-1", "PROV INVALIDO", null, null, -5m));

        Assert.Throws<ArgumentOutOfRangeException>(() => 
            new Proveedor("J-11111111-1", "PROV INVALIDO", null, null, 105m));
    }

    [Fact]
    public void ActualizarRetencionIva_ConValorValido_ModificaPorcentaje()
    {
        // Arrange
        var proveedor = new Proveedor("J-22222222-2", "DROGUERIA NORMAL", null, null, 75m);

        // Act
        proveedor.ActualizarRetencionIva(0m);

        // Assert
        Assert.Equal(0m, proveedor.PorcentajeRetencionIva);
    }
}
