using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SistemaSatHospitalario.Infrastructure.Identity.Contexts;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.Infrastructure.Persistence.Legacy;

namespace SistemaSatHospitalario.IntegrationTests.Infrastructure
{
    public class CustomWebApplicationFactory<TProgram> : WebApplicationFactory<TProgram> where TProgram : class
    {
        private SqliteConnection? _identityConnection;
        private SqliteConnection? _appConnection;
        private SqliteConnection? _legacyConnection;
        private readonly string _databaseId = Guid.NewGuid().ToString("N")[..8];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");

            builder.ConfigureAppConfiguration((context, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    { "DatabaseProvider", "Sqlite" },
                    { "DeploymentSettings:Mode", "Testing" },
                    { "DeploymentSettings:SkipMigrations", "true" },
                    { "JwtConfig:Secret", "SuperSecretKeyForIntegrationTestingSistemaSatHospitalario2026SecureKey123!HospitalarioSecretKey" },
                    { "JwtConfig:Key", "SuperSecretKeyForIntegrationTestingSistemaSatHospitalario2026SecureKey123!HospitalarioSecretKey" },
                    { "JwtConfig:Issuer", "SistemaSatHospitalarioAPI" },
                    { "JwtConfig:Audience", "SistemaSatHospitalario_PWA" }
                });
            });

            builder.ConfigureServices(services =>
            {
                // Remover registros de DbContext previos
                var dbContextDescriptors = services.Where(d =>
                    d.ServiceType == typeof(DbContextOptions<SatHospitalarioDbContext>) ||
                    d.ServiceType == typeof(DbContextOptions<SatHospitalarioIdentityDbContext>) ||
                    d.ServiceType == typeof(DbContextOptions<Sistema2020LegacyDbContext>)).ToList();

                foreach (var descriptor in dbContextDescriptors)
                {
                    services.Remove(descriptor);
                }

                // Desactivar workers en background para pruebas aisladas
                var hostedServices = services.Where(d => d.ServiceType == typeof(IHostedService)).ToList();
                foreach (var service in hostedServices)
                {
                    var typeName = service.ImplementationType?.Name ?? string.Empty;
                    if (typeName.Contains("Worker") || typeName.Contains("Optimization") || typeName.Contains("Cleaner"))
                    {
                        services.Remove(service);
                    }
                }

                // Configurar conexiones SQLite aisladas
                var dbIdentity = $"test_identity_{_databaseId}.db";
                var dbApp = $"test_app_{_databaseId}.db";
                var dbLegacy = $"test_legacy_{_databaseId}.db";

                _identityConnection = new SqliteConnection($"Data Source={dbIdentity};Mode=ReadWriteCreate;Cache=Shared");
                _appConnection = new SqliteConnection($"Data Source={dbApp};Mode=ReadWriteCreate;Cache=Shared");
                _legacyConnection = new SqliteConnection($"Data Source={dbLegacy};Mode=ReadWriteCreate;Cache=Shared");

                _identityConnection.Open();
                _appConnection.Open();
                _legacyConnection.Open();

                services.AddDbContext<SatHospitalarioIdentityDbContext>(options =>
                    options.UseSqlite(_identityConnection));

                services.AddDbContext<SatHospitalarioDbContext>(options =>
                    options.UseSqlite(_appConnection));

                services.AddDbContext<Sistema2020LegacyDbContext>(options =>
                    options.UseSqlite(_legacyConnection));
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _identityConnection?.Close();
                _identityConnection?.Dispose();
                _appConnection?.Close();
                _appConnection?.Dispose();
                _legacyConnection?.Close();
                _legacyConnection?.Dispose();

                try
                {
                    if (File.Exists($"test_identity_{_databaseId}.db")) File.Delete($"test_identity_{_databaseId}.db");
                    if (File.Exists($"test_app_{_databaseId}.db")) File.Delete($"test_app_{_databaseId}.db");
                    if (File.Exists($"test_legacy_{_databaseId}.db")) File.Delete($"test_legacy_{_databaseId}.db");
                }
                catch { }
            }

            base.Dispose(disposing);
        }
    }
}
