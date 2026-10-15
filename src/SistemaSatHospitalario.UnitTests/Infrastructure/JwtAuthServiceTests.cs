using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Moq;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Identity.Models;
using SistemaSatHospitalario.Infrastructure.Identity.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class JwtAuthServiceTests
    {
        private readonly Mock<IUserStore<UsuarioHospital>> _userStoreMock;
        private readonly Mock<UserManager<UsuarioHospital>> _userManagerMock;
        private readonly Mock<IRoleStore<IdentityRole<Guid>>> _roleStoreMock;
        private readonly Mock<RoleManager<IdentityRole<Guid>>> _roleManagerMock;

        public JwtAuthServiceTests()
        {
            _userStoreMock = new Mock<IUserStore<UsuarioHospital>>();
            _userManagerMock = new Mock<UserManager<UsuarioHospital>>(
                _userStoreMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);

            _roleStoreMock = new Mock<IRoleStore<IdentityRole<Guid>>>();
            _roleManagerMock = new Mock<RoleManager<IdentityRole<Guid>>>(
                _roleStoreMock.Object, null!, null!, null!, null!);
        }

        [Fact]
        public async Task AuthenticateAsync_ReturnsNull_WhenUserNotFound()
        {
            // Arrange
            _userManagerMock.Setup(u => u.FindByNameAsync("invalido")).ReturnsAsync((UsuarioHospital?)null);
            var inMemorySettings = new Dictionary<string, string?>
            {
                { "JwtConfig:Secret", "ThisIsAValidJwtSecretKeyWithEnoughEntropy2026!" }
            };
            IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();

            var service = new JwtAuthService(_userManagerMock.Object, _roleManagerMock.Object, config);

            // Act
            var result = await service.AuthenticateAsync("invalido", "pass", CancellationToken.None);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task AuthenticateAsync_ReturnsNull_WhenPasswordIsIncorrect()
        {
            // Arrange
            var user = new UsuarioHospital { Id = Guid.NewGuid(), UserName = "medico" };
            _userManagerMock.Setup(u => u.FindByNameAsync("medico")).ReturnsAsync(user);
            _userManagerMock.Setup(u => u.CheckPasswordAsync(user, "wrong-pass")).ReturnsAsync(false);

            var inMemorySettings = new Dictionary<string, string?>
            {
                { "JwtConfig:Secret", "ThisIsAValidJwtSecretKeyWithEnoughEntropy2026!" }
            };
            IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();

            var service = new JwtAuthService(_userManagerMock.Object, _roleManagerMock.Object, config);

            // Act
            var result = await service.AuthenticateAsync("medico", "wrong-pass", CancellationToken.None);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task AuthenticateAsync_ThrowsInvalidOperationException_WhenSecretIsMissing()
        {
            // Arrange
            var user = new UsuarioHospital { Id = Guid.NewGuid(), UserName = "cajero" };
            _userManagerMock.Setup(u => u.FindByNameAsync("cajero")).ReturnsAsync(user);
            _userManagerMock.Setup(u => u.CheckPasswordAsync(user, "valid-pass")).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.GetRolesAsync(user)).ReturnsAsync(new List<string>());
            _userManagerMock.Setup(u => u.GetClaimsAsync(user)).ReturnsAsync(new List<Claim>());

            // Configuration without Secret
            IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

            // Clear environment variable if set
            var prevEnv = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
            var prevEnv2 = Environment.GetEnvironmentVariable("JwtConfig__Secret");
            try
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", null);
                Environment.SetEnvironmentVariable("JwtConfig__Secret", null);

                var service = new JwtAuthService(_userManagerMock.Object, _roleManagerMock.Object, config);

                // Act & Assert
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    service.AuthenticateAsync("cajero", "valid-pass", CancellationToken.None));
            }
            finally
            {
                Environment.SetEnvironmentVariable("JWT_SECRET_KEY", prevEnv);
                Environment.SetEnvironmentVariable("JwtConfig__Secret", prevEnv2);
            }
        }

        [Fact]
        public async Task AuthenticateAsync_GeneratesToken_WhenValid()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var user = new UsuarioHospital
            {
                Id = userId,
                UserName = "admin",
                NombreReal = "Admin",
                ApellidoReal = "Hospitalario",
                Email = "admin@hospital.com",
                RequirePasswordReset = false
            };

            _userManagerMock.Setup(u => u.FindByNameAsync("admin")).ReturnsAsync(user);
            _userManagerMock.Setup(u => u.CheckPasswordAsync(user, "Secret123!")).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.GetRolesAsync(user)).ReturnsAsync(new List<string> { "Administrador" });
            _userManagerMock.Setup(u => u.GetClaimsAsync(user)).ReturnsAsync(new List<Claim>
            {
                new Claim(PermissionConstants.Type, "Facturacion.Anular")
            });

            var role = new IdentityRole<Guid>("Administrador");
            _roleManagerMock.Setup(r => r.FindByNameAsync("Administrador")).ReturnsAsync(role);
            _roleManagerMock.Setup(r => r.GetClaimsAsync(role)).ReturnsAsync(new List<Claim>
            {
                new Claim(PermissionConstants.Type, "Facturacion.Ver")
            });

            var inMemorySettings = new Dictionary<string, string?>
            {
                { "JwtConfig:Secret", "UnitTestingSecretKeyWithAtLeast256BitsLengthForHmacSha256!" },
                { "JwtConfig:Issuer", "SistemaSatHospitalarioAPI" },
                { "JwtConfig:Audience", "SistemaSatHospitalario_PWA" }
            };
            IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();

            var service = new JwtAuthService(_userManagerMock.Object, _roleManagerMock.Object, config);

            // Act
            var result = await service.AuthenticateAsync("admin", "Secret123!", CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(userId, result.UserId);
            Assert.Equal("admin", result.Username);
            Assert.Equal("Administrador", result.Role);
            Assert.Contains("Facturacion.Ver", result.Permissions);
            Assert.Contains("Facturacion.Anular", result.Permissions);

            var handler = new JwtSecurityTokenHandler();
            Assert.True(handler.CanReadToken(result.Token));
            var jwt = handler.ReadJwtToken(result.Token);
            Assert.Equal("SistemaSatHospitalarioAPI", jwt.Issuer);
            Assert.Contains("SistemaSatHospitalario_PWA", jwt.Audiences);
        }
    }
}
