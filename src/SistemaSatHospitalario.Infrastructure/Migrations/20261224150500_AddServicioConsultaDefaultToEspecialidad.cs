using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    public partial class AddServicioConsultaDefaultToEspecialidad : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ServicioConsultaDefaultId", table: "Especialidades", type: "char(36)",
                nullable: true, collation: "ascii_general_ci");
            migrationBuilder.CreateIndex(
                name: "IX_Especialidades_ServicioConsultaDefaultId",
                table: "Especialidades", column: "ServicioConsultaDefaultId");
            migrationBuilder.AddForeignKey(
                name: "FK_Especialidades_ServiciosClinicos_ServicioConsultaDefaultId",
                table: "Especialidades", column: "ServicioConsultaDefaultId",
                principalTable: "ServiciosClinicos", principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Especialidades_ServiciosClinicos_ServicioConsultaDefaultId", table: "Especialidades");
            migrationBuilder.DropIndex(
                name: "IX_Especialidades_ServicioConsultaDefaultId", table: "Especialidades");
            migrationBuilder.DropColumn(name: "ServicioConsultaDefaultId", table: "Especialidades");
        }
    }
}
