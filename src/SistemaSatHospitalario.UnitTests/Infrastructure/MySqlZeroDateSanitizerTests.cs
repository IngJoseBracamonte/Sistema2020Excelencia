using System;
using System.Linq;
using SistemaSatHospitalario.Infrastructure.Persistence.Seeds;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class MySqlZeroDateSanitizerTests
    {
        [Fact]
        public void SanitizationStatements_ShouldNotContainDirectDateTimeZeroComparison()
        {
            // Arrange & Act
            var statements = MySqlZeroDateSanitizer.SanitizationStatements;

            // Assert
            Assert.NotEmpty(statements);
            foreach (var stmt in statements)
            {
                // Must NOT contain raw datetime literal comparisons like `= '0000-00-00 00:00:00'`
                // which cause MySQL 1292 Incorrect datetime value under STRICT/NO_ZERO_DATE mode.
                Assert.DoesNotContain("= '0000-00-00", stmt);
            }
        }

        [Fact]
        public void SanitizationStatements_ShouldUseCastAsCharWithLikePattern()
        {
            // Arrange & Act
            var statements = MySqlZeroDateSanitizer.SanitizationStatements;

            // Assert
            foreach (var stmt in statements)
            {
                Assert.Contains("CAST(", stmt);
                Assert.Contains("AS CHAR) LIKE '0000-00-00%'", stmt);
                Assert.Contains("= NULL", stmt);
            }
        }

        [Fact]
        public void SanitizationStatements_ShouldIncludeCrucialColumnsForCuentasAndPacientes()
        {
            // Arrange & Act
            var statements = MySqlZeroDateSanitizer.SanitizationStatements;

            // Assert
            Assert.Contains(statements, s => s.Contains("CuentasServicios") && s.Contains("FechaCierre"));
            Assert.Contains(statements, s => s.Contains("CuentasServicios") && s.Contains("FechaValidacion"));
            Assert.Contains(statements, s => s.Contains("CuentasServicios") && s.Contains("FechaAuditoria"));
            Assert.Contains(statements, s => s.Contains("PacientesAdmision") && s.Contains("FechaNacimiento"));
        }
    }
}
