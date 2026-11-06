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
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class OrdenCompraSoftDeleteTests
    {
        [Fact]
        public void OrdenCompraInventario_Anular_DebeCambiarEstadoYGuardarMetadatosDeAuditoria()
        {
            // Arrange
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m);
            var usuarioId = Guid.NewGuid();

            // Act
            orden.Anular(usuarioId, "Error en monto de factura");

            // Assert
            Assert.True(orden.Anulada);
            Assert.Equal("Anulada", orden.Estado);
            Assert.Equal("PorPagar", orden.EstadoPrevioAnulacion);
            Assert.Equal("Error en monto de factura", orden.MotivoAnulacion);
            Assert.Equal(usuarioId, orden.UsuarioAnulacionId);
            Assert.NotNull(orden.FechaAnulacion);
        }

        [Fact]
        public void OrdenCompraInventario_Restaurar_DebeDevolverEstadoPrevioYLimpiarAnulacion()
        {
            // Arrange
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m);
            var usuarioId = Guid.NewGuid();
            orden.Anular(usuarioId, "Anulada por error");

            // Act
            orden.Restaurar(usuarioId);

            // Assert
            Assert.False(orden.Anulada);
            Assert.Equal("PorPagar", orden.Estado);
            Assert.Null(orden.MotivoAnulacion);
            Assert.Null(orden.FechaAnulacion);
            Assert.Null(orden.EstadoPrevioAnulacion);
        }

        [Fact]
        public void OrdenCompraInventario_RegistrarAbonoEnOrdenAnulada_DebeLanzarInvalidOperationException()
        {
            // Arrange
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m);
            orden.Anular(Guid.NewGuid(), "Factura duplicada");

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() =>
                orden.RegistrarAbono(10.00m, 891.11m, "EFECTIVO USD ($)", "REF-01", Guid.NewGuid().ToString()));
        }

        [Fact]
        public async Task AnularOrdenCompraCommandHandler_ConStockDisponible_DebeAnularOrdenYReversarStockSede()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var userId = Guid.NewGuid();
            mockCurrentUser.Setup(u => u.UserId).Returns(userId);

            var insumo = new Insumo("INS-001", "AMOXICILINA 500MG", 10m, UnidadMedidaEnum.UNIDAD, 5.00m, false);
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m);
            var stockSede = new StockSede(insumo.Id, SeedConstants.SedeId_Principal, 25m);

            var movIngreso = new MovimientoInsumo(
                insumo.Id,
                SeedConstants.SedeId_Principal,
                TipoMovimientoInsumo.Ingreso,
                new MovimientoCantidades(10m, UnidadMedidaEnum.UNIDAD),
                "Compra de insumos",
                userId,
                null,
                orden.Id);

            var ordenesList = new List<OrdenCompraInventario> { orden };
            var stocksList = new List<StockSede> { stockSede };
            var insumosList = new List<Insumo> { insumo };
            var movimientosList = new List<MovimientoInsumo> { movIngreso };

            var mockOrdenesDbSet = ordenesList.BuildMockDbSet();
            var mockStocksDbSet = stocksList.BuildMockDbSet();
            var mockInsumosDbSet = insumosList.BuildMockDbSet();
            var mockMovimientosDbSet = movimientosList.BuildMockDbSet();
            mockMovimientosDbSet.Setup(m => m.Add(It.IsAny<MovimientoInsumo>()))
                .Callback<MovimientoInsumo>(mov => movimientosList.Add(mov));

            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenesDbSet.Object);
            mockContext.Setup(c => c.StocksSedes).Returns(mockStocksDbSet.Object);
            mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(mockMovimientosDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new AnularOrdenCompraCommandHandler(mockContext.Object, mockCurrentUser.Object);

            // Act
            var result = await handler.Handle(new AnularOrdenCompraCommand
            {
                OrdenCompraId = orden.Id,
                Motivo = "Factura cargada por equivocación"
            }, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.True(orden.Anulada);
            Assert.Equal("Anulada", orden.Estado);
            Assert.Equal(15m, stockSede.StockActual); // 25 - 10 reversado
            Assert.Equal(2, movimientosList.Count);
        }

        [Fact]
        public async Task AnularOrdenCompraCommandHandler_ConStockInsuficientePorConsumoPrevio_DebeLanzarInvalidOperationException()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var userId = Guid.NewGuid();
            mockCurrentUser.Setup(u => u.UserId).Returns(userId);

            var insumo = new Insumo("INS-002", "SOLUCION 0.9%", 5m, UnidadMedidaEnum.UNIDAD, 2.00m, false);
            var orden = new OrdenCompraInventario("00050236", DateTime.UtcNow, 20.00m);
            // Solo quedan 4 unidades en almacén, pero la factura era de 10 unidades
            var stockSede = new StockSede(insumo.Id, SeedConstants.SedeId_Principal, 4m);

            var movIngreso = new MovimientoInsumo(
                insumo.Id,
                SeedConstants.SedeId_Principal,
                TipoMovimientoInsumo.Ingreso,
                new MovimientoCantidades(10m, UnidadMedidaEnum.UNIDAD),
                "Compra de insumos",
                userId,
                null,
                orden.Id);

            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(new List<StockSede> { stockSede }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(new List<MovimientoInsumo> { movIngreso }.BuildMockDbSet().Object);

            var handler = new AnularOrdenCompraCommandHandler(mockContext.Object, mockCurrentUser.Object);

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new AnularOrdenCompraCommand
                {
                    OrdenCompraId = orden.Id,
                    Motivo = "Intento de anulación con stock consumido"
                }, CancellationToken.None));

            Assert.Contains("SOLUCION 0.9%", ex.Message);
            Assert.False(orden.Anulada);
            Assert.Equal(4m, stockSede.StockActual);
        }

        [Fact]
        public async Task RestaurarOrdenCompraCommandHandler_OrdenAnulada_DebeReactivarOrdenYReintegrarStockSede()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var userId = Guid.NewGuid();
            mockCurrentUser.Setup(u => u.UserId).Returns(userId);

            var insumo = new Insumo("INS-001", "AMOXICILINA 500MG", 10m, UnidadMedidaEnum.UNIDAD, 5.00m, false);
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m);
            orden.Anular(userId, "Error involuntario");

            var stockSede = new StockSede(insumo.Id, SeedConstants.SedeId_Principal, 15m);

            var movIngreso = new MovimientoInsumo(
                insumo.Id,
                SeedConstants.SedeId_Principal,
                TipoMovimientoInsumo.Ingreso,
                new MovimientoCantidades(10m, UnidadMedidaEnum.UNIDAD),
                "Compra de insumos",
                userId,
                null,
                orden.Id);

            var movimientosList = new List<MovimientoInsumo> { movIngreso };
            var mockMovimientosDbSet = movimientosList.BuildMockDbSet();
            mockMovimientosDbSet.Setup(m => m.Add(It.IsAny<MovimientoInsumo>()))
                .Callback<MovimientoInsumo>(mov => movimientosList.Add(mov));

            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(new List<StockSede> { stockSede }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(mockMovimientosDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new RestaurarOrdenCompraCommandHandler(mockContext.Object, mockCurrentUser.Object);

            // Act
            var result = await handler.Handle(new RestaurarOrdenCompraCommand
            {
                OrdenCompraId = orden.Id
            }, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.False(orden.Anulada);
            Assert.Equal("PorPagar", orden.Estado);
            Assert.Equal(25m, stockSede.StockActual); // 15 + 10 reintegrado
        }

        [Fact]
        public async Task GetOrdenesCompraQueryHandler_PorDefecto_NoDebeIncluirOrdenesAnuladasEnElCierre()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var ordenActiva1 = new OrdenCompraInventario("FAC-001", DateTime.UtcNow, 33.15m);
            var ordenActiva2 = new OrdenCompraInventario("FAC-002", DateTime.UtcNow, 50.00m);
            var ordenAnulada = new OrdenCompraInventario("00050235", DateTime.UtcNow, 100.00m);
            ordenAnulada.Anular(Guid.NewGuid(), "Anulada por error");

            var ordenesList = new List<OrdenCompraInventario> { ordenActiva1, ordenActiva2, ordenAnulada };
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesList.BuildMockDbSet().Object);

            var handler = new GetOrdenesCompraQueryHandler(mockContext.Object);

            // Act 1: Consulta normal de cierre / órdenes activas
            var activas = await handler.Handle(new GetOrdenesCompraQuery { Estado = "Todos", SoloAnuladas = false }, CancellationToken.None);

            // Assert 1: La orden anulada NO aparece ni suma en el cierre
            Assert.Equal(2, activas.Count);
            Assert.DoesNotContain(activas, o => o.NumeroFactura == "00050235");
            Assert.Equal(83.15m, activas.Sum(o => o.SaldoPendienteUSD));

            // Act 2: Consulta exclusiva para Configuración -> Anulaciones
            var anuladas = await handler.Handle(new GetOrdenesCompraQuery { SoloAnuladas = true }, CancellationToken.None);

            // Assert 2: Solo devuelve la orden anulada para poder restaurarla
            Assert.Single(anuladas);
            Assert.Equal("00050235", anuladas[0].NumeroFactura);
            Assert.True(anuladas[0].Anulada);
            Assert.Equal("Anulada por error", anuladas[0].MotivoAnulacion);
        }

        [Fact]
        public void OrdenCompraInventario_ModificarProveedor_DebeActualizarProveedorYRegistrarLogEnObservaciones()
        {
            // Arrange
            var provAnterior = new Proveedor("J-12345678-9", "FARMANATURA, C.A", "dir", "0414-1234567");
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m, provAnterior.Id, "Factura inicial");
            orden.AsignarProveedor(provAnterior);

            var nuevoProv = new Proveedor("J-98765432-1", "DROGUERIA NIZA, C.A", "dir 2", "0424-9876543");

            // Act
            orden.ModificarProveedor(nuevoProv, "Error de tipeo al cargar", "Lic. Administradora");

            // Assert
            Assert.Equal(nuevoProv.Id, orden.ProveedorId);
            Assert.Equal(nuevoProv, orden.Proveedor);
            Assert.Contains("Proveedor modificado de 'FARMANATURA, C.A' a 'DROGUERIA NIZA, C.A'", orden.Observaciones);
            Assert.Contains("Error de tipeo al cargar", orden.Observaciones);
            Assert.Contains("Lic. Administradora", orden.Observaciones);
        }

        [Fact]
        public async Task ModificarProveedorOrdenCompraCommandHandler_DebeActualizarYGuardarEnContexto()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var provAnterior = new Proveedor("J-12345678-9", "FARMANATURA, C.A", "dir", "0414-1234567");
            var orden = new OrdenCompraInventario("00050235", DateTime.UtcNow, 33.15m, provAnterior.Id);
            orden.AsignarProveedor(provAnterior);

            var nuevoProv = new Proveedor("J-98765432-1", "DROGUERIA NIZA, C.A", "dir 2", "0424-9876543");

            var ordenesList = new List<OrdenCompraInventario> { orden };
            var proveedoresList = new List<Proveedor> { provAnterior, nuevoProv };

            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(proveedoresList.BuildMockDbSet().Object);

            var handler = new ModificarProveedorOrdenCompraCommandHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new ModificarProveedorOrdenCompraCommand
            {
                OrdenCompraId = orden.Id,
                NuevoProveedorId = nuevoProv.Id,
                Motivo = "Equivocación en proveedor",
                UsuarioNombre = "Administrador"
            }, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(nuevoProv.Id, orden.ProveedorId);
            Assert.Contains("Equivocación en proveedor", orden.Observaciones);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
