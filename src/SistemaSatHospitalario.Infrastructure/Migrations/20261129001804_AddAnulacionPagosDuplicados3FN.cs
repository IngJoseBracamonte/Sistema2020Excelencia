using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAnulacionPagosDuplicados3FN : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Anulado",
                table: "PagosProveedores",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAnulacion",
                table: "PagosProveedores",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                table: "PagosProveedores",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "UsuarioAnulacionId",
                table: "PagosProveedores",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<bool>(
                name: "Anulado",
                table: "DetallesPago",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "FechaAnulacion",
                table: "DetallesPago",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAnulacion",
                table: "DetallesPago",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "UsuarioAnulacionId",
                table: "DetallesPago",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_PagosProveedores_Anulado",
                table: "PagosProveedores",
                column: "Anulado");

            migrationBuilder.CreateIndex(
                name: "IX_PagosProveedores_UsuarioAnulacionId",
                table: "PagosProveedores",
                column: "UsuarioAnulacionId");

            migrationBuilder.CreateIndex(
                name: "IX_DetallesPago_Anulado",
                table: "DetallesPago",
                column: "Anulado");

            migrationBuilder.CreateIndex(
                name: "IX_DetallesPago_UsuarioAnulacionId",
                table: "DetallesPago",
                column: "UsuarioAnulacionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PagosProveedores_Anulado",
                table: "PagosProveedores");

            migrationBuilder.DropIndex(
                name: "IX_PagosProveedores_UsuarioAnulacionId",
                table: "PagosProveedores");

            migrationBuilder.DropIndex(
                name: "IX_DetallesPago_Anulado",
                table: "DetallesPago");

            migrationBuilder.DropIndex(
                name: "IX_DetallesPago_UsuarioAnulacionId",
                table: "DetallesPago");

            migrationBuilder.DropColumn(
                name: "Anulado",
                table: "PagosProveedores");

            migrationBuilder.DropColumn(
                name: "FechaAnulacion",
                table: "PagosProveedores");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                table: "PagosProveedores");

            migrationBuilder.DropColumn(
                name: "UsuarioAnulacionId",
                table: "PagosProveedores");

            migrationBuilder.DropColumn(
                name: "Anulado",
                table: "DetallesPago");

            migrationBuilder.DropColumn(
                name: "FechaAnulacion",
                table: "DetallesPago");

            migrationBuilder.DropColumn(
                name: "MotivoAnulacion",
                table: "DetallesPago");

            migrationBuilder.DropColumn(
                name: "UsuarioAnulacionId",
                table: "DetallesPago");
        }
    }
}
