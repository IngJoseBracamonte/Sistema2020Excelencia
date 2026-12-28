using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    [DbContext(typeof(SatHospitalarioDbContext))]
    [Migration("20261228190000_RedisenoCierreCajaMultidivisa")]
    public partial class RedisenoCierreCajaMultidivisa : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>("FechaOperativa", "CajasDiarias", type: "datetime(6)", nullable: false, defaultValue: new DateTime(1970, 1, 1));
            migrationBuilder.AddColumn<Guid>("SedeId", "CajasDiarias", type: "char(36)", nullable: true, collation: "ascii_general_ci");
            migrationBuilder.AddColumn<decimal>("TasaReferenciaCierre", "CajasDiarias", type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("TotalEsperadoBaseUsd", "CajasDiarias", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("TotalDeclaradoBaseUsd", "CajasDiarias", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("DiferenciaBaseUsd", "CajasDiarias", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("EfectivoFisicoDeclaradoUsd", "CajasDiarias", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("EfectivoFisicoDeclaradoBs", "CajasDiarias", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<string>("ObservacionesCierre", "CajasDiarias", type: "varchar(500)", maxLength: 500, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<Guid>("CerradoPorUsuarioId", "CajasDiarias", type: "char(36)", nullable: true, collation: "ascii_general_ci");
            migrationBuilder.AddColumn<Guid>("ConsolidadoPorUsuarioId", "CajasDiarias", type: "char(36)", nullable: true, collation: "ascii_general_ci");
            migrationBuilder.AddColumn<DateTime>("FechaConsolidacion", "CajasDiarias", type: "datetime(6)", nullable: true);

            migrationBuilder.AddColumn<int>("GrupoMoneda", "CajaDeclaracionesMetodos", type: "int", nullable: false, defaultValue: 1);
            migrationBuilder.AddColumn<string>("MonedaCodigo", "CajaDeclaracionesMetodos", type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "USD").Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>("CategoriaBolsillo", "CajaDeclaracionesMetodos", type: "varchar(30)", maxLength: 30, nullable: false, defaultValue: "BANCO_DIVISA").Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<decimal>("MontoDeclaradoBaseUsd", "CajaDeclaracionesMetodos", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>("MontoEsperadoBaseUsd", "CajaDeclaracionesMetodos", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<string>("NumeroLoteReferencia", "CajaDeclaracionesMetodos", type: "varchar(80)", maxLength: 80, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>("Observacion", "CajaDeclaracionesMetodos", type: "varchar(250)", maxLength: 250, nullable: true).Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.InsertData(
                table: "EstadosCaja",
                columns: new[] { "Id", "Activo", "Codigo", "Nombre" },
                values: new object[] { 4, true, "VENCIDA_PENDIENTE_ARQUEO", "Turno Vencido (Pendiente Arqueo)" });

            migrationBuilder.Sql(@"UPDATE CajasDiarias
                SET FechaOperativa = CAST(DATE(DATE_SUB(FechaApertura, INTERVAL 4 HOUR)) AS DATETIME)
                WHERE FechaOperativa = '1970-01-01 00:00:00';");

            migrationBuilder.Sql(@"UPDATE CajasDiarias
                SET EstadoId = 4, FechaCierre = COALESCE(FechaCierre, UTC_TIMESTAMP(6))
                WHERE EstadoId = 1
                  AND FechaApertura < DATE_SUB(UTC_TIMESTAMP(6), INTERVAL 24 HOUR);");

            migrationBuilder.Sql(@"
                UPDATE CajaDeclaracionesMetodos d
                INNER JOIN CatalogoMetodosPago cp ON cp.Id = d.MetodoPagoId
                INNER JOIN Monedas m ON m.Id = cp.GrupoMoneda
                LEFT JOIN (
                    SELECT r.CajaDiariaId, dp.MetodoPagoId,
                           SUM(CASE WHEN dp.Anulado = 0 THEN dp.EquivalenteAbonadoBase ELSE 0 END) AS EsperadoBase
                    FROM RecibosFacturas r
                    INNER JOIN DetallesPago dp ON dp.ReciboFacturaId = r.Id
                    WHERE r.CajaDiariaId IS NOT NULL
                    GROUP BY r.CajaDiariaId, dp.MetodoPagoId
                ) pagos ON pagos.CajaDiariaId = d.CajaDiariaId AND pagos.MetodoPagoId = d.MetodoPagoId
                SET d.GrupoMoneda = cp.GrupoMoneda,
                    d.MonedaCodigo = m.Codigo,
                    d.CategoriaBolsillo = CASE
                        WHEN LOWER(CONCAT(cp.Valor, ' ', cp.Nombre)) LIKE '%efectivo%' THEN 'EFECTIVO_FISICO'
                        WHEN UPPER(m.Codigo) = 'VES' THEN 'BANCO_VES'
                        ELSE 'BANCO_DIVISA'
                    END,
                    d.MontoEsperadoBaseUsd = COALESCE(pagos.EsperadoBase, 0),
                    d.MontoDeclaradoBaseUsd = COALESCE(pagos.EsperadoBase, 0) + d.DiferenciaBase;
            ");

            migrationBuilder.CreateIndex("IX_CajasDiarias_FechaOperativa", "CajasDiarias", "FechaOperativa");
            migrationBuilder.CreateIndex("IX_CajasDiarias_UsuarioIdentityId_FechaOperativa", "CajasDiarias", new[] { "UsuarioIdentityId", "FechaOperativa" });
            migrationBuilder.CreateIndex("IX_CajasDiarias_SedeId", "CajasDiarias", "SedeId");
            migrationBuilder.AddForeignKey("FK_CajasDiarias_Sedes_SedeId", "CajasDiarias", "SedeId", "Sedes", "Id", onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey("FK_CajasDiarias_Sedes_SedeId", "CajasDiarias");
            migrationBuilder.DropIndex("IX_CajasDiarias_FechaOperativa", "CajasDiarias");
            migrationBuilder.DropIndex("IX_CajasDiarias_UsuarioIdentityId_FechaOperativa", "CajasDiarias");
            migrationBuilder.DropIndex("IX_CajasDiarias_SedeId", "CajasDiarias");
            migrationBuilder.DeleteData("EstadosCaja", "Id", 4);

            migrationBuilder.DropColumn("FechaOperativa", "CajasDiarias");
            migrationBuilder.DropColumn("SedeId", "CajasDiarias");
            migrationBuilder.DropColumn("TasaReferenciaCierre", "CajasDiarias");
            migrationBuilder.DropColumn("TotalEsperadoBaseUsd", "CajasDiarias");
            migrationBuilder.DropColumn("TotalDeclaradoBaseUsd", "CajasDiarias");
            migrationBuilder.DropColumn("DiferenciaBaseUsd", "CajasDiarias");
            migrationBuilder.DropColumn("EfectivoFisicoDeclaradoUsd", "CajasDiarias");
            migrationBuilder.DropColumn("EfectivoFisicoDeclaradoBs", "CajasDiarias");
            migrationBuilder.DropColumn("ObservacionesCierre", "CajasDiarias");
            migrationBuilder.DropColumn("CerradoPorUsuarioId", "CajasDiarias");
            migrationBuilder.DropColumn("ConsolidadoPorUsuarioId", "CajasDiarias");
            migrationBuilder.DropColumn("FechaConsolidacion", "CajasDiarias");
            migrationBuilder.DropColumn("GrupoMoneda", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("MonedaCodigo", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("CategoriaBolsillo", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("MontoDeclaradoBaseUsd", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("MontoEsperadoBaseUsd", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("NumeroLoteReferencia", "CajaDeclaracionesMetodos");
            migrationBuilder.DropColumn("Observacion", "CajaDeclaracionesMetodos");
        }
    }
}