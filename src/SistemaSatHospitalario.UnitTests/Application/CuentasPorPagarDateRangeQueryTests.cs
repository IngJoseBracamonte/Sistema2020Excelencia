using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CuentasPorPagarDateRangeQueryTests
    {
        [Fact]
        public async Task GetOrdenesCompra_IncludesLateInvoiceOnFechaHasta()
        {
            var facturaTarde = new OrdenCompraInventario(
                "FAC-2330",
                new DateTime(2026, 12, 23, 21, 30, 0, DateTimeKind.Unspecified),
                100m);
            var facturaDiaSiguiente = new OrdenCompraInventario(
                "FAC-2331",
                new DateTime(2026, 12, 24, 0, 30, 0, DateTimeKind.Unspecified),
                50m);

            var ordenes = new List<OrdenCompraInventario>
            {
                facturaTarde,
                facturaDiaSiguiente
            }.BuildMockDbSet();

            var context = new Mock<IApplicationDbContext>();
            context.Setup(c => c.OrdenesCompraInventario).Returns(ordenes.Object);

            var handler = new GetOrdenesCompraQueryHandler(context.Object);
            var result = await handler.Handle(new GetOrdenesCompraQuery
            {
                FechaDesde = new DateTime(2026, 12, 23),
                FechaHasta = new DateTime(2026, 12, 23)
            }, CancellationToken.None);

            var factura = Assert.Single(result);
            Assert.Equal("FAC-2330", factura.NumeroFactura);
        }

        [Fact]
        public async Task GetHistorialPagos_IncludesLateVenezuelaPaymentOnFechaHasta()
        {
            var ordenDia = new OrdenCompraInventario(
                "FAC-2332",
                new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Unspecified),
                100m);
            var ordenSiguiente = new OrdenCompraInventario(
                "FAC-2333",
                new DateTime(2026, 12, 20, 11, 0, 0, DateTimeKind.Unspecified),
                100m);

            var pagoTarde = CrearPago(ordenDia, new DateTime(2026, 12, 24, 1, 30, 0, DateTimeKind.Utc));
            var pagoDiaSiguiente = CrearPago(ordenSiguiente, new DateTime(2026, 12, 24, 4, 30, 0, DateTimeKind.Utc));

            var pagos = new List<PagoProveedor> { pagoTarde, pagoDiaSiguiente }.BuildMockDbSet();
            var context = new Mock<IApplicationDbContext>();
            context.Setup(c => c.PagosProveedores).Returns(pagos.Object);

            var handler = new GetHistorialPagosQueryHandler(context.Object);
            var result = await handler.Handle(new GetHistorialPagosQuery
            {
                FechaDesde = new DateTime(2026, 12, 23),
                FechaHasta = new DateTime(2026, 12, 23)
            }, CancellationToken.None);

            var pago = Assert.Single(result);
            Assert.Equal(ordenDia.Id, pago.OrdenCompraId);
            Assert.Equal("FAC-2332", pago.NumeroFactura);
        }

        private static PagoProveedor CrearPago(OrdenCompraInventario orden, DateTime fechaUtc)
        {
            var pago = new PagoProveedor(
                orden.Id,
                10m,
                1m,
                "TRANSFERENCIA",
                Guid.NewGuid().ToString(),
                Guid.NewGuid());

            typeof(PagoProveedor)
                .GetProperty(nameof(PagoProveedor.FechaPago), BindingFlags.Instance | BindingFlags.Public)
                ?.SetValue(pago, fechaUtc);

            typeof(PagoProveedor)
                .GetProperty(nameof(PagoProveedor.OrdenCompra), BindingFlags.Instance | BindingFlags.Public)
                ?.SetValue(pago, orden);

            return pago;
        }
    }
}
