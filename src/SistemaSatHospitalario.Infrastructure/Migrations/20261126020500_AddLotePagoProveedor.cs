using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLotePagoProveedor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LotePagoProveedorId",
                table: "PagosProveedores",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateTable(
                name: "LotesPagoProveedor",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    ProveedorId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    FechaPago = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    MontoTotalUSD = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TasaCambio = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    MetodoPago = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Referencia = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UsuarioIdentityId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    Observaciones = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotesPagoProveedor", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LotesPagoProveedor_Proveedores_ProveedorId",
                        column: x => x.ProveedorId,
                        principalTable: "Proveedores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PagosProveedores_LotePagoProveedorId",
                table: "PagosProveedores",
                column: "LotePagoProveedorId");

            migrationBuilder.CreateIndex(
                name: "IX_LotesPagoProveedor_FechaPago",
                table: "LotesPagoProveedor",
                column: "FechaPago");

            migrationBuilder.CreateIndex(
                name: "IX_LotesPagoProveedor_ProveedorId",
                table: "LotesPagoProveedor",
                column: "ProveedorId");

            migrationBuilder.AddForeignKey(
                name: "FK_PagosProveedores_LotesPagoProveedor_LotePagoProveedorId",
                table: "PagosProveedores",
                column: "LotePagoProveedorId",
                principalTable: "LotesPagoProveedor",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PagosProveedores_LotesPagoProveedor_LotePagoProveedorId",
                table: "PagosProveedores");

            migrationBuilder.DropTable(
                name: "LotesPagoProveedor");

            migrationBuilder.DropIndex(
                name: "IX_PagosProveedores_LotePagoProveedorId",
                table: "PagosProveedores");

            migrationBuilder.DropColumn(
                name: "LotePagoProveedorId",
                table: "PagosProveedores");
        }
    }
}
