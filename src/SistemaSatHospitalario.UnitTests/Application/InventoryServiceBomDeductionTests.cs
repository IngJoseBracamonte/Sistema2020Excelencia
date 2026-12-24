using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class InventoryServiceBomDeductionTests
    {
        [Fact]
        public async Task DeductInventoryForServiceDetailAsync_Should_DeductEveryBomComponent_When_LegacyFlagIsFalse()
        {
            // Arrange: legacy medication code with a populated BOM but a false RequiresInventory flag.
            var service = new ServicioClinico(
                "MED-BOM-TEST",
                "KIT MEDICAMENTO DE PRUEBA",
                25m,
                "MEDICAMENTO")
            {
                RequiereInventario = false
            };

            var sedeId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var detalleId = Guid.NewGuid();

            var insumoA = new Insumo(
                "INS-BOM-A",
                "GUANTES ESTERILES 7",
                50m,
                UnidadMedidaEnum.UNIDAD,
                0.25m,
                permiteFraccionamiento: false,
                targetSedeId: sedeId);
            var insumoB = new Insumo(
                "INS-BOM-B",
                "JERINGA 20CC",
                50m,
                UnidadMedidaEnum.UNIDAD,
                0.40m,
                permiteFraccionamiento: false,
                targetSedeId: sedeId);

            var stockA = new StockSede(insumoA.Id, sedeId, 10m);
            var stockB = new StockSede(insumoB.Id, sedeId, 12m);

            var recipes = new List<ServicioInsumoReceta>
            {
                new(service.Id, insumoA.Id, 2m, UnidadMedidaEnum.UNIDAD) { Insumo = insumoA },
                new(service.Id, insumoB.Id, 3m, UnidadMedidaEnum.UNIDAD) { Insumo = insumoB }
            };

            var serviceSet = new List<ServicioClinico> { service }.BuildMockDbSet();
            var recipeSet = recipes.BuildMockDbSet();
            var stockSet = new List<StockSede> { stockA, stockB }.BuildMockDbSet();
            var movementSet = new List<MovimientoInsumo>().BuildMockDbSet();
            var consumptionSet = new List<ConsumoServicioRealizado>().BuildMockDbSet();
            var addedConsumptions = new List<ConsumoServicioRealizado>();
            consumptionSet
                .Setup(x => x.Add(It.IsAny<ConsumoServicioRealizado>()))
                .Callback<ConsumoServicioRealizado>(addedConsumptions.Add);

            var db = new Mock<IApplicationDbContext>();
            db.Setup(x => x.ServiciosClinicos).Returns(serviceSet.Object);
            db.Setup(x => x.ServiciosInsumoRecetas).Returns(recipeSet.Object);
            db.Setup(x => x.StocksSedes).Returns(stockSet.Object);
            db.Setup(x => x.MovimientosInsumo).Returns(movementSet.Object);
            db.Setup(x => x.ConsumosServiciosRealizados).Returns(consumptionSet.Object);
            db.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            var inventory = new InventoryService(db.Object, NullLogger<InventoryService>.Instance);
            var request = new DeductServiceContext(
                detalleId,
                service.Id,
                service.Codigo,
                service.Descripcion,
                2m,
                cuentaId,
                sedeId);

            // Act
            await inventory.DeductInventoryForServiceDetailAsync(request, CancellationToken.None);

            // Assert: both BOM lines are consumed, not just the first one.
            Assert.Equal(6m, stockA.StockActual);
            Assert.Equal(6m, stockB.StockActual);
            movementSet.Verify(
                x => x.Add(It.IsAny<MovimientoInsumo>()),
                Times.Exactly(2));
            consumptionSet.Verify(
                x => x.Add(It.IsAny<ConsumoServicioRealizado>()),
                Times.Exactly(2));
            Assert.Equal(2, addedConsumptions.Count);
            Assert.All(addedConsumptions, consumo => Assert.Equal(sedeId, consumo.SedeId));
            db.Verify(
                x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task RestoreInventoryForServiceDetailAsync_Should_ReturnComponentsToOriginalWarehouse_And_BeIdempotent()
        {
            // Arrange
            var detalleId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var sedeOriginalId = Guid.NewGuid();

            var insumo = new Insumo(
                "INS-RETURN-01",
                "GUANTES ESTERILES",
                0m,
                UnidadMedidaEnum.UNIDAD,
                0.25m,
                permiteFraccionamiento: false,
                targetSedeId: sedeOriginalId);

            var consumo = new ConsumoServicioRealizado(
                detalleId,
                insumo.Id,
                4m,
                1m,
                sedeOriginalId);

            var stock = new StockSede(insumo.Id, sedeOriginalId, 3m);
            var consumptions = new List<ConsumoServicioRealizado> { consumo };
            var stockRows = new List<StockSede> { stock };
            var movementRows = new List<MovimientoInsumo>();
            var movementSet = movementRows.BuildMockDbSet();
            movementSet
                .Setup(x => x.Add(It.IsAny<MovimientoInsumo>()))
                .Callback<MovimientoInsumo>(movementRows.Add);

            var db = new Mock<IApplicationDbContext>();
            db.Setup(x => x.ConsumosServiciosRealizados).Returns(consumptions.BuildMockDbSet().Object);
            db.Setup(x => x.Insumos).Returns(new List<Insumo> { insumo }.BuildMockDbSet().Object);
            db.Setup(x => x.StocksSedes).Returns(stockRows.BuildMockDbSet().Object);
            db.Setup(x => x.MovimientosInsumo).Returns(movementSet.Object);

            var inventory = new InventoryService(db.Object, NullLogger<InventoryService>.Instance);

            // Act: first cancellation restores stock; a retry must not return it a second time.
            var restoredFirstTime = await inventory.RestoreInventoryForServiceDetailAsync(
                detalleId,
                cuentaId,
                null,
                CancellationToken.None);

            var restoredSecondTime = await inventory.RestoreInventoryForServiceDetailAsync(
                detalleId,
                cuentaId,
                null,
                CancellationToken.None);

            // Assert
            Assert.Equal(1, restoredFirstTime);
            Assert.Equal(0, restoredSecondTime);
            Assert.Equal(7m, stock.StockActual);
            Assert.True(consumo.EstaRevertido);
            Assert.NotNull(consumo.FechaReversion);
            Assert.Single(movementRows);
            Assert.Equal(TipoMovimientoInsumo.Devolucion, movementRows[0].TipoMovimiento);
            Assert.Equal(4m, movementRows[0].CantidadBase);
            Assert.Equal(sedeOriginalId, movementRows[0].SedeId);

            // The caller owns SaveChanges so stock, ledger and service cancellation persist together.
            db.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeductInventoryForServiceDetailAsync_Should_KeepOptOut_When_FlagIsFalseAndNoBomExists()
        {
            // Arrange: an explicit inventory opt-out remains valid for services without a BOM.
            var service = new ServicioClinico(
                "MED-NO-STOCK-TEST",
                "SERVICIO SIN CONSUMO",
                10m,
                "MEDICAMENTO")
            {
                RequiereInventario = false
            };

            var serviceSet = new List<ServicioClinico> { service }.BuildMockDbSet();
            var recipeSet = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var db = new Mock<IApplicationDbContext>();
            db.Setup(x => x.ServiciosClinicos).Returns(serviceSet.Object);
            db.Setup(x => x.ServiciosInsumoRecetas).Returns(recipeSet.Object);

            var inventory = new InventoryService(db.Object, NullLogger<InventoryService>.Instance);
            var request = new DeductServiceContext(
                Guid.NewGuid(),
                service.Id,
                service.Codigo,
                service.Descripcion,
                1m,
                Guid.NewGuid(),
                Guid.NewGuid());

            // Act
            await inventory.DeductInventoryForServiceDetailAsync(request, CancellationToken.None);

            // Assert
            db.Verify(
                x => x.SaveChangesAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }
}
