using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Identity.Contexts;
using SistemaSatHospitalario.Infrastructure.Identity.Models;
using SistemaSatHospitalario.Infrastructure.Identity.Seeds;
using SistemaSatHospitalario.Infrastructure.Identity.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class IdentityPasswordPersistenceAfterRestartTests
    {
        private static (Mock<UserManager<UsuarioHospital>> UserManagerMock, Mock<RoleManager<IdentityRole<Guid>>> RoleManagerMock) CreateIdentityMocks(
            IEnumerable<IPasswordValidator<UsuarioHospital>>? passwordValidators = null)
        {
            var userStoreMock = new Mock<IUserStore<UsuarioHospital>>();
            var userManagerMock = new Mock<UserManager<UsuarioHospital>>(
                userStoreMock.Object,
                null!,
                null!,
                null!,
                passwordValidators ?? Array.Empty<IPasswordValidator<UsuarioHospital>>(),
                null!,
                null!,
                null!,
                null!);

            var roleStoreMock = new Mock<IRoleStore<IdentityRole<Guid>>>();
            var roleManagerMock = new Mock<RoleManager<IdentityRole<Guid>>>(
                roleStoreMock.Object,
                null!,
                null!,
                null!,
                null!);

            roleManagerMock.Setup(r => r.RoleExistsAsync(It.IsAny<string>())).ReturnsAsync(true);
            userManagerMock.Setup(u => u.CreateAsync(It.IsAny<UsuarioHospital>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
            userManagerMock.Setup(u => u.AddToRoleAsync(It.IsAny<UsuarioHospital>(), It.IsAny<string>())).ReturnsAsync(IdentityResult.Success);
            userManagerMock.Setup(u => u.AddClaimAsync(It.IsAny<UsuarioHospital>(), It.IsAny<Claim>())).ReturnsAsync(IdentityResult.Success);

            return (userManagerMock, roleManagerMock);
        }

        [Fact]
        public async Task IdentityDbInitializer_Preserves_Configured_Passwords_And_Custom_Permissions_After_Restart()
        {
            var (userManagerMock, roleManagerMock) = CreateIdentityMocks();

            var existingAdmin = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "admin",
                Email = "admin@hospital.local",
                PasswordHash = "AQAAAAIAAYagAAAAECustomHospitalHashSurvivesReboot==",
                EsActivo = true
            };

            var existingCajero = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "user_cajero",
                Email = "cajero@test.local",
                PasswordHash = "AQAAAAIAAYagAAAAECustomCajeroHashSurvivesReboot==",
                EsActivo = true
            };

            userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);
            userManagerMock.Setup(u => u.FindByNameAsync("admin")).ReturnsAsync(existingAdmin);
            userManagerMock.Setup(u => u.FindByNameAsync("user_cajero")).ReturnsAsync(existingCajero);
            userManagerMock.Setup(u => u.IsInRoleAsync(existingAdmin, "Admin")).ReturnsAsync(true);
            userManagerMock.Setup(u => u.IsInRoleAsync(existingCajero, "Cajero")).ReturnsAsync(true);
            userManagerMock.Setup(u => u.GetClaimsAsync(existingAdmin)).ReturnsAsync(new[]
            {
                new Claim(PermissionConstants.Type, "Custom.Admin.Granted.Permission")
            });
            userManagerMock.Setup(u => u.GetClaimsAsync(existingCajero)).ReturnsAsync(Array.Empty<Claim>());

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["SeedSettings:ForceResetPasswords"] = "false"
                })
                .Build();

            var initializer = new IdentityDbInitializer(
                userManagerMock.Object,
                roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                config);

            await initializer.InitializeAsync();

            userManagerMock.Verify(u => u.ResetPasswordAsync(existingAdmin, It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            userManagerMock.Verify(u => u.AddPasswordAsync(existingAdmin, It.IsAny<string>()), Times.Never);
            userManagerMock.Verify(u => u.ResetPasswordAsync(existingCajero, It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            userManagerMock.Verify(u => u.AddPasswordAsync(existingCajero, It.IsAny<string>()), Times.Never);
            userManagerMock.Verify(u => u.RemoveClaimAsync(existingAdmin, It.IsAny<Claim>()), Times.Never);
            userManagerMock.Verify(u => u.AddClaimAsync(existingAdmin, It.IsAny<Claim>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task IdentityDbInitializer_Restores_Seed_Password_When_Existing_User_Has_Null_PasswordHash()
        {
            var (userManagerMock, roleManagerMock) = CreateIdentityMocks();

            var userWithoutHash = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "user_supervisor",
                Email = "supervisor@test.local",
                PasswordHash = null,
                EsActivo = true
            };

            userManagerMock.Setup(u => u.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((UsuarioHospital?)null);
            userManagerMock.Setup(u => u.FindByNameAsync("user_supervisor")).ReturnsAsync(userWithoutHash);
            userManagerMock.Setup(u => u.AddPasswordAsync(userWithoutHash, "Hospital2026*!")).ReturnsAsync(IdentityResult.Success);
            userManagerMock.Setup(u => u.IsInRoleAsync(userWithoutHash, "Supervisor")).ReturnsAsync(true);
            userManagerMock.Setup(u => u.GetClaimsAsync(userWithoutHash)).ReturnsAsync(Array.Empty<Claim>());

            var initializer = new IdentityDbInitializer(
                userManagerMock.Object,
                roleManagerMock.Object,
                NullLogger<IdentityDbInitializer>.Instance,
                configuration: null);

            await initializer.InitializeAsync();

            userManagerMock.Verify(u => u.AddPasswordAsync(userWithoutHash, "Hospital2026*!"), Times.Once);
        }

        [Fact]
        public async Task IdentityService_CompletePasswordResetAsync_Does_Not_Remove_Existing_Password_When_Validation_Fails()
        {
            var failingValidator = new Mock<IPasswordValidator<UsuarioHospital>>();
            failingValidator
                .Setup(v => v.ValidateAsync(It.IsAny<UserManager<UsuarioHospital>>(), It.IsAny<UsuarioHospital>(), "weak"))
                .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Password too weak" }));

            var (userManagerMock, roleManagerMock) = CreateIdentityMocks(new[] { failingValidator.Object });

            var user = new UsuarioHospital
            {
                Id = Guid.NewGuid(),
                UserName = "user_cajero",
                PasswordHash = "AQAAAAIAAYagAAAAEExistingValidHash==",
                RequirePasswordReset = true
            };

            userManagerMock.Setup(u => u.FindByNameAsync("user_cajero")).ReturnsAsync(user);

            var options = new DbContextOptionsBuilder<SatHospitalarioIdentityDbContext>().Options;
            var contextMock = new Mock<SatHospitalarioIdentityDbContext>(options);

            var service = new IdentityService(userManagerMock.Object, roleManagerMock.Object, contextMock.Object);

            var result = await service.CompletePasswordResetAsync("user_cajero", "weak");

            Assert.False(result);
            userManagerMock.Verify(u => u.RemovePasswordAsync(It.IsAny<UsuarioHospital>()), Times.Never);
            userManagerMock.Verify(u => u.AddPasswordAsync(It.IsAny<UsuarioHospital>(), It.IsAny<string>()), Times.Never);
        }
    }
}
