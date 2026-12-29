using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.Infrastructure.Persistence.Seeds;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class SystemDbInitializerTests
    {
        private SatHospitalarioDbContext CreateInMemoryContext()
        {
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            return new SatHospitalarioDbContext(options);
        }

        [Fact]
        public async Task InitializeAsync_Should_Execute_Successfully_On_InMemory_Database()
        {
            // Arrange
            using var context = CreateInMemoryContext();
            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            // Act
            await initializer.InitializeAsync();

            // Assert
            var config = await context.ConfiguracionGeneral.FirstOrDefaultAsync();
            Assert.NotNull(config);
            Assert.Equal("SAT HOSPITALARIO - EXCELENCIA", config.NombreEmpresa);

            var tasa = await context.TasaCambio.FirstOrDefaultAsync();
            Assert.NotNull(tasa);
            Assert.True(tasa.Monto > 0);

            var categorias = await context.CategoriasInsumo.ToListAsync();
            Assert.NotEmpty(categorias);
            Assert.Equal(6, categorias.Count);
        }

        [Fact]
        public async Task InitializeAsync_Should_Be_Idempotent_When_Called_Multiple_Times()
        {
            // Arrange
            using var context = CreateInMemoryContext();
            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            // Act
            await initializer.InitializeAsync();
            await initializer.InitializeAsync();

            // Assert
            var countConfig = await context.ConfiguracionGeneral.CountAsync();
            Assert.Equal(1, countConfig);

            var countTasa = await context.TasaCambio.CountAsync();
            Assert.Equal(1, countTasa);

            var countCategorias = await context.CategoriasInsumo.CountAsync();
            Assert.Equal(6, countCategorias);
        }

        [Fact]
        public async Task InitializeAsync_Should_Consolidate_Duplicate_CuentasPorCobrar()
        {
            // Arrange
            using var context = CreateInMemoryContext();
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();

            var ar1 = new SistemaSatHospitalario.Core.Domain.Entities.Admision.CuentaPorCobrar(cuentaId, pacienteId, 450m, 100m);
            var ar2 = new SistemaSatHospitalario.Core.Domain.Entities.Admision.CuentaPorCobrar(cuentaId, pacienteId, 450m, 200m);
            context.CuentasPorCobrar.AddRange(ar1, ar2);
            await context.SaveChangesAsync();

            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            // Act
            await initializer.InitializeAsync();

            // Assert
            var remaining = await context.CuentasPorCobrar.Where(c => c.CuentaServicioId == cuentaId).ToListAsync();
            Assert.Single(remaining);
            Assert.Equal(200m, remaining[0].MontoPagadoBase);
        }

        [Fact]
        public async Task InitializeAsync_Should_Not_Recreate_Inactive_Traumashock()
        {
            using var context = CreateInMemoryContext();
            context.Sedes.Add(new Sede(
                "SEDE-EMERGENCIA",
                "Área de Emergencia",
                esPrincipal: false,
                SeedConstants.SedeId_Emergencia));

            var existing = new AreaClinica(
                SeedConstants.SedeId_Emergencia,
                "TRAUMASHOCK",
                "Traumashock (Emergencia)",
                esAreaAdmision: true,
                id: SeedConstants.UbicacionId_Traumashock);
            existing.SetEstado(false);
            context.AreasClinicas.Add(existing);
            await context.SaveChangesAsync();

            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            await initializer.InitializeAsync();

            var traumashock = await context.AreasClinicas
                .IgnoreQueryFilters()
                .Where(a => a.Id == SeedConstants.UbicacionId_Traumashock)
                .ToListAsync();

            Assert.Single(traumashock);
            Assert.False(traumashock[0].Activo);
        }

        [Fact]
        public async Task InitializeAsync_Should_Not_Move_Or_Recreate_Traumashock_Already_Moved_By_Admin()
        {
            using var context = CreateInMemoryContext();
            var otherSedeId = Guid.NewGuid();

            context.Sedes.AddRange(
                new Sede("SEDE-EMERGENCIA", "Área de Emergencia", false, SeedConstants.SedeId_Emergencia),
                new Sede("SEDE-SECUNDARIA", "Sede secundaria", false, otherSedeId));

            var existing = new AreaClinica(
                SeedConstants.SedeId_Emergencia,
                "TRAUMASHOCK",
                "Traumashock (Emergencia)",
                esAreaAdmision: true,
                id: SeedConstants.UbicacionId_Traumashock);
            existing.CambiarSede(otherSedeId);
            context.AreasClinicas.Add(existing);
            await context.SaveChangesAsync();

            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            await initializer.InitializeAsync();

            var traumashock = await context.AreasClinicas
                .IgnoreQueryFilters()
                .Where(a => a.Id == SeedConstants.UbicacionId_Traumashock)
                .ToListAsync();

            Assert.Single(traumashock);
            Assert.Equal(otherSedeId, traumashock[0].SedeId);
        }

        [Fact]
        public async Task InitializeAsync_Should_Preserve_Inactive_Qx1_And_Create_Only_Missing_Qx2()
        {
            using var context = CreateInMemoryContext();
            context.Sedes.Add(new Sede(
                "SEDE-CIRUGIA",
                "Quirófano / Pabellón Central",
                esPrincipal: false,
                SeedConstants.SedeId_Cirugia));

            var existingQx1 = new AreaClinica(
                SeedConstants.SedeId_Cirugia,
                "QX-1",
                "Quirófano 1 (Cirugía Mayor)",
                esAreaAdmision: false,
                id: SeedConstants.AreaId_Cirugia);
            existingQx1.SetEstado(false);
            context.AreasClinicas.Add(existingQx1);
            await context.SaveChangesAsync();

            var initializer = new SystemDbInitializer(context, NullLogger<SystemDbInitializer>.Instance);

            await initializer.InitializeAsync();

            var qx1 = await context.AreasClinicas
                .IgnoreQueryFilters()
                .Where(a => a.Id == SeedConstants.AreaId_Cirugia)
                .ToListAsync();
            var qx2 = await context.AreasClinicas
                .IgnoreQueryFilters()
                .Where(a => a.SedeId == SeedConstants.SedeId_Cirugia && a.Codigo == "QX-2")
                .ToListAsync();

            Assert.Single(qx1);
            Assert.False(qx1[0].Activo);
            Assert.Single(qx2);
        }
    }
}
