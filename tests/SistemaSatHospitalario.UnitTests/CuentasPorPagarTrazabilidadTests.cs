using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CuentasPorPagarTrazabilidadTests
    {
        private static void SetProp<T>(T target, string propName, object? value)
        {
            typeof(T).GetProperty(propName)?.SetValue(target, value);
        }

        private static Mock<IApplicationDbContext> CreateContextMock(
            List<OrdenCompraInventario> ordenes,
            List<MovimientoInsumo> movimientos)
        {
            var mock = new Mock<IApplicationDbContext>();
            mock.Setup(c => c.OrdenesCompraInventario).Returns(ordenes.BuildMockDbSet().Object);
            mock.Setup(c => c.MovimientosInsumo).Returns(movimientos.BuildMockDbSet().Object);
            return mock;
        }

        [Fact]
        public async Task GetTrazabilidad_OrdenInexistente_RetornaNull()
        {
            var ctx = CreateContextMock(new List<OrdenCompraInventario>(), new List<MovimientoInsumo>());
            var handler = new GetTrazabilidadOrdenCompraQueryHandler(ctx.Object);

            var result = await handler.Handle(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = Guid.NewGuid() }, CancellationToken.None);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetTrazabilidad_CuentaSinEntradas_InformaSinTrazabilidad()
        {
            var orden = new OrdenCompraInventario("FAC-HIST-01", DateTime.UtcNow.AddDays(-10), 250m);
            var ctx = CreateContextMock(new List<OrdenCompraInventario> { orden }, new List<MovimientoInsumo>());
            var handler = new GetTrazabilidadOrdenCompraQueryHandler(ctx.Object);

            var result = await handler.Handle(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = orden.Id }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.False(result!.TieneEntradas);
            Assert.Equal(0, result.TotalEntradas);
            Assert.Equal(0, result.TotalLineasRecibidas);
            Assert.Empty(result.Entradas);
            Assert.Empty(result.ResumenProductos);
            Assert.Contains("No hay entradas de inventario", result.MensajeEstado);
        }

        [Fact]
        public async Task GetTrazabilidad_FacturaConUnaEntrada_RetornaDetalleCorrecto()
        {
            var prov = new Proveedor("J-12345678-9", "DISTRIBUIDORA MEDICA CA");
            var orden = new OrdenCompraInventario("FAC-1001", DateTime.UtcNow, 150m, prov.Id);
            SetProp(orden, nameof(OrdenCompraInventario.Proveedor), prov);

            var insumo = new Insumo("MED-001", "AMOXICILINA 500MG", 10m, UnidadMedidaEnum.UNIDAD, 2m, false);
            var sede = new Sede("Almacén Principal", "ALM-01", esPrincipal: true);
            var unidad = new UnidadMedidaCatalogo(1, "UNIDAD", "UNIDAD", "UND");

            var mov = new MovimientoInsumo(
                insumo.Id,
                sede.Id,
                TipoMovimientoInsumo.Ingreso,
                new MovimientoCantidades(20m, 20m, UnidadMedidaEnum.UNIDAD),
                "Compra FAC-1001",
                ordenCompraId: orden.Id);
            SetProp(mov, nameof(MovimientoInsumo.Insumo), insumo);
            SetProp(mov, nameof(MovimientoInsumo.Sede), sede);
            SetProp(mov, nameof(MovimientoInsumo.UnidadMedidaNav), unidad);

            var ctx = CreateContextMock(new List<OrdenCompraInventario> { orden }, new List<MovimientoInsumo> { mov });
            var handler = new GetTrazabilidadOrdenCompraQueryHandler(ctx.Object);

            var result = await handler.Handle(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = orden.Id }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(result!.TieneEntradas);
            Assert.Equal(1, result.TotalEntradas);
            Assert.Equal(1, result.TotalLineasRecibidas);
            Assert.Equal("FAC-1001", result.NumeroFactura);
            Assert.Equal("DISTRIBUIDORA MEDICA CA", result.ProveedorNombre);
            var prod = Assert.Single(result.ResumenProductos);
            Assert.Equal("MED-001", prod.Codigo);
            Assert.Equal(20m, prod.CantidadTotalRecibida);
            Assert.Equal("UNIDAD", prod.Unidad);
        }

        [Fact]
        public async Task GetTrazabilidad_MultiplesEntregasParciales_AgrupaSinMezclarUnidades()
        {
            var orden = new OrdenCompraInventario("FAC-2002", DateTime.UtcNow, 500m);
            var insumo = new Insumo("INS-GUANTES", "GUANTES NITRILO", 0m, UnidadMedidaEnum.UNIDAD, 0.5m, false);
            var sede1 = new Sede("Almacén Principal", "ALM-01", esPrincipal: true);
            var sede2 = new Sede("Emergencia", "EMG-01", esPrincipal: false);
            var unidadUnd = new UnidadMedidaCatalogo(1, "UNIDAD", "UNIDAD", "UND");
            var unidadKg = new UnidadMedidaCatalogo(2, "KG", "KG", "KG");

            var fecha1 = new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc);
            var fecha2 = new DateTime(2026, 12, 12, 14, 30, 0, DateTimeKind.Utc);

            var mov1 = new MovimientoInsumo(insumo.Id, sede1.Id, TipoMovimientoInsumo.Ingreso, new MovimientoCantidades(50m, 50m, UnidadMedidaEnum.UNIDAD), "Entrega 1", ordenCompraId: orden.Id);
            SetProp(mov1, nameof(MovimientoInsumo.Fecha), fecha1);
            SetProp(mov1, nameof(MovimientoInsumo.Insumo), insumo);
            SetProp(mov1, nameof(MovimientoInsumo.Sede), sede1);
            SetProp(mov1, nameof(MovimientoInsumo.UnidadMedidaNav), unidadUnd);

            var mov2 = new MovimientoInsumo(insumo.Id, sede2.Id, TipoMovimientoInsumo.Ingreso, new MovimientoCantidades(30m, 30m, UnidadMedidaEnum.UNIDAD), "Entrega 2", ordenCompraId: orden.Id);
            SetProp(mov2, nameof(MovimientoInsumo.Fecha), fecha2);
            SetProp(mov2, nameof(MovimientoInsumo.Insumo), insumo);
            SetProp(mov2, nameof(MovimientoInsumo.Sede), sede2);
            SetProp(mov2, nameof(MovimientoInsumo.UnidadMedidaNav), unidadUnd);

            var mov3 = new MovimientoInsumo(insumo.Id, sede1.Id, TipoMovimientoInsumo.Ingreso, new MovimientoCantidades(2m, 2m, UnidadMedidaEnum.KG), "Entrega granel", ordenCompraId: orden.Id);
            SetProp(mov3, nameof(MovimientoInsumo.Fecha), fecha2);
            SetProp(mov3, nameof(MovimientoInsumo.Insumo), insumo);
            SetProp(mov3, nameof(MovimientoInsumo.Sede), sede1);
            SetProp(mov3, nameof(MovimientoInsumo.UnidadMedidaNav), unidadKg);

            // Movimiento de salida (consumo) NO debe incluirse como entrada de inventario
            var movSalida = new MovimientoInsumo(insumo.Id, sede1.Id, TipoMovimientoInsumo.Consumo, new MovimientoCantidades(-5m, -5m, UnidadMedidaEnum.UNIDAD), "Consumo", ordenCompraId: orden.Id);

            var ctx = CreateContextMock(
                new List<OrdenCompraInventario> { orden },
                new List<MovimientoInsumo> { mov1, mov2, mov3, movSalida });
            var handler = new GetTrazabilidadOrdenCompraQueryHandler(ctx.Object);

            var result = await handler.Handle(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = orden.Id }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(result!.TieneEntradas);
            Assert.Equal(3, result.TotalEntradas);
            Assert.Equal(3, result.TotalLineasRecibidas);
            Assert.Equal(2, result.ResumenProductos.Count);

            var resumenUnd = result.ResumenProductos.Single(r => r.Unidad == "UNIDAD");
            Assert.Equal(80m, resumenUnd.CantidadTotalRecibida);
            Assert.Equal(2, resumenUnd.CantidadEntregas);

            var resumenKg = result.ResumenProductos.Single(r => r.Unidad == "KG");
            Assert.Equal(2m, resumenKg.CantidadTotalRecibida);
        }

        [Fact]
        public async Task GetTrazabilidad_OrdenAnulada_MarcaEstadoEntradaComoAnulada()
        {
            var orden = new OrdenCompraInventario("FAC-ANU-01", DateTime.UtcNow, 100m);
            orden.Anular(Guid.NewGuid(), "Factura duplicada");

            var insumo = new Insumo("MED-999", "SOLUCION 0.9%", 0m, UnidadMedidaEnum.UNIDAD, 1m, false);
            var sede = new Sede("Almacén Principal", "ALM-01", esPrincipal: true);
            var unidad = new UnidadMedidaCatalogo(1, "UNIDAD", "UNIDAD", "UND");

            var mov = new MovimientoInsumo(insumo.Id, sede.Id, TipoMovimientoInsumo.Ingreso, new MovimientoCantidades(10m, 10m, UnidadMedidaEnum.UNIDAD), "Compra", ordenCompraId: orden.Id);
            SetProp(mov, nameof(MovimientoInsumo.Insumo), insumo);
            SetProp(mov, nameof(MovimientoInsumo.Sede), sede);
            SetProp(mov, nameof(MovimientoInsumo.UnidadMedidaNav), unidad);

            var ctx = CreateContextMock(new List<OrdenCompraInventario> { orden }, new List<MovimientoInsumo> { mov });
            var handler = new GetTrazabilidadOrdenCompraQueryHandler(ctx.Object);

            var result = await handler.Handle(new GetTrazabilidadOrdenCompraQuery { OrdenCompraId = orden.Id }, CancellationToken.None);

            Assert.NotNull(result);
            Assert.True(result!.Anulada);
            Assert.Equal("Anulada", result.EstadoCuenta);
            Assert.Equal("Anulada", Assert.Single(result.Entradas).EstadoEntrada);
        }
    }
}
