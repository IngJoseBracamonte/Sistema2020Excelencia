using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Pomelo.EntityFrameworkCore.MySql.Infrastructure;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetTableroAdminCajaSqlTranslationTests
    {
        [Fact]
        public void CuentasPorCobrar_UsesOnlyMappedColumns_WhenBuildingCreditBalanceSql()
        {
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseMySql(
                    "Server=127.0.0.1;Port=3306;Database=SatHospitalario_SqlTranslation_Test;User=root;Password=not-used;",
                    new MySqlServerVersion(new Version(8, 0, 36)))
                .Options;

            using var context = new SatHospitalarioDbContext(options);

            var desdeUtc = DateTime.SpecifyKind(new DateTime(2026, 12, 23), DateTimeKind.Utc).AddHours(4);
            var hastaUtc = DateTime.SpecifyKind(new DateTime(2026, 12, 24), DateTimeKind.Utc).AddHours(4);

            var query = context.CuentasPorCobrar
                .AsNoTracking()
                .Where(c => c.FechaCreacion >= desdeUtc && c.FechaCreacion < hastaUtc
                         && c.Estado != EstadoConstants.Cobrada
                         && c.Estado != EstadoConstants.Anulada
                         && c.MontoPagadoBase <= 0.005m
                         && (c.MontoTotalBase - c.MontoPagadoBase) > 0.005m)
                .GroupBy(_ => 1)
                .Select(g => g.Sum(c => (decimal?)(c.MontoTotalBase - c.MontoPagadoBase)));

            // ToQueryString fuerza la traducción del proveedor Pomelo sin abrir una conexión a la BD.
            var sql = query.ToQueryString();

            Assert.Contains("SUM(", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("MontoTotalBase", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("MontoPagadoBase", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SaldoPendienteBase", sql, StringComparison.OrdinalIgnoreCase);
        }
    }
}
