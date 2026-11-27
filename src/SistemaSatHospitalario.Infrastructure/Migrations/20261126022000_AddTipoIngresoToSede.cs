using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTipoIngresoToSede : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TipoIngresoId",
                table: "Sedes",
                type: "int",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "Sedes",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000002"),
                column: "TipoIngresoId",
                value: 4);

            migrationBuilder.UpdateData(
                table: "Sedes",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000003"),
                column: "TipoIngresoId",
                value: 3);

            migrationBuilder.UpdateData(
                table: "Sedes",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000004"),
                column: "TipoIngresoId",
                value: 5);

            migrationBuilder.CreateIndex(
                name: "IX_Sedes_TipoIngresoId",
                table: "Sedes",
                column: "TipoIngresoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sedes_TiposIngreso_TipoIngresoId",
                table: "Sedes",
                column: "TipoIngresoId",
                principalTable: "TiposIngreso",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sedes_TiposIngreso_TipoIngresoId",
                table: "Sedes");

            migrationBuilder.DropIndex(
                name: "IX_Sedes_TipoIngresoId",
                table: "Sedes");

            migrationBuilder.DropColumn(
                name: "TipoIngresoId",
                table: "Sedes");
        }
    }
}
