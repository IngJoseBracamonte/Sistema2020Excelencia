using System;
using Microsoft.EntityFrameworkCore;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class SatHospitalarioModelSnapshotTests
    {
        [Fact]
        public void CurrentModel_Should_Match_Last_EfCore_ModelSnapshot()
        {
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseMySql(
                    "Server=127.0.0.1;Port=3306;Database=SatHospitalario_ModelSnapshot_Test;User=root;Password=not-used;",
                    new MySqlServerVersion(new Version(8, 0, 36)))
                .Options;

            using var context = new SatHospitalarioDbContext(options);

            Assert.False(context.Database.HasPendingModelChanges());
        }
    }
}
