using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SistemaSatHospitalario.Core.Application.Commands;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.DTOs;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Identity.Contexts;
using SistemaSatHospitalario.Infrastructure.Identity.Models;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.Infrastructure.Persistence.Legacy;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Infrastructure
{
    public abstract class IntegrationTestBase : IClassFixture<CustomWebApplicationFactory<Program>>
    {
        protected readonly CustomWebApplicationFactory<Program> Factory;
        private static readonly SemaphoreSlim SeedLock = new(1, 1);

        protected IntegrationTestBase(CustomWebApplicationFactory<Program> factory)
        {
            Factory = factory;
        }

        protected async Task EnsureDatabasesInitializedAsync()
        {
            await SeedLock.WaitAsync();
            try
            {
                using var scope = Factory.Services.CreateScope();
                var appDb = scope.ServiceProvider.GetRequiredService<SatHospitalarioDbContext>();
                var identityDb = scope.ServiceProvider.GetRequiredService<SatHospitalarioIdentityDbContext>();
                var legacyDb = scope.ServiceProvider.GetRequiredService<Sistema2020LegacyDbContext>();

                // EnsureCreated populates all HasData model seeds automatically
                await appDb.Database.EnsureCreatedAsync();
                await identityDb.Database.EnsureCreatedAsync();
                await legacyDb.Database.EnsureCreatedAsync();

                // Asegurar tasa de cambio activa si no está sembrada
                if (!await appDb.TasaCambio.AnyAsync())
                {
                    appDb.TasaCambio.Add(new TasaCambio(50.00m));
                    await appDb.SaveChangesAsync();
                }

                // Asegurar métodos de pago estándar si no están sembrados
                if (!await appDb.CatalogoMetodosPago.AnyAsync())
                {
                    appDb.CatalogoMetodosPago.AddRange(
                        new CatalogoMetodoPago("Efectivo USD", "Efectivo USD", 1, false, 1),
                        new CatalogoMetodoPago("Punto de Venta", "Punto de Venta", 2, false, 2),
                        new CatalogoMetodoPago("Zelle", "Zelle", 1, false, 3),
                        new CatalogoMetodoPago("Transferencia", "Transferencia", 2, false, 4)
                    );
                    await appDb.SaveChangesAsync();
                }

                // Asegurar especialidades médicas básicas si no están sembradas
                if (!await appDb.Especialidades.AnyAsync())
                {
                    appDb.Especialidades.AddRange(
                        new Especialidad("CIRUGIA GENERAL"),
                        new Especialidad("TRAUMATOLOGIA"),
                        new Especialidad("ANESTESIOLOGIA")
                    );
                    await appDb.SaveChangesAsync();
                }
            }
            finally
            {
                SeedLock.Release();
            }
        }

        protected async Task<HttpClient> GetAuthenticatedClientAsync(string role = "Administrador", string? customUsername = null)
        {
            await EnsureDatabasesInitializedAsync();
            var client = Factory.CreateClient();
            var username = customUsername ?? $"user_{role.ToLower().Replace(" ", "_")}_{Guid.NewGuid().ToString("N")[..6]}";
            var password = "Password123!";

            using (var scope = Factory.Services.CreateScope())
            {
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<UsuarioHospital>>();
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new IdentityRole<Guid>
                    {
                        Name = role,
                        NormalizedName = role.ToUpper()
                    });
                }

                var user = await userManager.FindByNameAsync(username);
                if (user == null)
                {
                    user = new UsuarioHospital
                    {
                        UserName = username,
                        Email = $"{username}@sat-hospitalario.com",
                        NombreReal = "Usuario",
                        ApellidoReal = role,
                        EsActivo = true
                    };
                    var createRes = await userManager.CreateAsync(user, password);
                    if (createRes.Succeeded)
                    {
                        await userManager.AddToRoleAsync(user, role);
                    }
                }

                // Sincronizar usuario en SatHospitalarioDbContext para satisfacer las FKs (UsuarioCargaId, etc.)
                var appDb = scope.ServiceProvider.GetRequiredService<SatHospitalarioDbContext>();
                var appUser = await appDb.Set<UsuarioHospital>().FirstOrDefaultAsync(u => u.Id == user.Id);
                if (appUser == null)
                {
                    appUser = new UsuarioHospital
                    {
                        Id = user.Id,
                        UserName = user.UserName,
                        NormalizedUserName = user.NormalizedUserName ?? user.UserName?.ToUpper(),
                        Email = user.Email,
                        NormalizedEmail = user.NormalizedEmail ?? user.Email?.ToUpper(),
                        NombreReal = user.NombreReal,
                        ApellidoReal = user.ApellidoReal,
                        EsActivo = true
                    };
                    await appDb.Set<UsuarioHospital>().AddAsync(appUser);
                    await appDb.SaveChangesAsync();
                }
            }

            var loginCommand = new LoginCommand { Username = username, Password = password };
            var loginRes = await client.PostAsJsonAsync("/api/Auth/login", loginCommand);
            loginRes.EnsureSuccessStatusCode();

            var jwt = await loginRes.Content.ReadFromJsonAsync<JwtAuthResult>();
            Assert.NotNull(jwt);
            Assert.False(string.IsNullOrWhiteSpace(jwt.Token));

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt.Token);
            return client;
        }

        protected async Task ExecuteDbContextAsync(Func<SatHospitalarioDbContext, Task> action)
        {
            using var scope = Factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<SatHospitalarioDbContext>();
            await action(context);
        }

        protected async Task ExecuteIdentityDbContextAsync(Func<SatHospitalarioIdentityDbContext, Task> action)
        {
            using var scope = Factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<SatHospitalarioIdentityDbContext>();
            await action(context);
        }
    }
}
