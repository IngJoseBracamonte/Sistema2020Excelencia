using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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
                    new MySqlServerVersion(new Version(8, 0, 21)))
                .Options;

            using var context = new SatHospitalarioDbContext(options);

            var hasPendingModelChanges = context.Database.HasPendingModelChanges();
            var differenceDetails = hasPendingModelChanges
                ? GetPendingModelDifferenceDetails(context)
                : "Sin diferencias.";

            Assert.False(
                hasPendingModelChanges,
                $"El modelo compilado de SatHospitalarioDbContext no coincide con el último ModelSnapshot.{Environment.NewLine}" +
                $"Diferencias detectadas:{Environment.NewLine}{differenceDetails}");
        }

        private static string GetPendingModelDifferenceDetails(SatHospitalarioDbContext context)
        {
            var migrationsAssembly = context.GetService<IMigrationsAssembly>();
            var currentModel = context.GetService<IDesignTimeModel>().Model;
            var snapshotModel = migrationsAssembly.ModelSnapshot?.Model;

            var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(
                snapshotModel?.GetRelationalModel(),
                currentModel.GetRelationalModel());

            if (operations.Count == 0)
            {
                return "HasPendingModelChanges devolvió true, pero IMigrationsModelDiffer no informó operaciones.";
            }

            return string.Join(Environment.NewLine, operations.Select(DescribeOperation));
        }

        private static string DescribeOperation(MigrationOperation operation)
        {
            var details = new List<string>();

            AddDetail(operation, details, "Table");
            AddDetail(operation, details, "Schema");
            AddDetail(operation, details, "Name");
            AddDetail(operation, details, "ColumnType");
            AddDetail(operation, details, "IsNullable");
            AddDetail(operation, details, "Columns");
            AddDetail(operation, details, "PrincipalTable");
            AddDetail(operation, details, "PrincipalSchema");
            AddDetail(operation, details, "PrincipalColumns");
            AddDetail(operation, details, "ConstraintName");
            AddDetail(operation, details, "IsUnique");
            AddDetail(operation, details, "OnDelete");
            AddDetail(operation, details, "NewName");

            return details.Count == 0
                ? operation.GetType().Name
                : $"{operation.GetType().Name}: {string.Join(", ", details)}";
        }

        private static void AddDetail(
            MigrationOperation operation,
            ICollection<string> details,
            string propertyName)
        {
            var value = operation.GetType().GetProperty(propertyName)?.GetValue(operation);
            if (value is null)
            {
                return;
            }

            var formattedValue = value is IEnumerable<string> values
                ? string.Join(", ", values)
                : value.ToString();

            details.Add($"{propertyName}={formattedValue}");
        }
    }
}
