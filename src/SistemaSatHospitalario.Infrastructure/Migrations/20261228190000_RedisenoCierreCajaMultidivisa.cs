using System.Globalization;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    public partial class RedisenoCierreCajaMultidivisa : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La migración pudo ejecutarse parcialmente en MySQL/TiDB: las operaciones DDL
            // se confirman de forma independiente. Adoptamos los objetos existentes y solo
            // creamos los que falten, sin eliminar ni sobrescribir datos operativos.
            EnsureColumn(migrationBuilder, "CajasDiarias", "FechaOperativa",
                "datetime(6) NOT NULL DEFAULT '1970-01-01 00:00:00.000000'", "stmtCajaFechaOperativa");
            EnsureColumn(migrationBuilder, "CajasDiarias", "SedeId",
                "char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL", "stmtCajaSedeId");
            EnsureColumn(migrationBuilder, "CajasDiarias", "TasaReferenciaCierre",
                "decimal(18,4) NOT NULL DEFAULT 0.0000", "stmtCajaTasaReferencia");
            EnsureColumn(migrationBuilder, "CajasDiarias", "TotalEsperadoBaseUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtCajaTotalEsperado");
            EnsureColumn(migrationBuilder, "CajasDiarias", "TotalDeclaradoBaseUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtCajaTotalDeclarado");
            EnsureColumn(migrationBuilder, "CajasDiarias", "DiferenciaBaseUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtCajaDiferencia");
            EnsureColumn(migrationBuilder, "CajasDiarias", "EfectivoFisicoDeclaradoUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtCajaEfectivoUsd");
            EnsureColumn(migrationBuilder, "CajasDiarias", "EfectivoFisicoDeclaradoBs",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtCajaEfectivoBs");
            EnsureColumn(migrationBuilder, "CajasDiarias", "ObservacionesCierre",
                "varchar(500) CHARACTER SET utf8mb4 NULL DEFAULT NULL", "stmtCajaObservaciones");
            EnsureColumn(migrationBuilder, "CajasDiarias", "CerradoPorUsuarioId",
                "char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL", "stmtCajaCerradoPor");
            EnsureColumn(migrationBuilder, "CajasDiarias", "ConsolidadoPorUsuarioId",
                "char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL", "stmtCajaConsolidadoPor");
            EnsureColumn(migrationBuilder, "CajasDiarias", "FechaConsolidacion",
                "datetime(6) NULL DEFAULT NULL", "stmtCajaFechaConsolidacion");
            EnsureColumn(migrationBuilder, "CajasDiarias", "FechaCierre",
                "datetime(6) NULL DEFAULT NULL", "stmtCajaFechaCierre");

            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "GrupoMoneda",
                "int NOT NULL DEFAULT 1", "stmtDeclaracionGrupoMoneda");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "MonedaCodigo",
                "varchar(10) CHARACTER SET utf8mb4 NOT NULL DEFAULT 'USD'", "stmtDeclaracionMonedaCodigo");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "CategoriaBolsillo",
                "varchar(30) CHARACTER SET utf8mb4 NOT NULL DEFAULT 'BANCO_DIVISA'", "stmtDeclaracionCategoria");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "MontoDeclaradoBaseUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtDeclaracionMontoDeclarado");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "MontoEsperadoBaseUsd",
                "decimal(18,2) NOT NULL DEFAULT 0.00", "stmtDeclaracionMontoEsperado");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "NumeroLoteReferencia",
                "varchar(80) CHARACTER SET utf8mb4 NULL DEFAULT NULL", "stmtDeclaracionNumeroLote");
            EnsureColumn(migrationBuilder, "CajaDeclaracionesMetodos", "Observacion",
                "varchar(250) CHARACTER SET utf8mb4 NULL DEFAULT NULL", "stmtDeclaracionObservacion");

            // Seed idempotente: no vuelve a insertar el estado si Id=4 ya existe.
            migrationBuilder.Sql(@"
                INSERT INTO `EstadosCaja` (`Id`, `Activo`, `Codigo`, `Nombre`)
                SELECT 4, 1, 'VENCIDA_PENDIENTE_ARQUEO', 'Turno Vencido (Pendiente Arqueo)'
                WHERE NOT EXISTS (
                    SELECT 1 FROM `EstadosCaja` WHERE `Id` = 4
                );");

            migrationBuilder.Sql(@"
                UPDATE `CajasDiarias`
                SET `FechaOperativa` = CAST(DATE(DATE_SUB(`FechaApertura`, INTERVAL 4 HOUR)) AS DATETIME)
                WHERE `FechaOperativa` = '1970-01-01 00:00:00';");

            migrationBuilder.Sql(@"
                UPDATE `CajasDiarias`
                SET `EstadoId` = 4, `FechaCierre` = COALESCE(`FechaCierre`, UTC_TIMESTAMP(6))
                WHERE `EstadoId` = 1
                  AND `FechaApertura` < DATE_SUB(UTC_TIMESTAMP(6), INTERVAL 24 HOUR);");

            migrationBuilder.Sql(@"
                UPDATE `CajaDeclaracionesMetodos` d
                INNER JOIN `CatalogoMetodosPago` cp ON cp.`Id` = d.`MetodoPagoId`
                INNER JOIN `Monedas` m ON m.`Id` = cp.`GrupoMoneda`
                LEFT JOIN (
                    SELECT r.`CajaDiariaId`, dp.`MetodoPagoId`,
                           SUM(CASE WHEN dp.`Anulado` = 0 THEN dp.`EquivalenteAbonadoBase` ELSE 0 END) AS EsperadoBase
                    FROM `RecibosFacturas` r
                    INNER JOIN `DetallesPago` dp ON dp.`ReciboFacturaId` = r.`Id`
                    WHERE r.`CajaDiariaId` IS NOT NULL
                    GROUP BY r.`CajaDiariaId`, dp.`MetodoPagoId`
                ) pagos ON pagos.`CajaDiariaId` = d.`CajaDiariaId` AND pagos.`MetodoPagoId` = d.`MetodoPagoId`
                SET d.`GrupoMoneda` = cp.`GrupoMoneda`,
                    d.`MonedaCodigo` = m.`Codigo`,
                    d.`CategoriaBolsillo` = CASE
                        WHEN LOWER(CONCAT(cp.`Valor`, ' ', cp.`Nombre`)) LIKE '%efectivo%' THEN 'EFECTIVO_FISICO'
                        ELSE 'BANCO_DIVISA'
                    END,
                    d.`MontoEsperadoBaseUsd` = COALESCE(pagos.EsperadoBase, 0),
                    d.`MontoDeclaradoBaseUsd` = COALESCE(pagos.EsperadoBase, 0) + d.`DiferenciaBase`;");

            // TiDB reporta error de sintaxis al evaluar Codigo = 'VES' dentro del CASE
            // del UPDATE multi-tabla. La clasificación VES se realiza por separado.
            migrationBuilder.Sql(@"
                UPDATE `CajaDeclaracionesMetodos` d
                INNER JOIN `CatalogoMetodosPago` cp ON cp.`Id` = d.`MetodoPagoId`
                INNER JOIN `Monedas` m ON m.`Id` = cp.`GrupoMoneda`
                SET d.`CategoriaBolsillo` = 'BANCO_VES'
                WHERE m.`Codigo` LIKE 'VES'
                  AND LOWER(CONCAT(cp.`Valor`, ' ', cp.`Nombre`)) NOT LIKE '%efectivo%';");

            EnsureIndex(migrationBuilder, "CajasDiarias", "IX_CajasDiarias_FechaOperativa",
                "`FechaOperativa`", "stmtIndexCajaFechaOperativa");
            EnsureIndex(migrationBuilder, "CajasDiarias", "IX_CajasDiarias_UsuarioIdentityId_FechaOperativa",
                "`UsuarioIdentityId`, `FechaOperativa`", "stmtIndexCajaUsuarioFecha");
            EnsureIndex(migrationBuilder, "CajasDiarias", "IX_CajasDiarias_SedeId",
                "`SedeId`", "stmtIndexCajaSede");

            // Se resuelven los nombres físicos desde information_schema y se califican
            // con la base activa. Esto evita discrepancias por casing entre ambientes.
            EnsureForeignKey(migrationBuilder,
                "CajasDiarias", "Sedes",
                "FK_CajasDiarias_Sedes_SedeId",
                "SedeId", "Id",
                "stmtFkCajaSede");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE `CajasDiarias` SET `EstadoId` = 2 WHERE `EstadoId` = 4;");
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

        private static void EnsureColumn(
            MigrationBuilder migrationBuilder,
            string tableName,
            string columnName,
            string columnDefinition,
            string statementName)
        {
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_schema = DATABASE();
                  SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @column_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(COLUMN_NAME) = LOWER('{1}')
                  );
                  SET @ddl = IF(
                      @target_table IS NOT NULL AND @column_exists = 0,
                      CONCAT(
                          'ALTER TABLE `', REPLACE(@target_schema, '`', '``'), '`.`',
                          REPLACE(@target_table, '`', '``'), '` ADD COLUMN `',
                          '{1}', '` {2}'
                      ),
                      'SELECT 1'
                  );
                  PREPARE {3} FROM @ddl;
                  EXECUTE {3};
                  DEALLOCATE PREPARE {3};",
                EscapeSqlLiteral(tableName),
                EscapeSqlLiteral(columnName),
                EscapeSqlLiteral(columnDefinition),
                statementName);

            migrationBuilder.Sql(sql);
        }

        private static void EnsureIndex(
            MigrationBuilder migrationBuilder,
            string tableName,
            string indexName,
            string columnsSql,
            string statementName)
        {
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_schema = DATABASE();
                  SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @index_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.STATISTICS
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(INDEX_NAME) = LOWER('{1}')
                  );
                  SET @ddl = IF(
                      @target_table IS NOT NULL AND @index_exists = 0,
                      CONCAT(
                          'ALTER TABLE `', REPLACE(@target_schema, '`', '``'), '`.`',
                          REPLACE(@target_table, '`', '``'), '` ADD INDEX `',
                          '{1}', '` ({2})'
                      ),
                      'SELECT 1'
                  );
                  PREPARE {3} FROM @ddl;
                  EXECUTE {3};
                  DEALLOCATE PREPARE {3};",
                EscapeSqlLiteral(tableName),
                EscapeSqlLiteral(indexName),
                columnsSql,
                statementName);

            migrationBuilder.Sql(sql);
        }

        private static void EnsureForeignKey(
            MigrationBuilder migrationBuilder,
            string dependentTable,
            string principalTable,
            string constraintName,
            string dependentColumn,
            string principalColumn,
            string statementName)
        {
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_schema = DATABASE();
                  SET @dependent_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @principal_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{1}')
                      LIMIT 1
                  );
                  SET @fk_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.KEY_COLUMN_USAGE
                      WHERE CONSTRAINT_SCHEMA = @target_schema
                        AND TABLE_SCHEMA = @target_schema
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(CONSTRAINT_NAME) = LOWER('{2}')
                  );
                  SET @ddl = IF(
                      @dependent_table IS NOT NULL
                          AND @principal_table IS NOT NULL
                          AND @fk_exists = 0,
                      CONCAT(
                          'ALTER TABLE `', REPLACE(@target_schema, '`', '``'), '`.`',
                          REPLACE(@dependent_table, '`', '``'), '` ADD CONSTRAINT `',
                          '{2}', '` FOREIGN KEY (`{3}`) REFERENCES `',
                          REPLACE(@target_schema, '`', '``'), '`.`',
                          REPLACE(@principal_table, '`', '``'), '` (`{4}`) ON DELETE RESTRICT'
                      ),
                      'SELECT 1'
                  );
                  PREPARE {5} FROM @ddl;
                  EXECUTE {5};
                  DEALLOCATE PREPARE {5};",
                EscapeSqlLiteral(dependentTable),
                EscapeSqlLiteral(principalTable),
                EscapeSqlLiteral(constraintName),
                EscapeSqlLiteral(dependentColumn),
                EscapeSqlLiteral(principalColumn),
                statementName);

            migrationBuilder.Sql(sql);
        }

        private static string EscapeSqlLiteral(string value) =>
            value.Replace("'", "''", System.StringComparison.Ordinal);
    }
}
