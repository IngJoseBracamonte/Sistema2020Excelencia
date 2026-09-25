using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Domain;

public class OrdenCompraInventarioIvaRetencionTests
{
    [Fact]
    public void Constructor_ConRetencion75Porciento_CalculaIvaRetenidoYSaldoNetoProveedorCorrectamente()
    {
        // Caso DROCAR: Base 41.03$, Exento 0.00$, IVA 16% (6.56$), Retención 75%
        var numeroFactura = "FAC-00019826";
        var fechaEmision = new DateTime(2026, 9, 23);
        decimal baseImponible = 41.03m;
        decimal exento = 0.00m;
        decimal iva = 6.56m;
        decimal porcentajeRetencion = 75.00m;

        var orden = new OrdenCompraInventario(
            numeroFactura,
            fechaEmision,
            new DesgloseTributario(baseImponible, exento, iva, porcentajeRetencion),
            proveedorId: Guid.NewGuid(),
            observaciones: "Compra DROCAR con retención SENIAT 75%"
        );

        // Verificaciones
        Assert.Equal("FAC-00019826", orden.NumeroFactura);
        Assert.Equal(41.03m, orden.MontoBaseImponibleUSD);
        Assert.Equal(0.00m, orden.MontoExentoUSD);
        Assert.Equal(6.56m, orden.MontoIvaUSD);
        Assert.Equal(75.00m, orden.PorcentajeRetencionIva);
        // IVA Retenido: 6.56 * 0.75 = 4.92 USD
        Assert.Equal(4.92m, orden.MontoIvaRetenidoUSD);
        // Total Factura: 41.03 + 0.00 + 6.56 = 47.59 USD
        Assert.Equal(47.59m, orden.MontoTotalFacturaUSD);
        // Neto a Pagar Proveedor (CxP): 47.59 - 4.92 = 42.67 USD
        Assert.Equal(42.67m, orden.MontoTotalUSD);
        Assert.Equal(42.67m, orden.SaldoPendienteUSD);
        Assert.Equal("PorPagar", orden.Estado);
    }

    [Fact]
    public void Constructor_ConRetencion100Porciento_RetieneTodoElIvaYProveedorCobraSoloBaseYExento()
    {
        // Caso Retención 100%: Solo se paga base + exento al proveedor
        var orden = new OrdenCompraInventario(
            "FAC-100-TEST",
            DateTime.Now,
            new DesgloseTributario(
                MontoBaseImponibleUSD: 100.00m,
                MontoExentoUSD: 20.00m,
                MontoIvaUSD: 16.00m,
                PorcentajeRetencionIva: 100.00m)
        );

        Assert.Equal(136.00m, orden.MontoTotalFacturaUSD);
        Assert.Equal(16.00m, orden.MontoIvaRetenidoUSD);
        // Al proveedor se le deben 120.00 (100 base + 20 exento)
        Assert.Equal(120.00m, orden.MontoTotalUSD);
        Assert.Equal(120.00m, orden.SaldoPendienteUSD);
    }

    [Fact]
    public void Constructor_ConRetencionCeroPorciento_ProveedorCobraElTotalDeLaFacturaConIvaCompleto()
    {
        // Caso Sin Retención (0%): Se paga el 100% de la factura al proveedor
        var orden = new OrdenCompraInventario(
            "FAC-0-TEST",
            DateTime.Now,
            new DesgloseTributario(
                MontoBaseImponibleUSD: 50.00m,
                MontoExentoUSD: 10.00m,
                MontoIvaUSD: 8.00m,
                PorcentajeRetencionIva: 0.00m)
        );

        Assert.Equal(68.00m, orden.MontoTotalFacturaUSD);
        Assert.Equal(0.00m, orden.MontoIvaRetenidoUSD);
        Assert.Equal(68.00m, orden.MontoTotalUSD);
        Assert.Equal(68.00m, orden.SaldoPendienteUSD);
    }

    [Fact]
    public void Constructor_ConProductosTotalmenteExentos_NoGeneraIvaNiRetencion()
    {
        // Caso Productos Exentos: IVA = 0
        var orden = new OrdenCompraInventario(
            "FAC-EXENTA-01",
            DateTime.Now,
            new DesgloseTributario(
                MontoBaseImponibleUSD: 0.00m,
                MontoExentoUSD: 80.00m,
                MontoIvaUSD: 0.00m,
                PorcentajeRetencionIva: 75.00m)
        );

        Assert.Equal(80.00m, orden.MontoTotalFacturaUSD);
        Assert.Equal(0.00m, orden.MontoIvaUSD);
        Assert.Equal(0.00m, orden.MontoIvaRetenidoUSD);
        Assert.Equal(80.00m, orden.MontoTotalUSD);
        Assert.Equal(80.00m, orden.SaldoPendienteUSD);
    }

    [Fact]
    public void RegistrarAbono_EnOrdenConRetencion75_LiquidaSaldoNetoProveedorYTransicionaAPagado()
    {
        var orden = new OrdenCompraInventario(
            "FAC-ABONO-TEST",
            DateTime.Now,
            new DesgloseTributario(
                MontoBaseImponibleUSD: 41.03m,
                MontoExentoUSD: 0.00m,
                MontoIvaUSD: 6.56m,
                PorcentajeRetencionIva: 75.00m)
        );

        // Saldo Neto Proveedor es 42.67 USD
        Assert.Equal(42.67m, orden.SaldoPendienteUSD);

        // Abono parcial
        orden.RegistrarAbono(20.00m, 850m, "Transferencia", "REF-01", "admin");
        Assert.Equal(22.67m, orden.SaldoPendienteUSD);
        Assert.Equal("PorPagar", orden.Estado);

        // Abono final
        orden.RegistrarAbono(22.67m, 850m, "Transferencia", "REF-02", "admin");
        Assert.Equal(0.00m, orden.SaldoPendienteUSD);
        Assert.Equal("Pagado", orden.Estado);
    }
}
