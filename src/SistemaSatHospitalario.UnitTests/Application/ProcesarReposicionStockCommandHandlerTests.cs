using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ProcesarReposicionStockCommandHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILogger<ProcesarReposicionStockCommandHandler>> _mockLogger;

        public ProcesarReposicionStockCommandHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLogger = new Mock<ILogger<ProcesarReposicionStockCommandHandler>>();
        }

        [Fact]
        public async Task Should_Process_Batch_Transfer_Of_N_Items_With_Individual_Observations()
        {
            // Arrange
            var sedeOrigenId = Guid.NewGuid();
            var sedeDestinoId = Guid.NewGuid();
            var insumo1Id = Guid.NewGuid();
            var insumo2Id = Guid.NewGuid();
            var usuarioId = Guid.NewGuid().ToString();

            var stockOrigen1 = new StockSede(insumo1Id, sedeOrigenId, 50m);
            var stockOrigen2 = new StockSede(insumo2Id, sedeOrigenId, 30m);
            var stockDestino1 = new StockSede(insumo1Id, sedeDestinoId, 10m);

            var stocksList = new List<StockSede> { stockOrigen1, stockOrigen2, stockDestino1 };
            var mockStocksDbSet = stocksList.BuildMockDbSet();
            _mockContext.Setup(c => c.StocksSedes).Returns(mockStocksDbSet.Object);

            var transferenciasList = new List<TransferenciaReposicionStock>();
            var mockTransferenciasDbSet = transferenciasList.BuildMockDbSet();
            _mockContext.Setup(c => c.TransferenciasReposicionStock).Returns(mockTransferenciasDbSet.Object);
            _mockContext.Setup(c => c.TransferenciasReposicionStock.Add(It.IsAny<TransferenciaReposicionStock>()))
                .Callback<TransferenciaReposicionStock>(t => transferenciasList.Add(t));

            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            var handler = new ProcesarReposicionStockCommandHandler(_mockContext.Object, _mockLogger.Object);

            var command = new ProcesarReposicionStockCommand
            {
                SedeOrigenId = sedeOrigenId,
                SedeDestinoId = sedeDestinoId,
                Motivo = "Devolución por Talla / Calibre Incorrecto",
                UsuarioId = usuarioId,
                Items = new List<InsumoTransferenciaItemDto>
                {
                    new()
                    {
                        InsumoId = insumo1Id,
                        Cantidad = 5m,
                        Observaciones = "Guantes talla 7.5 devueltos por caja abierta"
                    },
                    new()
                    {
                        InsumoId = insumo2Id,
                        Cantidad = 3m,
                        Observaciones = "Jeringas 10ml con fecha próxima de vencimiento"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(45m, stockOrigen1.StockActual);
            Assert.Equal(15m, stockDestino1.StockActual);
            Assert.Equal(27m, stockOrigen2.StockActual);

            // Verificar que se crearon los 2 registros de auditoría con sus observaciones individuales
            Assert.Equal(2, transferenciasList.Count);
            var t1 = transferenciasList.First(t => t.InsumoId == insumo1Id);
            var t2 = transferenciasList.First(t => t.InsumoId == insumo2Id);

            Assert.Equal(5m, t1.Cantidad);
            Assert.Equal("Guantes talla 7.5 devueltos por caja abierta", t1.Observaciones);

            Assert.Equal(3m, t2.Cantidad);
            Assert.Equal("Jeringas 10ml con fecha próxima de vencimiento", t2.Observaciones);

            // Ambos ítems deben compartir el mismo GrupoOperacionId
            Assert.NotNull(t1.GrupoOperacionId);
            Assert.NotNull(t2.GrupoOperacionId);
            Assert.Equal(t1.GrupoOperacionId, t2.GrupoOperacionId);

            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Should_Fail_And_Not_Persist_When_Any_Item_Has_Insufficient_Stock()
        {
            // Arrange
            var sedeOrigenId = Guid.NewGuid();
            var sedeDestinoId = Guid.NewGuid();
            var insumoSuficienteId = Guid.NewGuid();
            var insumoInsuficienteId = Guid.NewGuid();

            var stockOrigen1 = new StockSede(insumoSuficienteId, sedeOrigenId, 50m);
            var stockOrigen2 = new StockSede(insumoInsuficienteId, sedeOrigenId, 2m); // Solo 2 disponibles

            var stocksList = new List<StockSede> { stockOrigen1, stockOrigen2 };
            var mockStocksDbSet = stocksList.BuildMockDbSet();
            _mockContext.Setup(c => c.StocksSedes).Returns(mockStocksDbSet.Object);

            var transferenciasList = new List<TransferenciaReposicionStock>();
            var mockTransferenciasDbSet = transferenciasList.BuildMockDbSet();
            _mockContext.Setup(c => c.TransferenciasReposicionStock).Returns(mockTransferenciasDbSet.Object);

            var handler = new ProcesarReposicionStockCommandHandler(_mockContext.Object, _mockLogger.Object);

            var command = new ProcesarReposicionStockCommand
            {
                SedeOrigenId = sedeOrigenId,
                SedeDestinoId = sedeDestinoId,
                Motivo = "Reposición por Insumo Dañado",
                UsuarioId = Guid.NewGuid().ToString(),
                Items = new List<InsumoTransferenciaItemDto>
                {
                    new() { InsumoId = insumoSuficienteId, Cantidad = 10m, Observaciones = "Item OK" },
                    new() { InsumoId = insumoInsuficienteId, Cantidad = 5m, Observaciones = "Item Insuficiente" } // Pide 5 pero hay 2
                }
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
            Assert.Contains("Stock insuficiente en sede origen", ex.Message);

            // Verificar que no se descontó nada del primer ítem (garantía atómica de integridad)
            Assert.Equal(50m, stockOrigen1.StockActual);
            Assert.Equal(2m, stockOrigen2.StockActual);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Should_Support_Legacy_Single_Item_Request()
        {
            // Arrange
            var sedeOrigenId = Guid.NewGuid();
            var sedeDestinoId = Guid.NewGuid();
            var insumoId = Guid.NewGuid();

            var stockOrigen = new StockSede(insumoId, sedeOrigenId, 20m);
            var stockDestino = new StockSede(insumoId, sedeDestinoId, 0m);

            var stocksList = new List<StockSede> { stockOrigen, stockDestino };
            var mockStocksDbSet = stocksList.BuildMockDbSet();
            _mockContext.Setup(c => c.StocksSedes).Returns(mockStocksDbSet.Object);

            var transferenciasList = new List<TransferenciaReposicionStock>();
            var mockTransferenciasDbSet = transferenciasList.BuildMockDbSet();
            _mockContext.Setup(c => c.TransferenciasReposicionStock).Returns(mockTransferenciasDbSet.Object);
            _mockContext.Setup(c => c.TransferenciasReposicionStock.Add(It.IsAny<TransferenciaReposicionStock>()))
                .Callback<TransferenciaReposicionStock>(t => transferenciasList.Add(t));

            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            var handler = new ProcesarReposicionStockCommandHandler(_mockContext.Object, _mockLogger.Object);

            var command = new ProcesarReposicionStockCommand
            {
                InsumoId = insumoId,
                Cantidad = 4m,
                SedeOrigenId = sedeOrigenId,
                SedeDestinoId = sedeDestinoId,
                Motivo = "Transferencia Inter-Sede Operativa",
                UsuarioId = Guid.NewGuid().ToString(),
                Observaciones = "Observación legado"
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(16m, stockOrigen.StockActual);
            Assert.Equal(4m, stockDestino.StockActual);
            Assert.Single(transferenciasList);
            Assert.Equal("Observación legado", transferenciasList[0].Observaciones);
        }
    }
}
