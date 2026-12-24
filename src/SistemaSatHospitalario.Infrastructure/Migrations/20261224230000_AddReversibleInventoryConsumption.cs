using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    [DbContext(typeof(SatHospitalarioDbContext))]
    [Migration("20261224230000_AddReversibleInventoryConsumption")]
    public partial class AddReversibleInventoryConsumption : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SedeId",
                table: "ConsumosServiciosRealizados",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaReversion",
                table: "ConsumosServiciosRealizados",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsumosServiciosRealizados_SedeId",
                table: "ConsumosServiciosRealizados",
                column: "SedeId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumosServiciosRealizados_DetalleServicioCuentaId_FechaReversion",
                table: "ConsumosServiciosRealizados",
                columns: new[] { "DetalleServicioCuentaId", "FechaReversion" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ConsumosServiciosRealizados_SedeId",
                table: "ConsumosServiciosRealizados");

            migrationBuilder.DropIndex(
                name: "IX_ConsumosServiciosRealizados_DetalleServicioCuentaId_FechaReversion",
                table: "ConsumosServiciosRealizados");

            migrationBuilder.DropColumn(
                name: "SedeId",
                table: "ConsumosServiciosRealizados");

            migrationBuilder.DropColumn(
                name: "FechaReversion",
                table: "ConsumosServiciosRealizados");
        }
    }
}
