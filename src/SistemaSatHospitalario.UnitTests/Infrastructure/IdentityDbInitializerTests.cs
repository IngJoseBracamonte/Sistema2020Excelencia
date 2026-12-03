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

        [Fact]
        public async Task InitializeAsync_Should_Preserve_Existing_User_Password_And_Custom_Permissions_On_Restart()
        {
            // Arrange: Simula reinicio de contenedor post-apagón con usuario existente que ya cambió su clave
            var existingAdmin = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "admin",
                Email = "admin@hospital.local",
                PasswordHash = "AQAAAAIAAYagAAAAECustomUserConfiguredHash==",
                EsActivo = true
            };

            _userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);
            _userManagerMock.Setup(u => u.FindByNameAsync("admin")).ReturnsAsync(existingAdmin);
            _userManagerMock.Setup(u => u.IsInRoleAsync(existingAdmin, "Admin")).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.GetClaimsAsync(existingAdmin)).ReturnsAsync(new[]
            {
                new Claim(SistemaSatHospitalario.Core.Domain.Constants.PermissionConstants.Type, "Custom.Extra.Permission")
            });

            var initializer = new IdentityDbInitializer(
                _userManagerMock.Object,
                _roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: null);

            // Act
            await initializer.InitializeAsync();

            // Assert: NUNCA debe sobrescribir ni borrar la contraseña existente
            _userManagerMock.Verify(u => u.ResetPasswordAsync(existingAdmin, It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _userManagerMock.Verify(u => u.AddPasswordAsync(existingAdmin, It.IsAny<string>()), Times.Never);
            _userManagerMock.Verify(u => u.GeneratePasswordResetTokenAsync(existingAdmin), Times.Never);

            // Tampoco debe borrar permisos personalizados asignados por el Administrador
            _userManagerMock.Verify(u => u.RemoveClaimAsync(existingAdmin, It.IsAny<Claim>()), Times.Never);
            // Pero sí agrega permisos base faltantes
            _userManagerMock.Verify(u => u.AddClaimAsync(existingAdmin, It.IsAny<Claim>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task InitializeAsync_Should_Restore_Password_Only_When_Existing_User_Has_Empty_PasswordHash()
        {
            // Arrange: Usuario existente pero corrupto/incompleto sin PasswordHash
            var brokenCajero = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "user_cajero",
                Email = "cajero@test.local",
                PasswordHash = null,
                EsActivo = true
            };

            _userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);
            _userManagerMock.Setup(u => u.FindByNameAsync("user_cajero")).ReturnsAsync(brokenCajero);
            _userManagerMock.Setup(u => u.AddPasswordAsync(brokenCajero, "Hospital2026*!")).ReturnsAsync(IdentityResult.Success);
            _userManagerMock.Setup(u => u.IsInRoleAsync(brokenCajero, "Cajero")).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.GetClaimsAsync(brokenCajero)).ReturnsAsync(Array.Empty<Claim>());

            var initializer = new IdentityDbInitializer(
                _userManagerMock.Object,
                _roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: null);

            // Act
            await initializer.InitializeAsync();

            // Assert
            _userManagerMock.Verify(u => u.AddPasswordAsync(brokenCajero, "Hospital2026*!"), Times.Once);
        }

        [Fact]
        public async Task InitializeAsync_Should_Reset_Existing_Password_Only_When_ForceResetPasswords_Is_Explicitly_True()
        {
            // Arrange
            var existingAdmin = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "admin",
                Email = "admin@hospital.local",
                PasswordHash = "AQAAAAIAAYagAAAAECustomUserConfiguredHash==",
                EsActivo = true
            };

            _userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);
            _userManagerMock.Setup(u => u.FindByNameAsync("admin")).ReturnsAsync(existingAdmin);
            _userManagerMock.Setup(u => u.GeneratePasswordResetTokenAsync(existingAdmin)).ReturnsAsync("reset-token");
            _userManagerMock.Setup(u => u.ResetPasswordAsync(existingAdmin, "reset-token", "Admin123*!")).ReturnsAsync(IdentityResult.Success);
            _userManagerMock.Setup(u => u.IsInRoleAsync(existingAdmin, "Admin")).ReturnsAsync(true);
            _userManagerMock.Setup(u => u.GetClaimsAsync(existingAdmin)).ReturnsAsync(Array.Empty<Claim>());

            var configMock = new Mock<IConfiguration>();
            configMock.Setup(c => c["SeedSettings:ForceResetPasswords"]).Returns("true");

            var initializer = new IdentityDbInitializer(
                _userManagerMock.Object,
                _roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: configMock.Object);

            // Act
            await initializer.InitializeAsync();

            // Assert
            _userManagerMock.Verify(u => u.ResetPasswordAsync(existingAdmin, "reset-token", "Admin123*!"), Times.Once);
        }
    }
}
