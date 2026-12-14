using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Controllers
{
    public class InventoryControllerComprasTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<IInventoryService> _mockInventoryService;
        private readonly Mock<IMediator> _mockMediator;
        private readonly Mock<ILogger<InventoryController>> _mockLogger;
        private readonly Mock<ICurrentUserService> _mockUserService;
        private readonly Mock<ICatalogLookupService> _mockCatalogLookup;
        private readonly Mock<IExcelService> _mockExcelService;
        private readonly InventoryController _controller;

        public InventoryControllerComprasTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockInventoryService = new Mock<IInventoryService>();
            _mockMediator = new Mock<IMediator>();
            _mockLogger = new Mock<ILogger<InventoryController>>();
            _mockUserService = new Mock<ICurrentUserService>();
            _mockCatalogLookup = new Mock<ICatalogLookupService>();
            _mockExcelService = new Mock<IExcelService>();

            _mockUserService.Setup(u => u.UserId).Returns(Guid.NewGuid());
            _mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor>().BuildMockDbSet().Object);

            _controller = new InventoryController(
                _mockContext.Object,
                _mockInventoryService.Object,
                _mockMediator.Object,
                _mockLogger.Object,
                _mockUserService.Object,
                _mockCatalogLookup.Object,
                _mockExcelService.Object
            );
        }

        private static Mock<DbSet<T>> CreateMockDbSet<T>(List<T> sourceList) where T : class
        {
            return sourceList.BuildMockDbSet();
        }

        [Fact]
        public async Task RecordPurchase_FacturaDuplicadaParaMismoProveedor_RetornaBadRequest()
        {
            // Arrange
            var proveedorId = Guid.NewGuid();
            var ordenExistente = new OrdenCompraInventario(
                "00019988",
                DateTime.Now.AddDays(-2),
                new DesgloseTributario(192.47m, 146.47m, 30.79m, 75.00m),
                proveedorId: proveedorId,
                observaciones: "Factura previa DROCAR"
            );

            var ordenesDbSet = CreateMockDbSet(new List<OrdenCompraInventario> { ordenExistente });
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var dto = new RecordPurchaseDto
            {
                NumeroFactura = "00019988",
                ProveedorId = proveedorId,
                ProveedorNombre = "DROCAR, FP",
                TasaCambio = 875.65m,
                PorcentajeRetencionIva = 75.00m,
                Items = new List<PurchaseItemDto>
                {
                    new PurchaseItemDto
                    {
                        InsumoId = Guid.NewGuid(),
                        Cantidad = 6,
                        PrecioCostoUSD = 6.984m
                    }
                }
            };

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert
            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.NotNull(badRequest.Value);
            var responseString = badRequest.Value.ToString();
            Assert.Contains("Ya existe una factura activa registrada con el número '00019988'", responseString);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never());
        }

        [Fact]
        public async Task RecordPurchase_FacturaSinProveedor_NoColisionaConFacturaDeOtroProveedor()
        {
            // Arrange
            var proveedorExistenteId = Guid.NewGuid();
            var ordenExistente = new OrdenCompraInventario(
                "00019988",
                DateTime.Now.AddDays(-2),
                new DesgloseTributario(192.47m, 146.47m, 30.79m, 75.00m),
                proveedorId: proveedorExistenteId,
                observaciones: "Factura previa con Proveedor Existente"
            );

            var ordenesDbSet = CreateMockDbSet(new List<OrdenCompraInventario> { ordenExistente });
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesDbSet.Object);

            var insumoId = Guid.NewGuid();
            var insumo = new Insumo("MACRO1", "MACROGOTERO", 0, UnidadMedidaEnum.UNIDAD, 1.00m);
            _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo> { insumo }).Object);
            _mockContext.Setup(c => c.StocksSedes).Returns(CreateMockDbSet(new List<StockSede>()).Object);
            _mockContext.Setup(c => c.MovimientosInsumo).Returns(CreateMockDbSet(new List<MovimientoInsumo>()).Object);

            // Mismo número de factura pero SIN proveedor (compra general)
            var dto = new RecordPurchaseDto
            {
                NumeroFactura = "00019988",
                ProveedorId = null,
                ProveedorNombre = "General",
                TasaCambio = 50.00m,
                PorcentajeRetencionIva = 75.00m,
                BaseImponibleUSD = 6.00m,
                TotalIvaUSD = 0.96m,
                TotalFacturaUSD = 6.96m,
                Items = new List<PurchaseItemDto>
                {
                    new PurchaseItemDto
                    {
                        InsumoId = insumo.Id,
                        Cantidad = 6,
                        PrecioCostoUSD = 1.00m
                    }
                }
            };

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert: No debe ser BadRequest de duplicado
            Assert.IsType<OkObjectResult>(result);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
        }

        [Fact]
        public async Task RecordPurchase_ProveedorIdInexistente_ResuelveNullDeFormaSegura()
        {
            // Arrange
            var proveedorIdInexistente = Guid.NewGuid();
            var insumo = new Insumo("MACRO1", "MACROGOTERO", 0, UnidadMedidaEnum.UNIDAD, 1.00m);
            var mockOrdenes = CreateMockDbSet(new List<OrdenCompraInventario>());
            OrdenCompraInventario? ordenCapturada = null;
            mockOrdenes.Setup(m => m.Add(It.IsAny<OrdenCompraInventario>()))
                .Callback<OrdenCompraInventario>(o => ordenCapturada = o);

            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenes.Object);
            _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo> { insumo }).Object);
            _mockContext.Setup(c => c.StocksSedes).Returns(CreateMockDbSet(new List<StockSede>()).Object);
            _mockContext.Setup(c => c.MovimientosInsumo).Returns(CreateMockDbSet(new List<MovimientoInsumo>()).Object);
            // La BD de Proveedores está vacía (el ID no existe)
            _mockContext.Setup(c => c.Proveedores).Returns(CreateMockDbSet(new List<Proveedor>()).Object);

            var dto = new RecordPurchaseDto
            {
                NumeroFactura = "FAC-NUEVA-001",
                ProveedorId = proveedorIdInexistente,
                ProveedorNombre = "Proveedor Fantasma",
                TasaCambio = 50.00m,
                PorcentajeRetencionIva = 75.00m,
                BaseImponibleUSD = 6.00m,
                TotalIvaUSD = 0.96m,
                TotalFacturaUSD = 6.96m,
                Items = new List<PurchaseItemDto>
                {
                    new PurchaseItemDto
                    {
                        InsumoId = insumo.Id,
                        Cantidad = 6,
                        PrecioCostoUSD = 1.00m
                    }
                }
            };

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert: Ok y la orden creada tiene ProveedorId = null para evitar FK failure
            Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(ordenCapturada);
            Assert.Null(ordenCapturada.ProveedorId);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
        }

        [Fact]
        public async Task RecordPurchase_ConFacturaDrocar00019988_CalculaExactamenteTotalesYPersisteAtomicamente()
        {
            // Arrange
            var proveedorId = Guid.NewGuid();
            var insumos = new List<Insumo>
            {
                new Insumo("MACRO1", "MACROGOTERO X 25 (E)", 0, UnidadMedidaEnum.UNIDAD, 0.2794m),
                new Insumo("BRECOR", "BOLSA RECOLECTORA DE ORINA 2000 ML", 0, UnidadMedidaEnum.UNIDAD, 0.5238m),
                new Insumo("ALCOHGAL", "ALCOHOL DE GALON AL 70% (E)", 0, UnidadMedidaEnum.UNIDAD, 18.43m),
                new Insumo("OBTU", "OBTURADOR X 100 (AMARILLO)", 0, UnidadMedidaEnum.UNIDAD, 0.0825m),
                new Insumo("TUENDO6", "TUBO ENDOTRAQUEAL CON BALON # 6 (E)", 0, UnidadMedidaEnum.UNIDAD, 1.2707m),
                new Insumo("TUENDO8", "TUBO ENDOTRAQUEAL CON BALON # 8 (E)", 0, UnidadMedidaEnum.UNIDAD, 1.4550m),
                new Insumo("VICRY30", "SUTURA VICRYL 3.0 SH 316", 0, UnidadMedidaEnum.UNIDAD, 1.6684m),
                new Insumo("VICRY3.0RB", "SUTURA VICRYL 3.0 RB1 J305", 0, UnidadMedidaEnum.UNIDAD, 2.2989m),
                new Insumo("SUTU0", "SUTURA SUTUPACK 0 SA86", 0, UnidadMedidaEnum.UNIDAD, 1.7460m),
                new Insumo("BOMINF100", "BOMBA DE INFUSION ELASTOMERICA", 0, UnidadMedidaEnum.UNIDAD, 14.9574m),
                new Insumo("CECUIOD", "CEPILLO QUIRURGICO SOLUCION IODADA (E)", 0, UnidadMedidaEnum.UNIDAD, 0.6887m)
            };

            var stockList = new List<StockSede>();
            var movimientosList = new List<MovimientoInsumo>();
            var ordenesList = new List<OrdenCompraInventario>();

            var mockInsumosDbSet = CreateMockDbSet(insumos);
            var mockStockDbSet = CreateMockDbSet(stockList);
            var mockMovimientosDbSet = CreateMockDbSet(movimientosList);
            var mockOrdenesDbSet = CreateMockDbSet(ordenesList);

            _mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            _mockContext.Setup(c => c.StocksSedes).Returns(mockStockDbSet.Object);
            _mockContext.Setup(c => c.MovimientosInsumo).Returns(mockMovimientosDbSet.Object);
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenesDbSet.Object);

            OrdenCompraInventario? ordenCapturada = null;
            mockOrdenesDbSet.Setup(m => m.Add(It.IsAny<OrdenCompraInventario>()))
                .Callback<OrdenCompraInventario>(o => ordenCapturada = o);

            var dto = new RecordPurchaseDto
            {
                NumeroFactura = "00019988",
                ProveedorId = proveedorId,
                ProveedorNombre = "ANGULO REPRESENTACIONES / DROCAR, FP",
                TasaCambio = 875.65m,
                PorcentajeRetencionIva = 75.00m,
                BaseImponibleUSD = 192.47m,
                BaseExentaUSD = 146.47m,
                TotalIvaUSD = 30.79m,
                TotalFacturaUSD = 369.73m,
                Items = new List<PurchaseItemDto>
                {
                    new PurchaseItemDto { InsumoId = insumos[0].Id, Cantidad = 150, PrecioCostoUSD = 0.2794m, SubtotalUSD = 41.90m, SubtotalBs = 36693.24m, AplicaIva = false, PorcentajeIva = 0m },
                    new PurchaseItemDto { InsumoId = insumos[1].Id, Cantidad = 20, PrecioCostoUSD = 0.5238m, SubtotalUSD = 10.48m, SubtotalBs = 9173.20m, AplicaIva = true, PorcentajeIva = 16.00m },
                    new PurchaseItemDto { InsumoId = insumos[2].Id, Cantidad = 3, PrecioCostoUSD = 18.43m, SubtotalUSD = 55.29m, SubtotalBs = 48414.72m, AplicaIva = false, PorcentajeIva = 0m },
                    new PurchaseItemDto { InsumoId = insumos[3].Id, Cantidad = 100, PrecioCostoUSD = 0.0825m, SubtotalUSD = 8.25m, SubtotalBs = 7219.74m, AplicaIva = false, PorcentajeIva = 0m },
                    new PurchaseItemDto { InsumoId = insumos[4].Id, Cantidad = 10, PrecioCostoUSD = 1.2707m, SubtotalUSD = 12.71m, SubtotalBs = 11126.90m, AplicaIva = false, PorcentajeIva = 0m },
                    new PurchaseItemDto { InsumoId = insumos[5].Id, Cantidad = 10, PrecioCostoUSD = 1.4550m, SubtotalUSD = 14.55m, SubtotalBs = 12740.80m, AplicaIva = false, PorcentajeIva = 0m },
                    new PurchaseItemDto { InsumoId = insumos[6].Id, Cantidad = 24, PrecioCostoUSD = 1.6684m, SubtotalUSD = 40.04m, SubtotalBs = 35062.56m, AplicaIva = true, PorcentajeIva = 16.00m },
                    new PurchaseItemDto { InsumoId = insumos[7].Id, Cantidad = 24, PrecioCostoUSD = 2.2989m, SubtotalUSD = 55.17m, SubtotalBs = 48312.72m, AplicaIva = true, PorcentajeIva = 16.00m },
                    new PurchaseItemDto { InsumoId = insumos[8].Id, Cantidad = 24, PrecioCostoUSD = 1.7460m, SubtotalUSD = 41.90m, SubtotalBs = 36693.12m, AplicaIva = true, PorcentajeIva = 16.00m },
                    new PurchaseItemDto { InsumoId = insumos[9].Id, Cantidad = 3, PrecioCostoUSD = 14.9574m, SubtotalUSD = 44.87m, SubtotalBs = 39292.35m, AplicaIva = true, PorcentajeIva = 16.00m },
                    new PurchaseItemDto { InsumoId = insumos[10].Id, Cantidad = 20, PrecioCostoUSD = 0.6887m, SubtotalUSD = 13.77m, SubtotalBs = 12061.20m, AplicaIva = false, PorcentajeIva = 0m }
                }
            };

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(okResult);

            // Se debe haber persistido exactamente UNA sola vez en un commit atómico
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());

            // La orden capturada debe tener los valores exactos de la factura DROCAR
            Assert.NotNull(ordenCapturada);
            Assert.Equal("00019988", ordenCapturada.NumeroFactura);
            Assert.Equal(192.47m, ordenCapturada.MontoBaseImponibleUSD);
            Assert.Equal(146.47m, ordenCapturada.MontoExentoUSD);
            Assert.Equal(30.79m, ordenCapturada.MontoIvaUSD);
            Assert.Equal(75.00m, ordenCapturada.PorcentajeRetencionIva);
            Assert.Equal(369.73m, ordenCapturada.MontoTotalFacturaUSD);
            Assert.Equal(23.09m, ordenCapturada.MontoIvaRetenidoUSD);
            Assert.Equal(346.64m, ordenCapturada.MontoTotalUSD);
            Assert.Equal(346.64m, ordenCapturada.SaldoPendienteUSD);
            Assert.Equal("PorPagar", ordenCapturada.Estado);
        }

        private static List<Insumo> CrearInsumosJoskar() => new()
        {
            new Insumo("CLEO1512", "AZOLINA", 0, UnidadMedidaEnum.UNIDAD, 6.3609m),
            new Insumo("CLEO1517", "CEFTRIAXONA", 0, UnidadMedidaEnum.UNIDAD, 1.1592m),
            new Insumo("CLEO1530", "FLUMACENIL", 0, UnidadMedidaEnum.UNIDAD, 14.5645m),
            new Insumo("CLEO1536", "HALOPERIDOL", 0, UnidadMedidaEnum.UNIDAD, 1.3910m),
            new Insumo("CLEO1544", "MEROPENEM 1GR", 0, UnidadMedidaEnum.UNIDAD, 7.4719m)
        };

        private static RecordPurchaseDto CrearDtoJoskar(List<Insumo> insumos, decimal? descuentoUSD, decimal baseExentaUSD)
        {
            return new RecordPurchaseDto
            {
                NumeroFactura = "00072377",
                ProveedorId = Guid.NewGuid(),
                ProveedorNombre = "DROGUERIA JOSKAR C.A.",
                TasaCambio = 876.80m,
                PorcentajeRetencionIva = 0m,
                BaseImponibleUSD = 0m,
                BaseExentaUSD = baseExentaUSD,
                TotalIvaUSD = 0m,
                TotalFacturaUSD = baseExentaUSD,
                MontoDescuentoUSD = descuentoUSD,
                Items = new List<PurchaseItemDto>
                {
                    new() { InsumoId = insumos[0].Id, Cantidad = 10, PrecioCostoUSD = 6.3609m, SubtotalUSD = 63.61m, AplicaIva = false, PorcentajeIva = 0m },
                    new() { InsumoId = insumos[1].Id, Cantidad = 100, PrecioCostoUSD = 1.1592m, SubtotalUSD = 115.92m, AplicaIva = false, PorcentajeIva = 0m },
                    new() { InsumoId = insumos[2].Id, Cantidad = 10, PrecioCostoUSD = 14.5645m, SubtotalUSD = 145.65m, AplicaIva = false, PorcentajeIva = 0m },
                    new() { InsumoId = insumos[3].Id, Cantidad = 20, PrecioCostoUSD = 1.3910m, SubtotalUSD = 27.82m, AplicaIva = false, PorcentajeIva = 0m },
                    new() { InsumoId = insumos[4].Id, Cantidad = 10, PrecioCostoUSD = 7.4719m, SubtotalUSD = 74.72m, AplicaIva = false, PorcentajeIva = 0m }
                }
            };
        }

        private OrdenCompraInventario? ConfigurarMocksYCapturarOrden(List<Insumo> insumos, out Mock<DbSet<OrdenCompraInventario>> mockOrdenes)
        {
            var mockInsumosDbSet = CreateMockDbSet(insumos);
            var mockStockDbSet = CreateMockDbSet(new List<StockSede>());
            var mockMovimientosDbSet = CreateMockDbSet(new List<MovimientoInsumo>());
            mockOrdenes = CreateMockDbSet(new List<OrdenCompraInventario>());

            _mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            _mockContext.Setup(c => c.StocksSedes).Returns(mockStockDbSet.Object);
            _mockContext.Setup(c => c.MovimientosInsumo).Returns(mockMovimientosDbSet.Object);
            _mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenes.Object);
            return null;
        }

        [Fact]
        public async Task RecordPurchase_ConFacturaJoskar00072377ConDescuentoVolumen_PersisteTotalNetoYDescuento()
        {
            // Arrange
            var insumos = CrearInsumosJoskar();
            ConfigurarMocksYCapturarOrden(insumos, out var mockOrdenes);
            OrdenCompraInventario? ordenCapturada = null;
            mockOrdenes.Setup(m => m.Add(It.IsAny<OrdenCompraInventario>()))
                .Callback<OrdenCompraInventario>(o => ordenCapturada = o);

            // Sub-total 427.72 - Descuento 1% (4.28) = 423.44 USD
            var dto = CrearDtoJoskar(insumos, descuentoUSD: 4.28m, baseExentaUSD: 423.44m);

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(ordenCapturada);
            Assert.Equal("00072377", ordenCapturada.NumeroFactura);
            Assert.Equal(4.28m, ordenCapturada.MontoDescuentoUSD);
            Assert.Equal(423.44m, ordenCapturada.MontoExentoUSD);
            Assert.Equal(0m, ordenCapturada.MontoIvaUSD);
            Assert.Equal(423.44m, ordenCapturada.MontoTotalFacturaUSD);
            Assert.Equal(423.44m, ordenCapturada.SaldoPendienteUSD);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
        }

        [Fact]
        public async Task RecordPurchase_SinDescuentoEnviado_NoAlteraTotalesDeLaFactura()
        {
            // Arrange
            var insumos = CrearInsumosJoskar();
            ConfigurarMocksYCapturarOrden(insumos, out var mockOrdenes);
            OrdenCompraInventario? ordenCapturada = null;
            mockOrdenes.Setup(m => m.Add(It.IsAny<OrdenCompraInventario>()))
                .Callback<OrdenCompraInventario>(o => ordenCapturada = o);

            var dto = CrearDtoJoskar(insumos, descuentoUSD: null, baseExentaUSD: 427.72m);

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(result);
            Assert.NotNull(ordenCapturada);
            Assert.Equal(0m, ordenCapturada.MontoDescuentoUSD);
            Assert.Equal(427.72m, ordenCapturada.MontoTotalFacturaUSD);
        }

        [Fact]
        public async Task RecordPurchase_ConDescuentoMayorAlSubtotal_RetornaBadRequest()
        {
            // Arrange
            var insumos = CrearInsumosJoskar();
            ConfigurarMocksYCapturarOrden(insumos, out _);
            var dto = CrearDtoJoskar(insumos, descuentoUSD: 500m, baseExentaUSD: 427.72m);

            // Act
            var result = await _controller.RecordPurchase(dto, CancellationToken.None);

            // Assert
            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("descuento", badRequest.Value!.ToString(), StringComparison.OrdinalIgnoreCase);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never());
        }
    }
}

