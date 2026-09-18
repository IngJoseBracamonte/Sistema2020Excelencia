using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class CatalogAndPricingIntegrationTests : IntegrationTestBase
    {
        public CatalogAndPricingIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task GetUnifiedCatalog_ShouldReturnClinicalServicesAndSupplies()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var serviceCode = $"UNIF-{Guid.NewGuid():N}"[..10].ToUpper();

            await ExecuteDbContextAsync(async db =>
            {
                var servicio = new ServicioClinico(serviceCode, "PERFIL TIROIDEO COMPLETO", 45.00m, "LABORATORIO");
                servicio.Activo = true;
                await db.ServiciosClinicos.AddAsync(servicio);
                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync("/api/Catalog/unified");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetUnifiedCatalog ({response.StatusCode}): {content}");
            var items = await response.Content.ReadFromJsonAsync<List<CatalogItemDto>>();
            Assert.NotNull(items);
            Assert.Contains(items, i => i.Codigo == serviceCode && i.PrecioUsd == 45.00m);
        }

        [Fact]
        public async Task CreateCatalogItem_ShouldPersistServiceInMasterCatalog()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueCode = $"CAT-NEW-{Guid.NewGuid():N}"[..12].ToUpper();

            var command = new CreateCatalogItemCommand
            {
                Codigo = uniqueCode,
                Descripcion = "RESONANCIA MAGNETICA CEREBRAL",
                PrecioUsd = 220.00m,
                Tipo = "IMAGENOLOGIA",
                Activo = true,
                HonorarioBase = 50.00m,
                RequiereInventario = false
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Catalog", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CreateCatalogItem ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(Guid.TryParse(json.GetString(), out var newServiceId));

            await ExecuteDbContextAsync(async db =>
            {
                var s = await db.ServiciosClinicos.FirstOrDefaultAsync(x => x.Id == newServiceId);
                Assert.NotNull(s);
                Assert.Equal(uniqueCode, s.Codigo);
                Assert.Equal(220.00m, s.PrecioBase);
                Assert.Equal(50.00m, s.HonorarioBase);
                Assert.True(s.Activo);
            });
        }

        [Fact]
        public async Task GetPaymentMethods_ShouldReturnActivePaymentGateways()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act
            var response = await client.GetAsync("/api/Catalog/payment-methods");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetPaymentMethods ({response.StatusCode}): {content}");
            var methods = await response.Content.ReadFromJsonAsync<List<PaymentMethodDto>>();
            Assert.NotNull(methods);
            Assert.NotEmpty(methods);
            Assert.Contains(methods, m => m.Nombre.Contains("Efectivo") || m.Nombre.Contains("Zelle") || m.Nombre.Contains("Transferencia"));
        }

        [Fact]
        public async Task CreatePaymentMethod_AndToggleState_ShouldManagePaymentCatalog()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueVal = $"BINANCE_PAY_{Guid.NewGuid():N}"[..16].ToUpper();

            var command = new CreatePaymentMethodCommand
            {
                Nombre = "Binance Pay USDT",
                Valor = uniqueVal,
                GrupoMoneda = 1, // USD
                EsVuelto = false,
                Orden = 10
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Catalog/payment-method", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CreatePaymentMethod ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(Guid.TryParse(json.GetString(), out var methodId));

            await ExecuteDbContextAsync(async db =>
            {
                var metodo = await db.CatalogoMetodosPago.FirstOrDefaultAsync(m => m.Id == methodId);
                Assert.NotNull(metodo);
                Assert.Equal(uniqueVal, metodo.Valor);
                Assert.Equal("Binance Pay USDT", metodo.Nombre);
                Assert.True(metodo.Activo);
            });
        }
    }
}
