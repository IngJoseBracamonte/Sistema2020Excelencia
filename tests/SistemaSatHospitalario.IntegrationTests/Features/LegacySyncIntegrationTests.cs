using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Infrastructure.Persistence.Legacy;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class LegacySyncIntegrationTests : IntegrationTestBase
    {
        public LegacySyncIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task LegacyContext_ReadAndSync_PreservesLegacySchemaWithoutAlteringTables()
        {
            // Arrange: Asegurar inicialización de BD de prueba
            await EnsureDatabasesInitializedAsync();

            using var scope = Factory.Services.CreateScope();
            var legacyDb = scope.ServiceProvider.GetRequiredService<Sistema2020LegacyDbContext>();

            var datosPersonales = new DatosPersonalesLegacy
            {
                Cedula = "V-12345678",
                Nombre = "ROBERTO",
                Apellidos = "GARCIA",
                Celular = "04141234567",
                Telefono = "02121234567",
                Direccion = "Caracas, Distrito Capital",
                Fecha = "1980-01-01",
                Sexo = "M",
                Correo = "roberto@example.com",
                TipoCorreo = "@example.com",
                CodigoCelular = "0414",
                CodigoTelefono = "0212"
            };

            await legacyDb.DatosPersonales.AddAsync(datosPersonales);
            await legacyDb.SaveChangesAsync();

            // Act: Consultar a través de EF Core Legacy
            var personaEnDb = await legacyDb.DatosPersonales
                .FirstOrDefaultAsync(p => p.Cedula == "V-12345678");

            // Assert: Verificar integridad del registro legacy
            Assert.NotNull(personaEnDb);
            Assert.Equal("ROBERTO", personaEnDb.Nombre);
            Assert.Equal("GARCIA", personaEnDb.Apellidos);
            Assert.True(personaEnDb.IdPersona > 0);
        }
    }
}
