using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class CuentasPorPagarIntegrationTests : IntegrationTestBase
    {
        public CuentasPorPagarIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task GetOrdenesCompra_ShouldListPendingSupplierDebts()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var numFactura = $"FAC-{Guid.NewGuid():N}"[..12].ToUpper();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var proveedor = new Proveedor("DROGUERIA NACION TEST", "J-30111222-1", "02129998877", "Caracas");
                await db.Proveedores.AddAsync(proveedor);

                var orden = new OrdenCompraInventario(numFactura, DateTime.UtcNow, 1200.00m, proveedor.Id, "Compra de antibióticos");
                ordenId = orden.Id;
                await db.OrdenesCompraInventario.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/CuentasPorPagar/ordenes?busqueda={numFactura}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetOrdenes ({response.StatusCode}): {content}");
            var list = await response.Content.ReadFromJsonAsync<List<OrdenCompraInventarioDto>>();
            Assert.NotNull(list);
            Assert.Contains(list, o => o.Id == ordenId && o.NumeroFactura == numFactura && o.MontoTotalUSD == 1200.00m);
        }

        [Fact]
        public async Task RegistrarPagoProveedor_PartialPayment_ShouldReducePendingDebt()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var numFactura = $"FAC-PART-{Guid.NewGuid():N}"[..12].ToUpper();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var proveedor = new Proveedor("DROGUERIA SUR TEST", "J-40111222-2", "02128887766", "Valencia");
                await db.Proveedores.AddAsync(proveedor);

                var orden = new OrdenCompraInventario(numFactura, DateTime.UtcNow, 1000.00m, proveedor.Id, "Insumos descartables");
                ordenId = orden.Id;
                await db.OrdenesCompraInventario.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            var requestDto = new
            {
                OrdenCompraId = ordenId,
                MontoAbonadoUSD = 400.00m,
                TasaCambio = 50.00m,
                MetodoPago = "Transferencia Bancaria",
                Referencia = "REF-PROV-400",
                Observaciones = "Primer abono 40%"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/CuentasPorPagar/registrar-pago", requestDto);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en registrar-pago parcial ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCompraInventario
                    .Include(o => o.Pagos)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);

                Assert.NotNull(orden);
                Assert.Equal(400.00m, orden.TotalAbonadoUSD);
                Assert.Equal(600.00m, orden.SaldoPendienteUSD);
                Assert.Equal("PorPagar", orden.Estado);
            });
        }

        [Fact]
        public async Task RegistrarPagoProveedor_FullPayment_ShouldMarkOrderAsPagada()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var numFactura = $"FAC-FULL-{Guid.NewGuid():N}"[..12].ToUpper();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var proveedor = new Proveedor("FARMACEUTICA GLOBAL TEST", "J-50111222-3", "02127776655", "Maracay");
                await db.Proveedores.AddAsync(proveedor);

                var orden = new OrdenCompraInventario(numFactura, DateTime.UtcNow, 500.00m, proveedor.Id, "Reactivos de laboratorio");
                ordenId = orden.Id;
                await db.OrdenesCompraInventario.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            var requestDto = new
            {
                OrdenCompraId = ordenId,
                MontoAbonadoUSD = 500.00m,
                TasaCambio = 50.00m,
                MetodoPago = "Transferencia Bancaria",
                Referencia = "LIQUIDACION-100-PROV",
                Observaciones = "Pago total y liquidación de deuda"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/CuentasPorPagar/registrar-pago", requestDto);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en registrar-pago total ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCompraInventario
                    .Include(o => o.Pagos)
                    .FirstOrDefaultAsync(o => o.Id == ordenId);

                Assert.NotNull(orden);
                Assert.Equal(500.00m, orden.TotalAbonadoUSD);
                Assert.Equal(0.00m, orden.SaldoPendienteUSD);
                Assert.Equal("Pagado", orden.Estado);
            });
        }

        [Fact]
        public async Task GetHistorialPagosProveedor_ShouldReturnPaymentAuditTrail()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var refCode = $"HIST-{Guid.NewGuid():N}"[..10].ToUpper();

            await ExecuteDbContextAsync(async db =>
            {
                var proveedor = new Proveedor("DROGUERIA AUDITORIA TEST", "J-60111222-4", "02126665544", "Caracas");
                await db.Proveedores.AddAsync(proveedor);

                var orden = new OrdenCompraInventario($"FAC-AUD-{refCode}", DateTime.UtcNow, 300.00m, proveedor.Id, "Auditoria");
                orden.RegistrarAbono(300.00m, 50.00m, "Transferencia", refCode, "admin_user", "Liquidado");
                await db.OrdenesCompraInventario.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/CuentasPorPagar/historial-pagos?busqueda={refCode}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en Historial de Pagos ({response.StatusCode}): {content}");
            var list = await response.Content.ReadFromJsonAsync<List<PagoProveedorDto>>();
            Assert.NotNull(list);
            Assert.Contains(list, p => p.Referencia == refCode);
        }
    }
}
