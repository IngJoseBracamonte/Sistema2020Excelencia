using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CxpPagoAgrupadoProveedorTests
    {
        private static Proveedor CrearProveedor(string rif, string nombre)
            => new(rif, nombre, "Av. Principal", "0212-5550000");

        private static OrdenCompraInventario CrearOrdenConProveedor(
            Proveedor proveedor,
            string numeroFactura,
            DateTime fechaEmision,
            decimal montoUsd,
            decimal tasa = 50.00m)
        {
            var orden = new OrdenCompraInventario(numeroFactura, fechaEmision, montoUsd, proveedor.Id, null, tasa);
            orden.AsignarProveedor(proveedor);
            return orden;
        }

        [Fact]
        public async Task RegistrarPagoAgrupado_TotalAcumuladoDosFacturas_DebeLiquidarAmbasEnUnMismoLote()
        {
            var prov = CrearProveedor("J-30111222-1", "DROGUERIA CENTRAL");
            var orden1 = CrearOrdenConProveedor(prov, "FAC-101", new DateTime(2026, 10, 1, 10, 0, 0, DateTimeKind.Utc), 120.00m);
            var orden2 = CrearOrdenConProveedor(prov, "FAC-102", new DateTime(2026, 10, 5, 10, 0, 0, DateTimeKind.Utc), 80.00m);

            var lotesAgregados = new List<LotePagoProveedor>();
            var pagosAgregados = new List<PagoProveedor>();

            var mockLotesDbSet = lotesAgregados.BuildMockDbSet();
            mockLotesDbSet
                .Setup(d => d.AddAsync(It.IsAny<LotePagoProveedor>(), It.IsAny<CancellationToken>()))
                .Callback<LotePagoProveedor, CancellationToken>((l, _) => lotesAgregados.Add(l));

            var mockPagosDbSet = pagosAgregados.BuildMockDbSet();
            mockPagosDbSet
                .Setup(d => d.AddAsync(It.IsAny<PagoProveedor>(), It.IsAny<CancellationToken>()))
                .Callback<PagoProveedor, CancellationToken>((p, _) => pagosAgregados.Add(p));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden1, orden2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor> { prov }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.LotesPagoProveedor).Returns(mockLotesDbSet.Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(mockPagosDbSet.Object);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new RegistrarPagoAgrupadoProveedorCommandHandler(mockContext.Object, mockUser.Object);

            var result = await handler.Handle(new RegistrarPagoAgrupadoProveedorCommand
            {
                ProveedorId = prov.Id,
                OrdenCompraIds = new List<Guid> { orden1.Id, orden2.Id },
                MontoTotalUSD = 200.00m,
                TasaCambio = 50.00m,
                MetodoPago = "TRANSFERENCIA (Bs.)",
                Referencia = "TRF-998877",
                Observaciones = "Liquidación quincenal"
            }, CancellationToken.None);

            Assert.Single(lotesAgregados);
            Assert.Equal(2, pagosAgregados.Count);
            Assert.All(pagosAgregados, p => Assert.Equal(result.Id, p.LotePagoProveedorId));
            Assert.Equal(200.00m, result.MontoTotalUSD);
            Assert.Equal(10000.00m, result.MontoTotalBs);
            Assert.Equal("Pagado", orden1.Estado);
            Assert.Equal("Pagado", orden2.Estado);
            Assert.Equal(0m, orden1.SaldoPendienteUSD);
            Assert.Equal(0m, orden2.SaldoPendienteUSD);
            Assert.Equal(2, result.FacturasAplicadas.Count);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RegistrarPagoAgrupado_PagoParcialFifo_DebeCubrirMasAntiguaPrimeroYAbonarSiguiente()
        {
            var prov = CrearProveedor("J-40222333-4", "SUMINISTROS MEDICOS CA");
            var f1 = CrearOrdenConProveedor(prov, "FAC-001", new DateTime(2026, 10, 1, 9, 0, 0, DateTimeKind.Utc), 100.00m);
            var f2 = CrearOrdenConProveedor(prov, "FAC-002", new DateTime(2026, 10, 5, 9, 0, 0, DateTimeKind.Utc), 150.00m);
            var f3 = CrearOrdenConProveedor(prov, "FAC-003", new DateTime(2026, 10, 10, 9, 0, 0, DateTimeKind.Utc), 50.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { f3, f1, f2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor> { prov }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.LotesPagoProveedor).Returns(new List<LotePagoProveedor>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor>().BuildMockDbSet().Object);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new RegistrarPagoAgrupadoProveedorCommandHandler(mockContext.Object, mockUser.Object);

            // Se envían IDs desordenados o vacíos y monto parcial de $160: debe liquidar FAC-001 ($100) y abonar $60 a FAC-002
            var result = await handler.Handle(new RegistrarPagoAgrupadoProveedorCommand
            {
                ProveedorId = prov.Id,
                OrdenCompraIds = new List<Guid>(),
                MontoTotalUSD = 160.00m,
                TasaCambio = 55.00m,
                MetodoPago = "TRANSFERENCIA USD ($)",
                Referencia = "WIRE-160"
            }, CancellationToken.None);

            Assert.Equal("Pagado", f1.Estado);
            Assert.Equal(0m, f1.SaldoPendienteUSD);

            Assert.Equal("PorPagar", f2.Estado);
            Assert.Equal(60.00m, f2.TotalAbonadoUSD);
            Assert.Equal(90.00m, f2.SaldoPendienteUSD);

            Assert.Equal("PorPagar", f3.Estado);
            Assert.Equal(0m, f3.TotalAbonadoUSD);
            Assert.Equal(50.00m, f3.SaldoPendienteUSD);

            Assert.Equal(2, result.FacturasAplicadas.Count);
            Assert.Equal("FAC-001", result.FacturasAplicadas[0].NumeroFactura);
            Assert.Equal("FAC-002", result.FacturasAplicadas[1].NumeroFactura);
        }

        [Theory]
        [InlineData(99.996)]
        [InlineData(100.004)]
        public async Task RegistrarPagoAgrupado_ConToleranciaResidualCentavos_DebeLiquidarSinExcepcion(decimal montoIngresado)
        {
            var prov = CrearProveedor("J-50999888-0", "LABORATORIOS ALFA");
            var f1 = CrearOrdenConProveedor(prov, "FAC-A1", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), 60.00m);
            var f2 = CrearOrdenConProveedor(prov, "FAC-A2", new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc), 40.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { f1, f2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor> { prov }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.LotesPagoProveedor).Returns(new List<LotePagoProveedor>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor>().BuildMockDbSet().Object);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new RegistrarPagoAgrupadoProveedorCommandHandler(mockContext.Object, mockUser.Object);

            var result = await handler.Handle(new RegistrarPagoAgrupadoProveedorCommand
            {
                ProveedorId = prov.Id,
                OrdenCompraIds = new List<Guid> { f1.Id, f2.Id },
                MontoTotalUSD = montoIngresado,
                TasaCambio = 50.00m,
                MetodoPago = "PAGO MÓVIL (Bs.)",
                Referencia = "PM-005"
            }, CancellationToken.None);

            Assert.Equal(100.00m, result.MontoTotalUSD);
            Assert.Equal("Pagado", f1.Estado);
            Assert.Equal("Pagado", f2.Estado);
            Assert.Equal(0m, f1.SaldoPendienteUSD);
            Assert.Equal(0m, f2.SaldoPendienteUSD);
        }

        [Fact]
        public async Task RegistrarPagoAgrupado_ConFacturasDeDiferentesProveedores_DebeRechazar()
        {
            var provA = CrearProveedor("J-11111111-1", "PROVEEDOR A");
            var provB = CrearProveedor("J-22222222-2", "PROVEEDOR B");
            var fA = CrearOrdenConProveedor(provA, "FA-1", DateTime.UtcNow, 50.00m);
            var fB = CrearOrdenConProveedor(provB, "FB-1", DateTime.UtcNow, 50.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { fA, fB }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor> { provA, provB }.BuildMockDbSet().Object);

            var mockUser = new Mock<ICurrentUserService>();
            var handler = new RegistrarPagoAgrupadoProveedorCommandHandler(mockContext.Object, mockUser.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new RegistrarPagoAgrupadoProveedorCommand
                {
                    ProveedorId = provA.Id,
                    OrdenCompraIds = new List<Guid> { fA.Id, fB.Id },
                    MontoTotalUSD = 100.00m,
                    TasaCambio = 50.00m,
                    MetodoPago = "EFECTIVO USD ($)",
                    Referencia = "MIX-01"
                }, CancellationToken.None));

            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ModificarProveedorYAnular_ConPagoAgrupadoExistente_DebenRechazar()
        {
            var provA = CrearProveedor("J-33333333-3", "PROVEEDOR A");
            var provB = CrearProveedor("J-44444444-4", "PROVEEDOR B");
            var orden = CrearOrdenConProveedor(provA, "FAC-LOCK", DateTime.UtcNow, 75.00m);
            var pagoLote = orden.RegistrarAbono(75.00m, 50.00m, "TRANSFERENCIA", "REF-LOCK", "user", "Lote", Guid.NewGuid());

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor> { provA, provB }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor> { pagoLote }.BuildMockDbSet().Object);

            var modHandler = new ModificarProveedorOrdenCompraCommandHandler(mockContext.Object);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                modHandler.Handle(new ModificarProveedorOrdenCompraCommand
                {
                    OrdenCompraId = orden.Id,
                    NuevoProveedorId = provB.Id,
                    Motivo = "Intento tras lote"
                }, CancellationToken.None));

            var mockUser = new Mock<ICurrentUserService>();
            var anularHandler = new AnularOrdenCompraCommandHandler(mockContext.Object, mockUser.Object);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                anularHandler.Handle(new AnularOrdenCompraCommand
                {
                    OrdenCompraId = orden.Id,
                    Motivo = "Intento anular factura ya pagada"
                }, CancellationToken.None));
        }

        [Fact]
        public async Task GetResumenProveedoresCxpQuery_DebeAgruparPendientesYExcluirPagadasOAnuladas()
        {
            var provA = CrearProveedor("J-55555555-5", "DISTRIBUIDORA BETA");
            var provB = CrearProveedor("J-66666666-6", "FARMACIA GAMMA");

            var a1 = CrearOrdenConProveedor(provA, "A-002", new DateTime(2026, 10, 5, 0, 0, 0, DateTimeKind.Utc), 200.00m);
            var a2 = CrearOrdenConProveedor(provA, "A-001", new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc), 100.00m);
            var aPagada = CrearOrdenConProveedor(provA, "A-000", new DateTime(2026, 9, 20, 0, 0, 0, DateTimeKind.Utc), 300.00m);
            aPagada.RegistrarAbono(300.00m, 50.00m, "EFECTIVO USD ($)", "OLD-1", "admin");
            var aAnulada = CrearOrdenConProveedor(provA, "A-999", new DateTime(2026, 10, 6, 0, 0, 0, DateTimeKind.Utc), 999.00m);
            aAnulada.Anular(Guid.NewGuid(), "Duplicada");

            var b1 = CrearOrdenConProveedor(provB, "B-001", new DateTime(2026, 10, 3, 0, 0, 0, DateTimeKind.Utc), 500.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(
                new List<OrdenCompraInventario> { a1, a2, aPagada, aAnulada, b1 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(
                new List<Proveedor> { provA, provB }.BuildMockDbSet().Object);

            var handler = new GetResumenProveedoresCxpQueryHandler(mockContext.Object);
            var resumen = await handler.Handle(new GetResumenProveedoresCxpQuery(), CancellationToken.None);

            Assert.Equal(2, resumen.Count);
            // Proveedor B ($500) va primero que Proveedor A ($300)
            Assert.Equal(provB.Id, resumen[0].ProveedorId);
            Assert.Equal("J-66666666-6", resumen[0].ProveedorRif);
            Assert.Equal(500.00m, resumen[0].SaldoPendienteTotalUSD);

            Assert.Equal(provA.Id, resumen[1].ProveedorId);
            Assert.Equal(2, resumen[1].CantidadFacturasPendientes);
            Assert.Equal(300.00m, resumen[1].SaldoPendienteTotalUSD);
            // Facturas de Proveedor A ordenadas FIFO: A-001 (Oct 1) antes de A-002 (Oct 5)
            Assert.Equal("A-001", resumen[1].FacturasPendientes[0].NumeroFactura);
            Assert.Equal("A-002", resumen[1].FacturasPendientes[1].NumeroFactura);
        }

        [Fact]
        public async Task GetHistorialPagosQuery_DebeExponerMetadatosDeLoteAgrupado()
        {
            var prov = CrearProveedor("J-77777777-7", "MEDIMPORT");
            var orden1 = CrearOrdenConProveedor(prov, "IMP-1", DateTime.UtcNow, 100.00m);
            var lote = new LotePagoProveedor(prov.Id, 150.00m, 50.00m, "TRANSFERENCIA (Bs.)", "LOTE-777");
            var pago1 = new PagoProveedor(orden1.Id, 100.00m, 50.00m, "TRANSFERENCIA (Bs.)", "LOTE-777", Guid.NewGuid());
            pago1.AsignarLotePago(lote.Id);

            // Vincular navegaciones en memoria para simular proyección EF
            typeof(PagoProveedor).GetProperty(nameof(PagoProveedor.OrdenCompra))?.SetValue(pago1, orden1);
            typeof(PagoProveedor).GetProperty(nameof(PagoProveedor.LotePago))?.SetValue(pago1, lote);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor> { pago1 }.BuildMockDbSet().Object);

            var handler = new GetHistorialPagosQueryHandler(mockContext.Object);
            var historial = await handler.Handle(new GetHistorialPagosQuery(), CancellationToken.None);

            Assert.Single(historial);
            Assert.Equal(lote.Id, historial[0].LotePagoProveedorId);
            Assert.Equal(150.00m, historial[0].LotePagoMontoTotalUSD);
            Assert.Equal("LOTE-777", historial[0].Referencia);
        }
    }
}
