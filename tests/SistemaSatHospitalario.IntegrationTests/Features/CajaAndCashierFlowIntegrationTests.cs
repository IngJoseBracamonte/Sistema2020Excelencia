using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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
    public class CajaAndCashierFlowIntegrationTests : IntegrationTestBase
    {
        public CajaAndCashierFlowIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task AbrirCaja_ShouldOpenCashRegister_ForAuthorizedAdmin()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var command = new AbrirCajaCommand
            {
                MontoInicialDivisa = 100.00m,
                MontoInicialBs = 5000.00m,
                UsuarioId = "admin_user",
                NombreUsuario = "Admin"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Caja/Abrir", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en AbrirCaja ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("cajaId", out var cajaIdProp));
            var cajaId = Guid.Parse(cajaIdProp.GetString()!);

            await ExecuteDbContextAsync(async db =>
            {
                var caja = await db.CajasDiarias.FirstOrDefaultAsync(c => c.Id == cajaId);
                Assert.NotNull(caja);
                Assert.Equal(100.00m, caja.MontoInicialDivisa);
                Assert.Equal(5000.00m, caja.MontoInicialBs);
                Assert.True(caja.EstaAbierta);
            });
        }

        [Fact]
        public async Task AbrirCaja_ByUnauthorizedRole_ShouldReturnForbidden()
        {
            // Arrange: Asistente Hospitalario no tiene permiso para abrir caja manualmente (Admin only)
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.AsistenteHospitalario);
            var command = new AbrirCajaCommand
            {
                MontoInicialDivisa = 50.00m,
                MontoInicialBs = 2500.00m
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Caja/Abrir", command);

            // Assert
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task CerrarCaja_ShouldCalculateDifferences_AndCloseSession()
        {
            // Arrange
            var adminClient = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var username = $"cajero_test_{Guid.NewGuid():N}";
            var cajeroClient = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador, username);

            // 1. Abrimos la caja para este usuario
            var abrirCmd = new AbrirCajaCommand
            {
                MontoInicialDivisa = 100.00m,
                MontoInicialBs = 0m,
                UsuarioId = username,
                NombreUsuario = username
            };
            var openRes = await cajeroClient.PostAsJsonAsync("/api/Caja/Abrir", abrirCmd);
            openRes.EnsureSuccessStatusCode();

            // 2. Declaramos el cierre con 100 USD en Efectivo
            var declaracion = new List<MetodoDeclaradoDto>
            {
                new MetodoDeclaradoDto
                {
                    MetodoPago = "Efectivo USD",
                    MontoIngreso = 100.00m,
                    MontoVueltos = 0m
                }
            };

            // Act: Invocación de cierre de caja
            var closeRes = await cajeroClient.PostAsJsonAsync("/api/Caja/Cerrar", declaracion);
            var closeContent = await closeRes.Content.ReadAsStringAsync();

            // Assert
            Assert.True(closeRes.IsSuccessStatusCode, $"Error en CerrarCaja ({closeRes.StatusCode}): {closeContent}");
            var closeResult = await closeRes.Content.ReadFromJsonAsync<CerrarCajaResult>();
            Assert.NotNull(closeResult);
            Assert.Equal(100.00m, closeResult.TotalIngresosUSD);

            await ExecuteDbContextAsync(async db =>
            {
                var cajaCerrada = await db.CajasDiarias.FirstOrDefaultAsync(c => c.Id == closeResult.CajaId);
                Assert.NotNull(cajaCerrada);
                Assert.False(cajaCerrada.EstaAbierta);
                Assert.NotNull(cajaCerrada.FechaCierre);
            });
        }

        [Fact]
        public async Task ConsolidarCajas_ShouldConsolidateAllDailySessions()
        {
            // Arrange
            var adminClient = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act
            var response = await adminClient.PostAsync("/api/Caja/Consolidar", null);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en ConsolidarCajas ({response.StatusCode}): {content}");
        }

        [Fact]
        public async Task ObtenerHistorialCajas_ShouldReturnClosedRegisters_WithAuditInfo()
        {
            // Arrange
            var adminClient = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act
            var response = await adminClient.GetAsync("/api/Caja/Historial");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en Historial de Cajas ({response.StatusCode}): {content}");
            var summary = await response.Content.ReadFromJsonAsync<CajaSummaryDto>();
            Assert.NotNull(summary);
            Assert.NotNull(summary.Cierres);
        }
    }
}
