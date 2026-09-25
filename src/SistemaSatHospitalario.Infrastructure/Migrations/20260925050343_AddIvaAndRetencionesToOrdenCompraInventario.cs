using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddIvaAndRetencionesToOrdenCompraInventario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MontoBaseImponibleUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoExentoUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoIvaUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PorcentajeRetencionIva",
                table: "OrdenesCompraInventario",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoIvaRetenidoUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MontoTotalFacturaUSD",
                table: "OrdenesCompraInventario",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MontoBaseImponibleUSD",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "MontoExentoUSD",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "MontoIvaUSD",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "PorcentajeRetencionIva",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "MontoIvaRetenidoUSD",
                table: "OrdenesCompraInventario");

            migrationBuilder.DropColumn(
                name: "MontoTotalFacturaUSD",
                table: "OrdenesCompraInventario");
        }
    }
}
