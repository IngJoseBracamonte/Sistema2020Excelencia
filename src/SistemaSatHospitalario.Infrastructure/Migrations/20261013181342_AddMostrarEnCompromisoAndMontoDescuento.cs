using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMostrarEnCompromisoAndMontoDescuento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MostrarEnCompromiso",
                table: "ServiciosClinicos",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoDescuentoUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "MostrarEnCompromiso",
                table: "DetallesServicioCuenta",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MostrarEnCompromiso",
                table: "ServiciosClinicos");

            migrationBuilder.DropColumn(
                name: "MontoDescuentoUSD",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "MostrarEnCompromiso",
                table: "DetallesServicioCuenta");
        }
    }
}
