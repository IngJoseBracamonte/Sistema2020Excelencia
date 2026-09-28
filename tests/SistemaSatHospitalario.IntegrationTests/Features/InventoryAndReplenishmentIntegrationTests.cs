using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class InventoryAndReplenishmentIntegrationTests : IntegrationTestBase
    {
        public InventoryAndReplenishmentIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task CrearPedidoInterSede_FromSubSede_EnforcesPrincipalSedeAsProviderAndGeneratesCorrelative()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var insumoId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = new Insumo("INS-REP-01", "AMOXICILINA 500MG CAPSULAS", 0, UnidadMedidaEnum.UNIDAD, 0.80m, false);
                typeof(Insumo).GetProperty("Id")!.SetValue(insumo, insumoId);
                await db.Insumos.AddAsync(insumo);
                await db.SaveChangesAsync();
            });

            var pedidoDto = new CreatePedidoInterSedeDto
            {
                SedeSolicitanteId = SeedConstants.SedeId_Emergencia,
                // Intento deliberado de solicitar a otra sede distinta a la principal
                SedeProveedoraId = SeedConstants.SedeId_Hospitalizacion,
                Observaciones = "Reposición de stock crítico para Emergencias",
                Lineas = new List<PedidoInterSedeLineaDto>
                {
                    new() { InsumoId = insumoId, CantidadSolicitada = 50m }
                }
            };

            // Act: Crear pedido inter-sede
            var response = await client.PostAsJsonAsync("/api/PedidoInterSede", pedidoDto);

            // Assert
            var content = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"Error en PedidoInterSede ({response.StatusCode}): {content}");
            var pedidoId = await response.Content.ReadFromJsonAsync<Guid>();
            Assert.NotEqual(Guid.Empty, pedidoId);

            // Verificación de Invariantes en Base de Datos
            await ExecuteDbContextAsync(async db =>
            {
                var pedido = await db.PedidosInterSede
                    .Include(p => p.Detalles)
                    .FirstOrDefaultAsync(p => p.Id == pedidoId);

                Assert.NotNull(pedido);
                // Regla 1: Unidireccionalidad forzada hacia Almacén Central
                Assert.Equal(SeedConstants.SedeId_Principal, pedido.SedeProveedoraId);
                Assert.Equal(SeedConstants.SedeId_Emergencia, pedido.SedeSolicitanteId);
                // Correlativo atómico formato PED-YYYY-XXXX
                Assert.StartsWith($"PED-{DateTime.UtcNow.Year}", pedido.Correlativo);
                Assert.Equal(EstadoPedidoInterSedeConstants.Solicitado, pedido.Estado);
                Assert.Single(pedido.Detalles);
                Assert.Equal(50m, pedido.Detalles.First().CantidadSolicitada);
            });
        }

        [Fact]
        public async Task RecordPurchase_WithProviderDetails_CreatesStockAndAccountPayableInDatabase()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var insumoId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = new Insumo("INS-BUY-01", "CEFTRIAXONA 1G POLVO LIOFILIZADO", 0, UnidadMedidaEnum.UNIDAD, 3.50m, false);
                typeof(Insumo).GetProperty("Id")!.SetValue(insumo, insumoId);
                await db.Insumos.AddAsync(insumo);
                await db.SaveChangesAsync();
            });

            var purchasePayload = new
            {
                proveedorNombre = "DROGUERÍA NENA C.A.",
                numeroFactura = $"FAC-TEST-{Guid.NewGuid().ToString("N")[..6]}",
                tasaCambio = 50.00m,
                items = new[]
                {
                    new
                    {
                        insumoId = insumoId,
                        cantidad = 200m,
                        precioCostoUSD = 3.00m,
                        aplicaIva = false
                    }
                }
            };

            // Act: HTTP POST /api/Inventory/compras
            var response = await client.PostAsJsonAsync("/api/Inventory/compras", purchasePayload);

            // Assert
            var content = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"Error en RecordPurchase ({response.StatusCode}): {content}");

            // Verificación en BD
            await ExecuteDbContextAsync(async db =>
            {
                // 1. Stock actualizado en Almacén Principal (SedeId_Principal)
                var stock = await db.StocksSedes
                    .FirstOrDefaultAsync(s => s.InsumoId == insumoId && s.SedeId == SeedConstants.SedeId_Principal);
                Assert.NotNull(stock);
                Assert.Equal(200m, stock.StockActual);

                // 2. Cuenta por pagar generada
                var orden = await db.OrdenesCompraInventario
                    .FirstOrDefaultAsync(o => o.NumeroFactura == purchasePayload.numeroFactura);
                Assert.NotNull(orden);
                Assert.Equal(600.00m, orden.MontoTotalUSD);
                Assert.Equal(600.00m, orden.SaldoPendienteUSD);
                Assert.Equal(50.00m, orden.TasaCambio);
                Assert.Equal(30000.00m, orden.MontoTotalBs);
                Assert.Equal(30000.00m, orden.SaldoPendienteBs);
                Assert.Contains("50.00", orden.Observaciones);
                Assert.Equal("PorPagar", orden.Estado);
            });
        }

        [Fact]
        public async Task RegistrarPago_ToAccountPayable_UpdatesSaldoAndCreatesPaymentRecord()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var orden = new OrdenCompraInventario(
                    $"FAC-PAY-{Guid.NewGuid().ToString("N")[..6]}",
                    DateTime.UtcNow,
                    1000.00m,
                    null,
                    "Orden de prueba para amortización de pago"
                );
                await db.OrdenesCompraInventario.AddAsync(orden);
                await db.SaveChangesAsync();
                ordenId = orden.Id;
            });

            var pagoPayload = new
            {
                ordenCompraId = ordenId,
                montoAbonadoUSD = 400.00m,
                tasaCambio = 50.00m,
                metodoPago = "Transferencia",
                referencia = "REF-TRANSFER-778899",
                observaciones = "Abono del 40% a cuenta por pagar"
            };

            // Act: HTTP POST /api/CuentasPorPagar/registrar-pago
            var response = await client.PostAsJsonAsync("/api/CuentasPorPagar/registrar-pago", pagoPayload);

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            // Verificación en BD
            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCompraInventario
                    .Include(o => o.Pagos)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);

                Assert.NotNull(orden);
                Assert.Equal(400.00m, orden.TotalAbonadoUSD);
                Assert.Equal(600.00m, orden.SaldoPendienteUSD);
                Assert.Equal("PorPagar", orden.Estado);
                Assert.Single(orden.Pagos);

                var pago = orden.Pagos.First();
                Assert.Equal(400.00m, pago.MontoAbonadoUSD);
                Assert.Equal(20000.00m, pago.MontoAbonadoBs);
                Assert.Equal("REF-TRANSFER-778899", pago.Referencia);
            });
        }
    }
}
