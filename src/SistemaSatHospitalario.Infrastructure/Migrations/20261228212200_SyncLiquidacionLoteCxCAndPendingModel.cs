using System.Globalization;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SistemaSatHospitalario.Infrastructure.Migrations
{
    public partial class SyncLiquidacionLoteCxCAndPendingModel : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            EnsureTable(
                migrationBuilder,
                "LiquidacionesLoteCxC",
                @"CREATE TABLE LiquidacionesLoteCxC (
                    Id char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                    CodigoLote varchar(40) NOT NULL,
                    FechaLiquidacion datetime(6) NOT NULL,
                    TipoAgrupacion varchar(30) NOT NULL DEFAULT 'PACIENTE',
                    NombrePagador varchar(200) NOT NULL,
                    IdentificacionPagador varchar(50) NOT NULL DEFAULT '',
                    ConvenioId int NULL,
                    EsTasaFija tinyint(1) NOT NULL DEFAULT 0,
                    MontoTotalAplicadoUSD decimal(18,2) NOT NULL DEFAULT 0.00,
                    MontoTotalAplicadoBs decimal(18,2) NOT NULL DEFAULT 0.00,
                    CantidadCuentas int NOT NULL DEFAULT 0,
                    ReferenciaPrincipal varchar(150) NULL,
                    Observaciones varchar(500) NULL,
                    UsuarioId char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                    Anulado tinyint(1) NOT NULL DEFAULT 0,
                    FechaAnulacion datetime(6) NULL,
                    UsuarioAnulacionId char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                    MotivoAnulacion varchar(500) NULL,
                    PRIMARY KEY (Id),
                    UNIQUE KEY IX_LiquidacionesLoteCxC_CodigoLote (CodigoLote)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;",
                "stmtCreateLoteCxc");

            EnsureTable(
                migrationBuilder,
                "LiquidacionesLoteInstrumentos",
                @"CREATE TABLE LiquidacionesLoteInstrumentos (
                    Id char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                    LiquidacionLoteId char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                    MetodoPagoId char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                    MetodoPagoNombre varchar(120) NOT NULL,
                    GrupoMoneda int NOT NULL DEFAULT 1,
                    ReferenciaBancaria varchar(150) NOT NULL DEFAULT 'S/R',
                    MontoOriginal decimal(18,2) NOT NULL DEFAULT 0.00,
                    EquivalenteUSD decimal(18,2) NOT NULL DEFAULT 0.00,
                    TasaCambioAplicada decimal(18,4) NOT NULL DEFAULT 1.0000,
                    PRIMARY KEY (Id),
                    KEY IX_LiquidacionesLoteInstrumentos_LiquidacionLoteId (LiquidacionLoteId)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;",
                "stmtCreateLoteInstrumentos");

            EnsureColumn(
                migrationBuilder,
                "DetallesPago",
                "LiquidacionLoteId",
                "char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL",
                "stmtAddLotePago");

            EnsureColumn(
                migrationBuilder,
                "OrdenesImagenes",
                "DetalleServicioId",
                "char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL",
                "stmtAddDetalleImagen");

            EnsureColumn(
                migrationBuilder,
                "Insumos",
                "StockMinimo",
                "decimal(18,4) NOT NULL DEFAULT 0.0000",
                "stmtAddStockMinimo");

            // Normaliza todas las columnas Guid antes de crear las FK; preserva valores y nulabilidad.
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteCxC", "Id", false, "stmtGuidLoteId");
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteCxC", "UsuarioId", true, "stmtGuidLoteUsuario");
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteCxC", "UsuarioAnulacionId", true, "stmtGuidLoteAnulacion");
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteInstrumentos", "Id", false, "stmtGuidLoteInstrumentoId");
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteInstrumentos", "LiquidacionLoteId", false, "stmtGuidLoteInstrumentoFk");
            EnsureGuidCollation(migrationBuilder, "LiquidacionesLoteInstrumentos", "MetodoPagoId", true, "stmtGuidMetodoPago");
            EnsureGuidCollation(migrationBuilder, "DetallesPago", "LiquidacionLoteId", true, "stmtGuidDetallePagoLote");
            EnsureGuidCollation(migrationBuilder, "OrdenesImagenes", "DetalleServicioId", true, "stmtGuidOrdenImagenDetalle");

            EnsureIndex(
                migrationBuilder,
                "LiquidacionesLoteCxC",
                "IX_LiquidacionesLoteCxC_CodigoLote",
                "CodigoLote",
                true,
                "stmtIndexLoteCodigo");

            EnsureIndex(
                migrationBuilder,
                "LiquidacionesLoteInstrumentos",
                "IX_LiquidacionesLoteInstrumentos_LiquidacionLoteId",
                "LiquidacionLoteId",
                false,
                "stmtIndexLoteInstrumento");

            EnsureIndex(
                migrationBuilder,
                "DetallesPago",
                "IX_DetallesPago_LiquidacionLoteId",
                "LiquidacionLoteId",
                false,
                "stmtIndexDetallePagoLote");

            EnsureIndex(
                migrationBuilder,
                "OrdenesImagenes",
                "IX_OrdenesImagenes_DetalleServicioId",
                "DetalleServicioId",
                false,
                "stmtIndexOrdenImagenDetalle");

            EnsureForeignKey(
                migrationBuilder,
                "LiquidacionesLoteInstrumentos",
                "LiquidacionesLoteCxC",
                "FK_LoteInstrumentos_LiquidacionLoteCxC",
                "LiquidacionLoteId",
                "Id",
                "CASCADE",
                "stmtFkLoteInstrumento");

            EnsureForeignKey(
                migrationBuilder,
                "DetallesPago",
                "LiquidacionesLoteCxC",
                "FK_DetallesPago_LiquidacionesLoteCxC_LiquidacionLoteId",
                "LiquidacionLoteId",
                "Id",
                "SET NULL",
                "stmtFkDetallePagoLote");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Esta migración también adopta tablas que pudieron contener datos antes de su registro en EF.
            // No se eliminan tablas ni columnas automáticamente para evitar pérdida de datos al revertir.
        }

        private static void EnsureTable(
            MigrationBuilder migrationBuilder,
            string tableName,
            string createStatement,
            string statementName)
        {
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @ddl = IF(
                      @target_table IS NULL,
                      '{1}',
                      'SELECT 1'
                  );
                  PREPARE {2} FROM @ddl;
                  EXECUTE {2};
                  DEALLOCATE PREPARE {2};",
                EscapeSqlLiteral(tableName),
                EscapeSqlLiteral(createStatement),
                statementName);

            migrationBuilder.Sql(sql);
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
                @"SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @column_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(COLUMN_NAME) = LOWER('{1}')
                  );
                  SET @ddl = IF(
                      @target_table IS NOT NULL AND @column_exists = 0,
                      CONCAT('ALTER TABLE ', @target_table, ' ADD COLUMN {1} {2}'),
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

        private static void EnsureGuidCollation(
            MigrationBuilder migrationBuilder,
            string tableName,
            string columnName,
            bool nullable,
            string statementName)
        {
            var nullability = nullable ? " NULL" : " NOT NULL";
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @target_column = (
                      SELECT COLUMN_NAME
                      FROM information_schema.COLUMNS
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(COLUMN_NAME) = LOWER('{1}')
                      LIMIT 1
                  );
                  SET @ddl = IF(
                      @target_table IS NOT NULL AND @target_column IS NOT NULL,
                      CONCAT(
                          'ALTER TABLE ', @target_table,
                          ' MODIFY COLUMN ', @target_column,
                          ' char(36) CHARACTER SET ascii COLLATE ascii_general_ci{2}'
                      ),
                      'SELECT 1'
                  );
                  PREPARE {3} FROM @ddl;
                  EXECUTE {3};
                  DEALLOCATE PREPARE {3};",
                EscapeSqlLiteral(tableName),
                EscapeSqlLiteral(columnName),
                nullability,
                statementName);

            migrationBuilder.Sql(sql);
        }

        private static void EnsureIndex(
            MigrationBuilder migrationBuilder,
            string tableName,
            string indexName,
            string columnName,
            bool unique,
            string statementName)
        {
            var indexKind = unique ? "UNIQUE INDEX" : "INDEX";
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @target_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @index_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.STATISTICS
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(INDEX_NAME) = LOWER('{1}')
                  );
                  SET @ddl = IF(
                      @target_table IS NOT NULL AND @index_exists = 0,
                      CONCAT('ALTER TABLE ', @target_table, ' ADD {2} {1} ({3})'),
                      'SELECT 1'
                  );
                  PREPARE {4} FROM @ddl;
                  EXECUTE {4};
                  DEALLOCATE PREPARE {4};",
                EscapeSqlLiteral(tableName),
                EscapeSqlLiteral(indexName),
                indexKind,
                EscapeSqlLiteral(columnName),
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
            string onDelete,
            string statementName)
        {
            var sql = string.Format(
                CultureInfo.InvariantCulture,
                @"SET @dependent_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                      LIMIT 1
                  );
                  SET @principal_table = (
                      SELECT TABLE_NAME
                      FROM information_schema.TABLES
                      WHERE TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{1}')
                      LIMIT 1
                  );
                  SET @fk_exists = (
                      SELECT COUNT(*)
                      FROM information_schema.KEY_COLUMN_USAGE
                      WHERE CONSTRAINT_SCHEMA = DATABASE()
                        AND REFERENCED_TABLE_SCHEMA = DATABASE()
                        AND LOWER(TABLE_NAME) = LOWER('{0}')
                        AND LOWER(COLUMN_NAME) = LOWER('{3}')
                        AND LOWER(REFERENCED_TABLE_NAME) = LOWER('{1}')
                        AND LOWER(REFERENCED_COLUMN_NAME) = LOWER('{4}')
                  );
                  SET @ddl = IF(
                      @dependent_table IS NOT NULL
                          AND @principal_table IS NOT NULL
                          AND @fk_exists = 0,
                      CONCAT(
                          'ALTER TABLE ', @dependent_table,
                          ' ADD CONSTRAINT {2} FOREIGN KEY ({3})',
                          ' REFERENCES ', @principal_table, ' ({4})',
                          ' ON DELETE {5}'
                      ),
                      'SELECT 1'
                  );
                  PREPARE {6} FROM @ddl;
                  EXECUTE {6};
                  DEALLOCATE PREPARE {6};",
                EscapeSqlLiteral(dependentTable),
                EscapeSqlLiteral(principalTable),
                EscapeSqlLiteral(constraintName),
                EscapeSqlLiteral(dependentColumn),
                EscapeSqlLiteral(principalColumn),
                onDelete,
                statementName);

            migrationBuilder.Sql(sql);
        }

        private static string EscapeSqlLiteral(string value) =>
            value.Replace("'", "''", StringComparison.Ordinal);
    }
}
