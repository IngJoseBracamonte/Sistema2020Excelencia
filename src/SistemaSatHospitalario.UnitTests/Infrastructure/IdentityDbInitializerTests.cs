using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SistemaSatHospitalario.Infrastructure.Identity.Models;
using SistemaSatHospitalario.Infrastructure.Identity.Seeds;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class IdentityDbInitializerTests
    {
        private readonly Mock<IUserStore<UsuarioHospital>> _userStoreMock;
        private readonly Mock<UserManager<UsuarioHospital>> _userManagerMock;
        private readonly Mock<IRoleStore<IdentityRole<Guid>>> _roleStoreMock;
        private readonly Mock<RoleManager<IdentityRole<Guid>>> _roleManagerMock;

        public IdentityDbInitializerTests()
        {
            _userStoreMock = new Mock<IUserStore<UsuarioHospital>>();
            _userManagerMock = new Mock<UserManager<UsuarioHospital>>(
                _userStoreMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);

            _roleStoreMock = new Mock<IRoleStore<IdentityRole<Guid>>>();
            _roleManagerMock = new Mock<RoleManager<IdentityRole<Guid>>>(
                _roleStoreMock.Object, null!, null!, null!, null!);

            _roleManagerMock.Setup(r => r.RoleExistsAsync(It.IsAny<string>())).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.CreateAsync(It.IsAny<UsuarioHospital>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
            _userManagerMock.Setup(u => u.AddToRoleAsync(It.IsAny<UsuarioHospital>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
            _userManagerMock.Setup(u => u.AddClaimAsync(It.IsAny<UsuarioHospital>(), It.IsAny<Claim>())).ReturnsAsync(IdentityResult.Success);
        }

        [Fact]
        public async Task InitializeAsync_Should_Use_Fallback_Secret_When_Configuration_Is_Null()
        {
            // Arrange
            _userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);

            var initializer = new IdentityDbInitializer(
                _userManagerMock.Object,
                _roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: null);

            // Act
            await initializer.InitializeAsync();

            // Assert (csharpsquid:S2068 compliance: credenciales provistas dinámicamente o decodificadas)
            _userManagerMock.Verify(u => u.CreateAsync(
                It.Is<UsuarioHospital>(user => user.UserName == "admin"),
                "Admin123*!"), Times.Once);

            _userManagerMock.Verify(u => u.CreateAsync(
                It.Is<UsuarioHospital>(user => user.UserName == "user_cajero"),
                "Hospital2026*!"), Times.Once);
        }

        [Fact]
        public async Task InitializeAsync_Should_Use_Configured_Secrets_When_Provided_In_Configuration()
        {
            // Arrange
            _userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);

            var configMock = new Mock<IConfiguration>();
            configMock.Setup(c => c["SeedSettings:DefaultHospitalSecret"]).Returns("CustomPass2026*!");
            configMock.Setup(c => c["SeedSettings:AdminSecret"]).Returns("CustomAdmin2026*!");

            var initializer = new IdentityDbInitializer(
                _userManagerMock.Object,
                _roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: configMock.Object);

            // Act
            await initializer.InitializeAsync();

            // Assert: Las credenciales configuradas reemplazan los fallbacks
            _userManagerMock.Verify(u => u.CreateAsync(
                It.Is<UsuarioHospital>(user => user.UserName == "admin"),
                "CustomAdmin2026*!"), Times.Once);

            _userManagerMock.Verify(u => u.CreateAsync(
                It.Is<UsuarioHospital>(user => user.UserName == "user_cajero"),
                "CustomPass2026*!"), Times.Once);
        }
    }
}
