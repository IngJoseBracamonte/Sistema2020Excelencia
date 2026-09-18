using System.Net;
using System.Net.Http.Json;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Application.Commands;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.DTOs;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class AuthAndRbacIntegrationTests : IntegrationTestBase
    {
        public AuthAndRbacIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task Login_WithValidCredentials_ReturnsSuccessAndJwtToken()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act: Verificar endpoint protegido con el token obtenido
            var response = await client.GetAsync("/api/Sede");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        [Fact]
        public async Task Login_WithInvalidCredentials_ReturnsUnauthorizedOrBadRequest()
        {
            // Arrange
            await EnsureDatabasesInitializedAsync();
            var client = Factory.CreateClient();
            var invalidLogin = new LoginCommand
            {
                Username = "usuario_inexistente_xyz",
                Password = "PasswordErroneo999!"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Auth/login", invalidLogin);

            // Assert
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task AccessProtectedEndpoint_WithoutToken_ReturnsUnauthorized()
        {
            // Arrange
            await EnsureDatabasesInitializedAsync();
            var client = Factory.CreateClient();

            // Act
            var response = await client.GetAsync("/api/Billing/cuentas-administrativas");

            // Assert
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task AccessSupervisorEndpoint_WithNonSupervisorRole_ReturnsForbidden()
        {
            // Arrange: Usuario con rol no administrativo ni supervisor (ej. Cajero o Asistente Particular)
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);

            // Act: Intentar acceder a endpoint exclusivo de Supervisor/Admin (api/Inventario/Reposicion/Historial)
            var response = await client.GetAsync("/api/Inventario/Reposicion/Historial");

            // Assert: Segregación de Funciones (SoD) estricta
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        [Fact]
        public async Task AccessSupervisorEndpoint_WithSupervisorRole_ReturnsOk()
        {
            // Arrange: Usuario con rol Supervisor
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Supervisor);

            // Act: Acceder a endpoint de supervisión de reposición
            var response = await client.GetAsync("/api/Inventario/Reposicion/Historial");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
