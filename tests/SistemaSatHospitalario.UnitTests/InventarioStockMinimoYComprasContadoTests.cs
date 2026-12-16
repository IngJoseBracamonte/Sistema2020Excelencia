using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Infrastructure.Services;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class InventarioStockMinimoYComprasContadoTests
    {
        [Fact]
        public async Task CreateInsumo_ConStockMinimo_PersisteEnInsumoYStockSedePrincipal()
        {
            // Arrange
            var insumosList = new List<Insumo>();
            var mockInsumosDbSet = insumosList.BuildMockDbSet();
            mockInsumosDbSet.Setup(d => d.Add(It.IsAny<Insumo>())).Callback<Insumo>(i => insumosList.Add(i));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(mockInsumosDbSet.Object);
            mockContext.Setup(c => c.CategoriasInsumo).Returns(new List<CategoriaInsumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(new List<MovimientoInsumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Notifications).Returns(new List<Core.Domain.Entities.Common.Notification>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.UnidadesMedida).Returns(new List<UnidadMedidaCatalogo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var controller = new InventoryController(
                mockContext.Object,
                new Mock<IInventoryService>().Object,
                new Mock<IMediator>().Object,
                new Mock<ILogger<InventoryController>>().Object,
                mockCurrentUser.Object,
                new Mock<ICatalogLookupService>().Object);

            // Act
            var response = await controller.CreateInsumo(new CreateInsumoDto
            {
                Codigo = "MED-MIN-001",
                Nombre = "AMOXICILINA 500MG",
                StockInicial = 20m,
                StockMinimo = 35m,
                UnidadMedidaBase = UnidadMedidaEnum.UNIDAD,
                CostoUnitarioBaseUSD = 2.50m,
                PermiteFraccionamiento = false
            }, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(response);
            var creado = Assert.Single(insumosList);
            Assert.Equal(35m, creado.StockMinimo);
            var stockPrincipal = Assert.Single(creado.StocksPorSede);
            Assert.Equal(SeedConstants.SedeId_Principal, stockPrincipal.SedeId);
            Assert.Equal(35m, stockPrincipal.StockMinimo);
            Assert.Equal(20m, stockPrincipal.StockActual);
        }

        [Fact]
        public async Task UpdateInsumo_ConStockMinimo_ActualizaInsumoYSincronizaStockSedePrincipal()
        {
            // Arrange
            var insumo = new Insumo("MED-UPD-001", "SOLUCION 0.9%", 50m, UnidadMedidaEnum.UNIDAD, 1.50m, false, stockMinimo: 0m);
            var insumosList = new List<Insumo> { insumo };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(insumosList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CategoriasInsumo).Returns(new List<CategoriaInsumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(insumo.StocksPorSede.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var controller = new InventoryController(
                mockContext.Object,
                new Mock<IInventoryService>().Object,
                new Mock<IMediator>().Object,
                new Mock<ILogger<InventoryController>>().Object,
                new Mock<ICurrentUserService>().Object,
                new Mock<ICatalogLookupService>().Object);

            // Act
            var response = await controller.UpdateInsumo(insumo.Id, new UpdateInsumoDto
            {
                Nombre = "SOLUCION 0.9% 500ML",
                UnidadMedidaBase = UnidadMedidaEnum.UNIDAD,
                CostoUnitarioBaseUSD = 1.75m,
                StockMinimo = 12m,
                PermiteFraccionamiento = false
            }, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(response);
            Assert.Equal(12m, insumo.StockMinimo);
            Assert.Equal(12m, insumo.StocksPorSede.First(s => s.SedeId == SeedConstants.SedeId_Principal).StockMinimo);
        }

        [Fact]
        public async Task ExportInventoryReport_RespetaStockMinimoConfiguradoYCeroSinForzarCinco_YGeneraExcelYPdf()
        {
            // Arrange
            var insumoSinMinimo = new Insumo("INS-001", "ARTICULO SIN MINIMO", 3m, UnidadMedidaEnum.UNIDAD, 5m, false, stockMinimo: 0m);
            var insumoStockBajo = new Insumo("INS-002", "ARTICULO EN ALERTA", 20m, UnidadMedidaEnum.UNIDAD, 2m, false, stockMinimo: 35m);
            var insumoAgotado = new Insumo("INS-003", "ARTICULO AGOTADO", 0m, UnidadMedidaEnum.UNIDAD, 10m, false, stockMinimo: 10m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumoSinMinimo, insumoStockBajo, insumoAgotado }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);

            DataTable? capturedTable = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel.Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => capturedTable = dt)
                .Returns(new byte[] { 1, 2, 3 });

            var pdfService = new PdfGenerationService();
            var handler = new ExportInventoryReportQueryHandler(mockContext.Object, mockExcel.Object, pdfService);

            // Act 1: Excel
            await handler.Handle(new ExportInventoryReportQuery { Formato = "excel" }, CancellationToken.None);

            // Assert 1: Excel respeta 0 (sin forzar 5) y 35, con estados exactos
            Assert.NotNull(capturedTable);
            var rowSinMin = capturedTable!.Rows.Cast<DataRow>().First(r => (string)r["CODIGO"] == "INS-001");
            Assert.Equal(0m, (decimal)rowSinMin["STOCK MINIMO"]);
            Assert.Equal("DISPONIBLE", (string)rowSinMin["ESTADO"]);

            var rowBajo = capturedTable.Rows.Cast<DataRow>().First(r => (string)r["CODIGO"] == "INS-002");
            Assert.Equal(35m, (decimal)rowBajo["STOCK MINIMO"]);
            Assert.Equal("STOCK BAJO", (string)rowBajo["ESTADO"]);

            var rowAgotado = capturedTable.Rows.Cast<DataRow>().First(r => (string)r["CODIGO"] == "INS-003");
            Assert.Equal(10m, (decimal)rowAgotado["STOCK MINIMO"]);
            Assert.Equal("AGOTADO", (string)rowAgotado["ESTADO"]);

            // Act 2: PDF (verifica que la nueva columna STOCK MÍN. y ColumnSpan compilan y renderizan PDF válido)
            var pdfBytes = await handler.Handle(new ExportInventoryReportQuery { Formato = "pdf" }, CancellationToken.None);
            Assert.NotNull(pdfBytes);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
        }

        [Fact]
        public async Task ExportInventoryReport_SoloDiferentesDeCero_ExcluyeCerosYMantienePositivosYNegativos()
        {
            // Arrange: 1 positivo (+5), 1 cero (0), 1 negativo (-2)
            var insumoPositivo = new Insumo("INS-POS", "JERINGA 5ML", 5m, UnidadMedidaEnum.UNIDAD, 1m, false);
            var insumoCero = new Insumo("INS-ZERO", "GUANTES AGOTADOS", 0m, UnidadMedidaEnum.UNIDAD, 2m, false);
            var insumoNegativo = new Insumo("INS-NEG", "ALCOHOL DESCUADRADO", 0m, UnidadMedidaEnum.UNIDAD, 3m, false);
            typeof(StockSede).GetProperty(nameof(StockSede.StockActual))?.SetValue(insumoNegativo.StocksPorSede.First(), -2m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumoPositivo, insumoCero, insumoNegativo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);

            DataTable? capturedTable = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel.Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => capturedTable = dt)
                .Returns(new byte[] { 1, 2, 3 });

            var pdfService = new PdfGenerationService();
            var handler = new ExportInventoryReportQueryHandler(mockContext.Object, mockExcel.Object, pdfService);

            // Act 1: SoloDiferentesDeCero = true -> incluye +5 y -2, excluye 0
            await handler.Handle(new ExportInventoryReportQuery { Formato = "excel", SoloDiferentesDeCero = true }, CancellationToken.None);

            Assert.NotNull(capturedTable);
            var codigosFiltrados = capturedTable!.Rows.Cast<DataRow>()
                .Select(r => (string)r["CODIGO"])
                .Where(c => !string.IsNullOrEmpty(c))
                .ToList();
            Assert.Equal(2, codigosFiltrados.Count);
            Assert.Contains("INS-POS", codigosFiltrados);
            Assert.Contains("INS-NEG", codigosFiltrados);
            Assert.DoesNotContain("INS-ZERO", codigosFiltrados);

            // Act 2: PDF con SoloDiferentesDeCero = true
            var pdfBytes = await handler.Handle(new ExportInventoryReportQuery { Formato = "pdf", SoloDiferentesDeCero = true }, CancellationToken.None);
            Assert.NotNull(pdfBytes);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

            // Act 3: Todos (SoloDiferentesDeCero = false) -> incluye los 3
            await handler.Handle(new ExportInventoryReportQuery { Formato = "excel", SoloDiferentesDeCero = false }, CancellationToken.None);
            var codigosTodos = capturedTable!.Rows.Cast<DataRow>()
                .Select(r => (string)r["CODIGO"])
                .Where(c => !string.IsNullOrEmpty(c))
                .ToList();
            Assert.Equal(3, codigosTodos.Count);
        }

        [Fact]
        public async Task RecordPurchase_PagadoDeContado_RegistraOrdenPagadaYPagoProveedorSinSaldoPendiente()
        {
            // Arrange
            var insumo = new Insumo("MED-CONT-01", "INYECTADORA 5ML", 10m, UnidadMedidaEnum.UNIDAD, 1m, false);
            var ordenesList = new List<OrdenCompraInventario>();
            var pagosList = new List<PagoProveedor>();
            var movimientosList = new List<MovimientoInsumo>();
            var stocksList = insumo.StocksPorSede.ToList();

            var mockOrdenesDbSet = ordenesList.BuildMockDbSet();
            mockOrdenesDbSet.Setup(d => d.Add(It.IsAny<OrdenCompraInventario>())).Callback<OrdenCompraInventario>(o => ordenesList.Add(o));

            var mockPagosDbSet = pagosList.BuildMockDbSet();
            mockPagosDbSet.Setup(d => d.Add(It.IsAny<PagoProveedor>())).Callback<PagoProveedor>(p => pagosList.Add(p));

            var mockMovsDbSet = movimientosList.BuildMockDbSet();
            mockMovsDbSet.Setup(d => d.Add(It.IsAny<MovimientoInsumo>())).Callback<MovimientoInsumo>(m => movimientosList.Add(m));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(stocksList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenesDbSet.Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(mockPagosDbSet.Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(mockMovsDbSet.Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var controller = new InventoryController(
                mockContext.Object,
                new Mock<IInventoryService>().Object,
                new Mock<IMediator>().Object,
                new Mock<ILogger<InventoryController>>().Object,
                mockUser.Object,
                new Mock<ICatalogLookupService>().Object);

            // Act: Compra gravada $100 + 16% IVA ($16) con retención 75% ($12) => Neto a pagar al proveedor = $104
            var result = await controller.RecordPurchase(new RecordPurchaseDto
            {
                NumeroFactura = "FAC-0099",
                ProveedorNombre = "DROGUERIA EXCELENCIA",
                TasaCambio = 400m,
                PorcentajeRetencionIva = 75m,
                PagadoDeContado = true,
                MetodoPago = "EFECTIVO USD ($)",
                ReferenciaPago = null, // Debe autogenerar CONTADO-FAC-0099
                Items = new List<PurchaseItemDto>
                {
                    new()
                    {
                        InsumoId = insumo.Id,
                        Cantidad = 100m,
                        PrecioCostoUSD = 1m,
                        SubtotalUSD = 100m,
                        AplicaIva = true,
                        PorcentajeIva = 16m
                    }
                }
            }, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(result);
            var orden = Assert.Single(ordenesList);
            Assert.Equal("Pagado", orden.Estado);
            Assert.Equal(104m, orden.MontoTotalUSD);
            Assert.Equal(104m, orden.TotalAbonadoUSD);
            Assert.Equal(0m, orden.SaldoPendienteUSD);

            var pago = Assert.Single(pagosList);
            Assert.Equal(orden.Id, pago.OrdenCompraId);
            Assert.Equal(104m, pago.MontoAbonadoUSD);
            Assert.Equal(400m, pago.TasaCambio);
            Assert.Equal("EFECTIVO USD ($)", pago.MetodoPago);
            Assert.Equal("CONTADO-FAC-0099", pago.Referencia);
        }

        [Fact]
        public async Task RecordPurchase_PorPagarCredito_MantieneEstadoPorPagarYSinPagos()
        {
            // Arrange
            var insumo = new Insumo("MED-CRED-01", "GASAS ESTERILES", 5m, UnidadMedidaEnum.UNIDAD, 2m, false);
            var ordenesList = new List<OrdenCompraInventario>();
            var pagosList = new List<PagoProveedor>();

            var mockOrdenesDbSet = ordenesList.BuildMockDbSet();
            mockOrdenesDbSet.Setup(d => d.Add(It.IsAny<OrdenCompraInventario>())).Callback<OrdenCompraInventario>(o => ordenesList.Add(o));

            var mockPagosDbSet = pagosList.BuildMockDbSet();
            mockPagosDbSet.Setup(d => d.Add(It.IsAny<PagoProveedor>())).Callback<PagoProveedor>(p => pagosList.Add(p));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo> { insumo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(insumo.StocksPorSede.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(mockOrdenesDbSet.Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(mockPagosDbSet.Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(new List<MovimientoInsumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Proveedores).Returns(new List<Proveedor>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var controller = new InventoryController(
                mockContext.Object,
                new Mock<IInventoryService>().Object,
                new Mock<IMediator>().Object,
                new Mock<ILogger<InventoryController>>().Object,
                mockUser.Object,
                new Mock<ICatalogLookupService>().Object);

            // Act
            var result = await controller.RecordPurchase(new RecordPurchaseDto
            {
                NumeroFactura = "FAC-CRED-01",
                ProveedorNombre = "DROGUERIA CREDITO",
                TasaCambio = 400m,
                PorcentajeRetencionIva = 0m,
                PagadoDeContado = false,
                Items = new List<PurchaseItemDto>
                {
                    new()
                    {
                        InsumoId = insumo.Id,
                        Cantidad = 10m,
                        PrecioCostoUSD = 2m,
                        SubtotalUSD = 20m,
                        AplicaIva = false,
                        PorcentajeIva = 0m
                    }
                }
            }, CancellationToken.None);

            // Assert
            Assert.IsType<OkObjectResult>(result);
            var orden = Assert.Single(ordenesList);
            Assert.Equal("PorPagar", orden.Estado);
            Assert.Equal(20m, orden.SaldoPendienteUSD);
            Assert.Empty(pagosList);
        }

        [Fact]
        public async Task AnularOrdenCompra_ConPagoDeContado_AnulaOrdenYPagoProveedorAsociado()
        {
            // Arrange
            var orden = new OrdenCompraInventario("FAC-ANUL-01", DateTime.UtcNow, 50m, tasaCambio: 400m);
            var pago = orden.RegistrarAbono(50m, 400m, "EFECTIVO USD ($)", "CONTADO-FAC-ANUL-01", Guid.NewGuid().ToString(), "Contado");
            Assert.Equal("Pagado", orden.Estado);
            Assert.False(pago.Anulado);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor> { pago }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.MovimientosInsumo).Returns(new List<MovimientoInsumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AuditLogs).Returns(new List<AuditLog>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());
            mockUser.Setup(u => u.UserName).Returns("admin");

            var handler = new AnularOrdenCompraCommandHandler(mockContext.Object, mockUser.Object);

            // Act
            var ok = await handler.Handle(new AnularOrdenCompraCommand
            {
                OrdenCompraId = orden.Id,
                Motivo = "Error de carga"
            }, CancellationToken.None);

            // Assert
            Assert.True(ok);
            Assert.True(orden.Anulada);
            Assert.Equal("Anulada", orden.Estado);
            Assert.True(pago.Anulado);
        }
    }
}
