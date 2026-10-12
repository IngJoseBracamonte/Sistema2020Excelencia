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

    [Fact]
    public void Constructor_ConTasaCambio_CalculaMontosEnBolivaresCorrectamente()
    {
        // Factura con Base 100 USD, Exento 0, IVA 16 USD, Retención 75% (12 USD retenidos)
        // Neto a Pagar Proveedor: 104 USD. Tasa vinculada: 52.50 Bs/$
        decimal tasa = 52.50m;
        var orden = new OrdenCompraInventario(
            "FAC-TASA-TEST",
            DateTime.Now,
            new DesgloseTributario(100.00m, 0.00m, 16.00m, 75.00m),
            tasaCambio: tasa
        );

        Assert.Equal(52.50m, orden.TasaCambio);
        Assert.Equal(116.00m, orden.MontoTotalFacturaUSD);
        Assert.Equal(104.00m, orden.MontoTotalUSD);
        Assert.Equal(104.00m, orden.SaldoPendienteUSD);

        // Cálculos en Bolívares vinculados
        // Factura Total: 116 * 52.50 = 6,090.00 Bs.
        Assert.Equal(6090.00m, orden.MontoTotalFacturaBs);
        // Neto Proveedor: 104 * 52.50 = 5,460.00 Bs.
        Assert.Equal(5460.00m, orden.MontoTotalBs);
        Assert.Equal(5460.00m, orden.SaldoPendienteBs);
    }

    [Fact]
    public void RegistrarAbono_ActualizaSaldoPendienteEnBolivaresConTasaVinculada()
    {
        decimal tasa = 50.00m;
        var orden = new OrdenCompraInventario(
            "FAC-ABONO-BS-TEST",
            DateTime.Now,
            new DesgloseTributario(200.00m, 0.00m, 0.00m, 0.00m),
            tasaCambio: tasa
        );

        // Inicial: 200 USD = 10,000.00 Bs.
        Assert.Equal(10000.00m, orden.SaldoPendienteBs);

        // Abono de 50 USD
        orden.RegistrarAbono(50.00m, 50.00m, "Pago Móvil", "REF-BS-1", "user-caja");
        // Saldo restante: 150 USD = 7,500.00 Bs.
        Assert.Equal(150.00m, orden.SaldoPendienteUSD);
        Assert.Equal(7500.00m, orden.SaldoPendienteBs);
    }

    [Fact]
    public void Constructor_ConPorcentajeIvaPersonalizado_CalculaMontoTotalYRetencionCorrectamente()
    {
        // Factura con Base 200 USD, Exento 50 USD, IVA 8% (16 USD), Retención 75% (12 USD)
        // Total Factura: 266 USD. Neto Proveedor: 254 USD. Tasa vinculada: 60 Bs/$
        decimal tasa = 60.00m;
        var orden = new OrdenCompraInventario(
            "FAC-IVA-8-TEST",
            DateTime.Now,
            new DesgloseTributario(
                MontoBaseImponibleUSD: 200.00m,
                MontoExentoUSD: 50.00m,
                MontoIvaUSD: 16.00m,
                PorcentajeRetencionIva: 75.00m),
            tasaCambio: tasa
        );

        Assert.Equal(266.00m, orden.MontoTotalFacturaUSD);
        Assert.Equal(12.00m, orden.MontoIvaRetenidoUSD);
        Assert.Equal(254.00m, orden.MontoTotalUSD);
        Assert.Equal(254.00m, orden.SaldoPendienteUSD);
        Assert.Equal(15960.00m, orden.MontoTotalFacturaBs);
        Assert.Equal(15240.00m, orden.MontoTotalBs);
    }

    [Fact]
    public void FacturaRealDrocar00019988_CalculaExactamenteTotalesRetencionYBolivaresSinDesfase()
    {
        // Factura DROCAR N° 00019988:
        // Base 16%: 192.47 USD (168,533.95 Bs.)
        // Exento: 146.47 USD (128,256.60 Bs.)
        // IVA 16%: 30.79 USD (26,965.43 Bs.)
        // Total Factura: 369.73 USD (323,755.98 Bs.)
        // Tasa BCV: 875.65 Bs/$
        // Retención SENIAT 75%: 23.09 USD
        // Neto Proveedor: 346.64 USD
        decimal tasa = 875.65m;
        var desglose = new DesgloseTributario(
            MontoBaseImponibleUSD: 192.47m,
            MontoExentoUSD: 146.47m,
            MontoIvaUSD: 30.79m,
            PorcentajeRetencionIva: 75.00m
        );

        var orden = new OrdenCompraInventario(
            numeroFactura: "00019988",
            fechaEmision: new DateTime(2026, 10, 9),
            desglose: desglose,
            proveedorId: Guid.NewGuid(),
            observaciones: "Factura Droguería DROCAR N° 00019988",
            tasaCambio: tasa
        );

        Assert.Equal("00019988", orden.NumeroFactura);
        Assert.Equal(192.47m, orden.MontoBaseImponibleUSD);
        Assert.Equal(146.47m, orden.MontoExentoUSD);
        Assert.Equal(30.79m, orden.MontoIvaUSD);
        Assert.Equal(75.00m, orden.PorcentajeRetencionIva);
        Assert.Equal(369.73m, orden.MontoTotalFacturaUSD);
        Assert.Equal(23.09m, orden.MontoIvaRetenidoUSD);
        Assert.Equal(346.64m, orden.MontoTotalUSD);
        Assert.Equal(346.64m, orden.SaldoPendienteUSD);
        Assert.Equal("PorPagar", orden.Estado);
    }

    [Fact]
    public void FacturaRealJoskar00072377_ConDescuentoVolumen_PersisteDescuentoYTotalNeto()
    {
        // Factura Droguería JOSKAR N° 00072377 (exenta de IVA):
        // Sub-total: 427.72 USD (375,021.11 Bs.) - Descuento Volumen 1%: 4.28 USD (3,750.21 Bs.)
        // Monto neto exento: 423.44 USD (371,270.90 Bs.) - Tasa BCV: 876.80 Bs/$
        var orden = new OrdenCompraInventario(
            numeroFactura: "00072377",
            fechaEmision: new DateTime(2026, 10, 12),
            desglose: new DesgloseTributario(
                MontoBaseImponibleUSD: 0.00m,
                MontoExentoUSD: 423.44m,
                MontoIvaUSD: 0.00m,
                PorcentajeRetencionIva: 0.00m,
                MontoDescuentoUSD: 4.28m),
            proveedorId: Guid.NewGuid(),
            tasaCambio: 876.80m);

        Assert.Equal(4.28m, orden.MontoDescuentoUSD);
        Assert.Equal(423.44m, orden.MontoTotalFacturaUSD);
        Assert.Equal(423.44m, orden.MontoTotalUSD);
        Assert.Equal(423.44m, orden.SaldoPendienteUSD);
    }

    [Fact]
    public void Constructor_SinDescuento_MantieneDescuentoEnCero()
    {
        var orden = new OrdenCompraInventario(
            "FAC-SIN-DESC",
            DateTime.Now,
            new DesgloseTributario(100.00m, 0.00m, 16.00m, 75.00m));

        Assert.Equal(0m, orden.MontoDescuentoUSD);
        Assert.Equal(116.00m, orden.MontoTotalFacturaUSD);
    }

    [Fact]
    public void Constructor_ConDescuentoNegativo_LanzaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OrdenCompraInventario(
            "FAC-DESC-NEG",
            DateTime.Now,
            new DesgloseTributario(100.00m, 0.00m, 0.00m, 0.00m, -1.00m)));
    }
}


