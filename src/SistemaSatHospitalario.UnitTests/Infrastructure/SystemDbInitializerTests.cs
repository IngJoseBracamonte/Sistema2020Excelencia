using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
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
    }
}
