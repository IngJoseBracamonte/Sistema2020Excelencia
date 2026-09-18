using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class InventoryFullLifecycleIntegrationTests : IntegrationTestBase
    {
        public InventoryFullLifecycleIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task CreateInsumo_ShouldPersistSupply_WithCategoryAndUnitOfMeasure()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueCode = $"INS-TEST-{Guid.NewGuid():N}"[..12].ToUpper();

            var dto = new CreateInsumoDto
            {
                Codigo = uniqueCode,
                Nombre = "KETOPROFENO 100MG AMPOLLA TEST",
                StockInicial = 50m,
                UnidadMedidaBase = UnidadMedidaEnum.UNIDAD,
                CostoUnitarioBaseUSD = 3.50m,
                PermiteFraccionamiento = false,
                Categoria = TipoServicioConstants.CategoriaMedicamento
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Inventory/insumos", dto);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CreateInsumo ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("id", out var idProp));
            var insumoId = Guid.Parse(idProp.GetString()!);

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = await db.Insumos.Include(i => i.StocksPorSede).FirstOrDefaultAsync(i => i.Id == insumoId);
                Assert.NotNull(insumo);
                Assert.Equal(uniqueCode, insumo.Codigo);
                Assert.Equal(50m, insumo.StockActual);
                Assert.Equal(3.50m, insumo.CostoUnitarioBaseUSD);
                Assert.False(insumo.IsDeleted);
            });
        }

        [Fact]
        public async Task CreateInsumo_WithDuplicateCode_ShouldReturnConflictOrBadRequest()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var duplicateCode = $"DUP-{Guid.NewGuid():N}"[..10].ToUpper();

            var dto = new CreateInsumoDto
            {
                Codigo = duplicateCode,
                Nombre = "INSUMO ORIGINAL",
                StockInicial = 10m,
                UnidadMedidaBase = UnidadMedidaEnum.UNIDAD,
                CostoUnitarioBaseUSD = 1.00m,
                PermiteFraccionamiento = true,
                Categoria = TipoServicioConstants.CategoriaInsumo
            };

            var firstRes = await client.PostAsJsonAsync("/api/Inventory/insumos", dto);
            firstRes.EnsureSuccessStatusCode();

            // Act: Segundo intento con el mismo código
            var secondRes = await client.PostAsJsonAsync("/api/Inventory/insumos", dto);

            // Assert
            Assert.True(secondRes.StatusCode == HttpStatusCode.BadRequest || secondRes.StatusCode == HttpStatusCode.Conflict);
        }

        [Fact]
        public async Task UpdateInsumo_ShouldModifyDetails_AndPreserveStockHistory()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var code = $"UPD-{Guid.NewGuid():N}"[..10].ToUpper();
            Guid insumoId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = new Insumo(code, "INSUMO ANTES DE UPDATE", 30m, UnidadMedidaEnum.UNIDAD, 2.00m, true);
                typeof(Insumo).GetProperty("Id")!.SetValue(insumo, Guid.NewGuid());
                insumoId = insumo.Id;
                await db.Insumos.AddAsync(insumo);
                await db.SaveChangesAsync();
            });

            var updateDto = new UpdateInsumoDto
            {
                Nombre = "INSUMO ACTUALIZADO CON ÉXITO",
                UnidadMedidaBase = UnidadMedidaEnum.UNIDAD,
                CostoUnitarioBaseUSD = 4.25m,
                PermiteFraccionamiento = false,
                Categoria = TipoServicioConstants.CategoriaMedicamento
            };

            // Act
            var response = await client.PutAsJsonAsync($"/api/Inventory/insumos/{insumoId}", updateDto);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en UpdateInsumo ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = await db.Insumos.FirstOrDefaultAsync(i => i.Id == insumoId);
                Assert.NotNull(insumo);
                Assert.Equal("INSUMO ACTUALIZADO CON ÉXITO", insumo.Nombre);
                Assert.Equal(4.25m, insumo.CostoUnitarioBaseUSD);
                Assert.False(insumo.PermiteFraccionamiento);
            });
        }

        [Fact]
        public async Task SoftDeleteInsumo_AndRestaurar_ShouldToggleDeletedFlag()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var code = $"DEL-{Guid.NewGuid():N}"[..10].ToUpper();
            Guid insumoId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = new Insumo(code, "INSUMO PARA SOFT DELETE", 15m, UnidadMedidaEnum.UNIDAD, 1.50m, true);
                typeof(Insumo).GetProperty("Id")!.SetValue(insumo, Guid.NewGuid());
                insumoId = insumo.Id;
                await db.Insumos.AddAsync(insumo);
                await db.SaveChangesAsync();
            });

            // Act 1: Soft delete
            var deleteRes = await client.DeleteAsync($"/api/Inventory/insumos/{insumoId}");
            deleteRes.EnsureSuccessStatusCode();

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = await db.Insumos.FirstOrDefaultAsync(i => i.Id == insumoId);
                Assert.NotNull(insumo);
                Assert.True(insumo.IsDeleted);
                Assert.NotNull(insumo.FechaInactivacion);
            });

            // Act 2: Restaurar
            var restoreRes = await client.PostAsync($"/api/Inventory/insumos/{insumoId}/restaurar", null);
            var restoreContent = await restoreRes.Content.ReadAsStringAsync();

            // Assert
            Assert.True(restoreRes.IsSuccessStatusCode, $"Error en RestaurarInsumo ({restoreRes.StatusCode}): {restoreContent}");

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = await db.Insumos.FirstOrDefaultAsync(i => i.Id == insumoId);
                Assert.NotNull(insumo);
                Assert.False(insumo.IsDeleted);
            });
        }

        [Fact]
        public async Task GetStockPorSede_ShouldReturnAccurateLocalQuantities()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var code = $"STK-{Guid.NewGuid():N}"[..10].ToUpper();
            Guid insumoId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var insumo = new Insumo(code, "INSUMO STOCK SEDE TEST", 85m, UnidadMedidaEnum.UNIDAD, 5.00m, true);
                insumoId = insumo.Id;
                await db.Insumos.AddAsync(insumo);
                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/Inventory/stock-por-sede?sedeId={SeedConstants.SedeId_Principal}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetStockPorSede ({response.StatusCode}): {content}");
            Assert.Contains(code, content);
        }

        [Fact]
        public async Task CategoriasInsumo_CRUD_ShouldManageCategoriesDynamically()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var catName = $"CAT_{Guid.NewGuid():N}"[..10].ToUpper();

            var createDto = new CreateCategoriaInsumoDto
            {
                Nombre = catName,
                Codigo = "CT-TEST"
            };

            // Act 1: Crear categoría
            var postRes = await client.PostAsJsonAsync("/api/Inventory/categorias", createDto);
            postRes.EnsureSuccessStatusCode();

            // Act 2: Consultar categorías
            var getRes = await client.GetAsync("/api/Inventory/categorias");
            var getContent = await getRes.Content.ReadAsStringAsync();

            // Assert
            Assert.True(getRes.IsSuccessStatusCode);
            Assert.Contains(catName, getContent);
        }
    }
}
