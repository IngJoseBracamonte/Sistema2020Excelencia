using System;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using SistemaSatHospitalario.WebAPI.DTOs.Pabellon;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class PabellonCohesiveControllersTests : IntegrationTestBase
    {
        public PabellonCohesiveControllersTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task PabellonOrdenesController_GetEndpoints_ReturnSuccess()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act & Assert
            var ordenesResponse = await client.GetAsync("/api/Pabellon/Ordenes");
            Assert.Equal(HttpStatusCode.OK, ordenesResponse.StatusCode);

            var calendarioResponse = await client.GetAsync("/api/Pabellon/Calendario");
            Assert.Equal(HttpStatusCode.OK, calendarioResponse.StatusCode);

            var pacientesResponse = await client.GetAsync("/api/Pabellon/Pacientes");
            Assert.Equal(HttpStatusCode.OK, pacientesResponse.StatusCode);
        }

        [Fact]
        public async Task PabellonRequisitosController_CatalogoEndpoints_WorkProperly()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act: Listar catálogo
            var getRes = await client.GetAsync("/api/Pabellon/RequisitosCatalogo");
            Assert.Equal(HttpStatusCode.OK, getRes.StatusCode);

            // Act: Crear requisito en catálogo
            var postRes = await client.PostAsJsonAsync("/api/Pabellon/RequisitosCatalogo", new CreateRequisitoCirugiaCommand
            {
                Nombre = "Evaluación Cardiovascular Cohesiva " + Guid.NewGuid().ToString().Substring(0, 6),
                Descripcion = "Requisito creado para prueba de controlador cohesivo",
                EsActivo = true
            });

            // Assert
            Assert.Equal(HttpStatusCode.OK, postRes.StatusCode);
            var json = await postRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("id", out var idProp));
            Assert.NotEqual(Guid.Empty, Guid.Parse(idProp.GetString()!));
        }

        [Fact]
        public async Task PabellonInsumosController_DevolucionMasiva_NonExistentSurgery_ReturnsBadRequestViaGlobalHandler()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var dummyPayload = new ProcesarDevolucionCirugiaMasivaCommand
            {
                OrdenCirugiaId = Guid.NewGuid(),
                Items = new System.Collections.Generic.List<DevolucionInsumoItem>()
            };

            // Act: Invocación a endpoint de insumos
            var response = await client.PostAsJsonAsync("/api/Pabellon/DevolucionMasiva", dummyPayload);

            // Assert: Debe retornar 400 Bad Request formateado con { message }
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("message", out var msgProp));
            Assert.False(string.IsNullOrWhiteSpace(msgProp.GetString()));
        }

        [Fact]
        public async Task PabellonFinanzasController_ActualizarHonorarios_NonExistentSurgery_ReturnsSuccessFalse()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var payload = new ActualizarHonorariosYPreciosCommand
            {
                OrdenCirugiaId = Guid.NewGuid(),
                PrecioBaseUsd = 100m,
                PrecioDerechoSalaUsd = 50m
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Pabellon/ActualizarHonorariosYPrecios", payload);

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("success", out var successProp));
            Assert.False(successProp.GetBoolean());
        }

        [Fact]
        public async Task PabellonTrasladosController_TrasladarPaciente_NonExistentSurgery_ReturnsBadRequestViaGlobalHandler()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var payload = new TrasladarPacienteCirugiaRequest
            {
                SedeDestinoId = SeedConstants.SedeId_Principal,
                AreaClinicaCamaId = Guid.NewGuid(),
                Observacion = "Prueba de traslado controller cohesivo"
            };

            // Act
            var response = await client.PostAsJsonAsync($"/api/Pabellon/Ordenes/{Guid.NewGuid()}/Traslado", payload);

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("message", out _));
        }
    }
}
