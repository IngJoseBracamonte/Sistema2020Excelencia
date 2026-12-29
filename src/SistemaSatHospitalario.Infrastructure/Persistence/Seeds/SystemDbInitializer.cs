using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Seeds
{
    public class SystemDbInitializer : IDatabaseInitializer
    {
        private readonly SatHospitalarioDbContext _context;
        private readonly ILogger<SystemDbInitializer> _logger;

        public SystemDbInitializer(
            SatHospitalarioDbContext context,
            ILogger<SystemDbInitializer> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task InitializeAsync()
        {
            try
            {
                if (_context.Database.IsRelational())
                {
                    await EnsureSessionPolicyAndBaselineMigrationsAsync();

                    try
                    {
                        _logger.LogInformation("Aplicando migraciones pendientes...");
                        // Aplica automáticamente cualquier cambio del ModelBuilder a la BD física
                        await _context.Database.MigrateAsync();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Aviso durante la aplicación de migraciones EF Core: {Message}", ex.InnerException?.Message ?? ex.Message);
                    }
                }

                await RemediateLegacyColumnsAsync();

                _logger.LogInformation("Verificando datos iniciales (Seeds)...");
                await SeedConfiguracionAsync();
                await SeedTasaCambioAsync();
                await EnsureCatalogoMetodosPagoGuardiaAsync();
                await NormalizeAuditLogsAsync();
                await SeedCategoriasInsumoAsync();
                await ConsolidarCuentasPorCobrarDuplicadasAsync();
                await EnsureQuirofanosBaseAsync();
                await EnsureTraumashockEmergenciaAsync();
                // Invoca aquí solo los seeds que NO tengas en HasData()

                _logger.LogInformation("Base de datos inicializada correctamente.");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Ocurrió un error inicializando la base de datos.", ex);
            }
        }

        private async Task EnsureDatabaseExistsAsync(string connStr)
        {
            var builder = new MySqlConnectionStringBuilder(connStr);
            var databaseName = builder.Database;

            if (string.IsNullOrWhiteSpace(databaseName) || !System.Text.RegularExpressions.Regex.IsMatch(databaseName, @"^[a-zA-Z0-9_]+$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(250)))
            {
                return;
            }

            try
            {
                builder.Database = null; 
                var serverConnStr = builder.ConnectionString;

                using var connection = new MySqlConnection(serverConnStr);
                await connection.OpenAsync();

                const string defaultDbCreateSql = "CREATE DATABASE IF NOT EXISTS `SatHospitalario` CHARACTER SET utf8mb4;";
                const string testingDbCreateSql = "CREATE DATABASE IF NOT EXISTS `SatHospitalario_Testing` CHARACTER SET utf8mb4;";

                using var cmd = connection.CreateCommand();
                if (string.Equals(databaseName, "SatHospitalario_Testing", StringComparison.OrdinalIgnoreCase))
                {
                    cmd.CommandText = testingDbCreateSql; // NOSONAR
                }
                else
                {
                    cmd.CommandText = defaultDbCreateSql; // NOSONAR
                }
                await cmd.ExecuteNonQueryAsync();
                
                _logger.LogInformation("Base de datos `{DatabaseName}` verificada/creada exitosamente.", databaseName);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante la verificación/creación de la base de datos `{DatabaseName}`.", databaseName);
            }
        }

        private async Task EnsureSessionPolicyAndBaselineMigrationsAsync()
        {
            if (!_context.Database.IsMySql()) return;

            try
            {
                var connStr = _context.Database.GetConnectionString();
                if (!string.IsNullOrWhiteSpace(connStr))
                {
                    await EnsureDatabaseExistsAsync(connStr);
                }

                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open)
                {
                    await connection.OpenAsync();
                }

                // 1. Session-Scoped Policy Bypass (Pomelo / Aiven / Managed MySQL: sql_require_primary_key = 0)
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SET SESSION sql_require_primary_key = 0;";
                    await cmd.ExecuteNonQueryAsync();
                }

                // 2. Garantizar que la tabla __EFMigrationsHistory exista antes de cualquier validación
                using (var cmdHist = connection.CreateCommand())
                {
                    cmdHist.CommandText = @"
                        CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
                            `MigrationId` varchar(150) NOT NULL,
                            `ProductVersion` varchar(32) NOT NULL,
                            PRIMARY KEY (`MigrationId`)
                        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;";
                    await cmdHist.ExecuteNonQueryAsync();
                }

                // 3. Conciliación defensiva de migraciones base si los artefactos físicos ya existen en la base de datos
                async Task SyncMigrationIfItemExistsAsync(string checkSql, string migrationId)
                {
                    try
                    {
                        using var checkCmd = connection.CreateCommand();
                        checkCmd.CommandText = checkSql;
                        var exists = Convert.ToInt32(await checkCmd.ExecuteScalarAsync()) > 0;
                        if (exists)
                        {
                            using var insertCmd = connection.CreateCommand();
                            insertCmd.CommandText = "INSERT IGNORE INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES (@migId, '9.0.2');";
                            var param = insertCmd.CreateParameter();
                            param.ParameterName = "@migId";
                            param.Value = migrationId;
                            insertCmd.Parameters.Add(param);
                            await insertCmd.ExecuteNonQueryAsync();
                        }
                    }
                    catch (Exception exSync)
                    {
                        _logger.LogWarning(exSync, "Aviso sincronizando migración baseline {MigrationId}", migrationId);
                    }
                }

                // Conciliación Migración Inicial (20260911160227_NombreDeLaMigracion)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('AbonosRecibos');",
                    "20260911160227_NombreDeLaMigracion");

                // Conciliación IVA y Retenciones en OrdenesCompraInventario (20260925050343_AddIvaAndRetencionesToOrdenCompraInventario)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('OrdenesCompraInventario') AND LOWER(COLUMN_NAME) = LOWER('MontoBaseImponibleUSD');",
                    "20260925050343_AddIvaAndRetencionesToOrdenCompraInventario");

                // Conciliación TasaCambio en OrdenesCompraInventario (20260928173433_AddTasaCambioToOrdenCompraInventario)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('OrdenesCompraInventario') AND LOWER(COLUMN_NAME) = LOWER('TasaCambio');",
                    "20260928173433_AddTasaCambioToOrdenCompraInventario");

                // Conciliación PorcentajeRetencionIva en Proveedores (20260928180607_AddPorcentajeRetencionIvaToProveedor)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('Proveedores') AND LOWER(COLUMN_NAME) = LOWER('PorcentajeRetencionIva');",
                    "20260928180607_AddPorcentajeRetencionIvaToProveedor");

                // Conciliación MostrarEnCompromiso y MontoDescuentoUSD (20261013181342_AddMostrarEnCompromisoAndMontoDescuento)
                await SyncMigrationIfItemExistsAsync(
                    @"SELECT IF(
                        EXISTS (SELECT 1 FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = DATABASE()
                                  AND LOWER(TABLE_NAME) = LOWER('ServiciosClinicos')
                                  AND LOWER(COLUMN_NAME) = LOWER('MostrarEnCompromiso'))
                        AND EXISTS (SELECT 1 FROM information_schema.COLUMNS
                                    WHERE TABLE_SCHEMA = DATABASE()
                                      AND LOWER(TABLE_NAME) = LOWER('OrdenesCompraInventario')
                                      AND LOWER(COLUMN_NAME) = LOWER('MontoDescuentoUSD')),
                        1, 0);",
                    "20261013181342_AddMostrarEnCompromisoAndMontoDescuento");

                // Conciliación de ResponsableIngreso cuando la tabla ya fue creada por una instalación anterior.
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('ResponsablesIngreso');",
                    "20261018190544_AddResponsableIngresoEntity");

                // Conciliación Anulación Reversible de Pagos Duplicados (20261129001804_AddAnulacionPagosDuplicados3FN)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND LOWER(TABLE_NAME) = LOWER('DetallesPago') AND LOWER(COLUMN_NAME) = LOWER('Anulado');",
                    "20261129001804_AddAnulacionPagosDuplicados3FN");

                // AddTipoIngresoToSede debe quedar registrada solamente después de completar índice y FK.
                try
                {
                    async Task<int> ScalarIntAsync(string sql)
                    {
                        using var command = connection.CreateCommand();
                        command.CommandText = sql;
                        return Convert.ToInt32(await command.ExecuteScalarAsync());
                    }

                    async Task ExecuteAsync(string sql)
                    {
                        using var command = connection.CreateCommand();
                        command.CommandText = sql;
                        await command.ExecuteNonQueryAsync();
                    }

                    var sedeColumnExists = await ScalarIntAsync(@"
                        SELECT COUNT(*) FROM information_schema.COLUMNS
                        WHERE TABLE_SCHEMA = DATABASE()
                          AND LOWER(TABLE_NAME) = LOWER('Sedes')
                          AND LOWER(COLUMN_NAME) = LOWER('TipoIngresoId');") > 0;
                    var tiposIngresoTableExists = await ScalarIntAsync(@"
                        SELECT COUNT(*) FROM information_schema.TABLES
                        WHERE TABLE_SCHEMA = DATABASE()
                          AND LOWER(TABLE_NAME) = LOWER('TiposIngreso');") > 0;
                    var seedTypesExist = tiposIngresoTableExists &&
                        await ScalarIntAsync("SELECT COUNT(*) FROM TiposIngreso WHERE Id IN (3, 4, 5);") == 3;

                    if (sedeColumnExists && seedTypesExist)
                    {
                        await ExecuteAsync(@"
                            UPDATE Sedes SET TipoIngresoId = 4
                            WHERE Id = '10000000-0000-0000-0000-000000000002' AND TipoIngresoId IS NULL;");
                        await ExecuteAsync(@"
                            UPDATE Sedes SET TipoIngresoId = 3
                            WHERE Id = '10000000-0000-0000-0000-000000000003' AND TipoIngresoId IS NULL;");
                        await ExecuteAsync(@"
                            UPDATE Sedes SET TipoIngresoId = 5
                            WHERE Id = '10000000-0000-0000-0000-000000000004' AND TipoIngresoId IS NULL;");

                        var indexExists = await ScalarIntAsync(@"
                            SELECT COUNT(*) FROM information_schema.STATISTICS
                            WHERE TABLE_SCHEMA = DATABASE()
                              AND LOWER(TABLE_NAME) = LOWER('Sedes')
                              AND LOWER(INDEX_NAME) = LOWER('IX_Sedes_TipoIngresoId');") > 0;
                        if (!indexExists)
                        {
                            await ExecuteAsync("ALTER TABLE Sedes ADD INDEX IX_Sedes_TipoIngresoId (TipoIngresoId);");
                        }

                        var foreignKeyExists = await ScalarIntAsync(@"
                            SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
                            WHERE CONSTRAINT_SCHEMA = DATABASE()
                              AND LOWER(TABLE_NAME) = LOWER('Sedes')
                              AND LOWER(CONSTRAINT_NAME) = LOWER('FK_Sedes_TiposIngreso_TipoIngresoId')
                              AND CONSTRAINT_TYPE = 'FOREIGN KEY';") > 0;
                        if (!foreignKeyExists)
                        {
                            var orphanSedeTypes = await ScalarIntAsync(@"
                                SELECT COUNT(*)
                                FROM Sedes s
                                LEFT JOIN TiposIngreso ti ON ti.Id = s.TipoIngresoId
                                WHERE s.TipoIngresoId IS NOT NULL AND ti.Id IS NULL;");

                            if (orphanSedeTypes == 0)
                            {
                                await ExecuteAsync(@"
                                    ALTER TABLE Sedes
                                    ADD CONSTRAINT FK_Sedes_TiposIngreso_TipoIngresoId
                                    FOREIGN KEY (TipoIngresoId) REFERENCES TiposIngreso (Id)
                                    ON DELETE RESTRICT;");
                                foreignKeyExists = true;
                            }
                        }

                        if (foreignKeyExists)
                        {
                            await ExecuteAsync(@"
                                INSERT IGNORE INTO __EFMigrationsHistory (MigrationId, ProductVersion)
                                VALUES ('20261126022000_AddTipoIngresoToSede', '9.0.2');");
                        }
                        else
                        {
                            _logger.LogWarning(
                                "No se registró AddTipoIngresoToSede porque Sedes contiene TipoIngresoId sin correspondencia en TiposIngreso.");
                        }
                    }
                }
                catch (Exception exTipoIngreso)
                {
                    _logger.LogWarning(exTipoIngreso,
                        "Aviso conciliando esquema e historial de AddTipoIngresoToSede.");
                }

                await EnsureReversibleInventoryConsumptionSchemaAsync(connection);

                _logger.LogInformation("✅ Política de sesión y conciliación de migraciones base ejecutadas correctamente.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante la preparación de la sesión o conciliación de migraciones base: {Message}", ex.InnerException?.Message ?? ex.Message);
            }
        }

        /// <summary>
        /// Repairs the reversible-consumption schema before EF starts querying it.
        /// This is intentionally idempotent because an older deployment may have recorded
        /// the migration in __EFMigrationsHistory even though a previous DDL attempt only
        /// added part of its columns or indexes.
        /// </summary>
        private async Task EnsureReversibleInventoryConsumptionSchemaAsync(System.Data.Common.DbConnection connection)
        {
            try
            {
                async Task<int> ScalarIntAsync(string sql, params (string Name, object Value)[] parameters)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = sql;
                    foreach (var (name, value) in parameters)
                    {
                        var parameter = command.CreateParameter();
                        parameter.ParameterName = name;
                        parameter.Value = value;
                        command.Parameters.Add(parameter);
                    }

                    return Convert.ToInt32(await command.ExecuteScalarAsync());
                }

                async Task ExecuteAsync(string sql)
                {
                    using var command = connection.CreateCommand();
                    command.CommandText = sql;
                    await command.ExecuteNonQueryAsync();
                }

                async Task<bool> TableExistsAsync() =>
                    await ScalarIntAsync(
                        @"SELECT COUNT(*) FROM information_schema.TABLES
                          WHERE TABLE_SCHEMA = DATABASE()
                            AND LOWER(TABLE_NAME) = LOWER('ConsumosServiciosRealizados');") > 0;

                async Task<bool> ColumnExistsAsync(string columnName) =>
                    await ScalarIntAsync(
                        @"SELECT COUNT(*) FROM information_schema.COLUMNS
                          WHERE TABLE_SCHEMA = DATABASE()
                            AND LOWER(TABLE_NAME) = LOWER('ConsumosServiciosRealizados')
                            AND LOWER(COLUMN_NAME) = LOWER(@columnName);",
                        ("@columnName", columnName)) > 0;

                async Task<bool> IndexExistsAsync(string indexName) =>
                    await ScalarIntAsync(
                        @"SELECT COUNT(*) FROM information_schema.STATISTICS
                          WHERE TABLE_SCHEMA = DATABASE()
                            AND LOWER(TABLE_NAME) = LOWER('ConsumosServiciosRealizados')
                            AND LOWER(INDEX_NAME) = LOWER(@indexName);",
                        ("@indexName", indexName)) > 0;

                async Task EnsureColumnAsync(string columnName, string ddl)
                {
                    if (await ColumnExistsAsync(columnName))
                        return;

                    try
                    {
                        await ExecuteAsync(ddl);
                    }
                    catch (Exception ex)
                    {
                        // Multiple API instances can start together. Accept a concurrent
                        // repair only when the column is now physically present.
                        if (!await ColumnExistsAsync(columnName))
                            throw;

                        _logger.LogDebug(ex, "La columna {ColumnName} fue creada concurrentemente.", columnName);
                    }
                }

                async Task EnsureIndexAsync(string indexName, string ddl)
                {
                    if (await IndexExistsAsync(indexName))
                        return;

                    try
                    {
                        await ExecuteAsync(ddl);
                    }
                    catch (Exception ex)
                    {
                        if (!await IndexExistsAsync(indexName))
                            throw;

                        _logger.LogDebug(ex, "El índice {IndexName} fue creado concurrentemente.", indexName);
                    }
                }

                if (!await TableExistsAsync())
                    return;

                await EnsureColumnAsync(
                    "SedeId",
                    "ALTER TABLE `ConsumosServiciosRealizados` ADD COLUMN `SedeId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL;");
                await EnsureColumnAsync(
                    "FechaReversion",
                    "ALTER TABLE `ConsumosServiciosRealizados` ADD COLUMN `FechaReversion` datetime(6) NULL DEFAULT NULL;");

                if (!await ColumnExistsAsync("DetalleServicioCuentaId"))
                {
                    _logger.LogWarning(
                        "No se pudo completar la reparación de ConsumosServiciosRealizados: falta DetalleServicioCuentaId.");
                    return;
                }

                await EnsureIndexAsync(
                    "IX_ConsumosServiciosRealizados_SedeId",
                    "ALTER TABLE `ConsumosServiciosRealizados` ADD INDEX `IX_ConsumosServiciosRealizados_SedeId` (`SedeId`);");
                await EnsureIndexAsync(
                    "IX_ConsumosServ_Detalle_FechaRev",
                    "ALTER TABLE `ConsumosServiciosRealizados` ADD INDEX `IX_ConsumosServ_Detalle_FechaRev` (`DetalleServicioCuentaId`, `FechaReversion`);");

                var schemaReady =
                    await ColumnExistsAsync("SedeId") &&
                    await ColumnExistsAsync("FechaReversion") &&
                    await IndexExistsAsync("IX_ConsumosServiciosRealizados_SedeId") &&
                    await IndexExistsAsync("IX_ConsumosServ_Detalle_FechaRev");

                if (!schemaReady)
                {
                    _logger.LogWarning(
                        "El esquema de ConsumosServiciosRealizados sigue incompleto; EF Core intentará aplicar la migración oficial.");
                    return;
                }

                await ExecuteAsync(@"
                    INSERT IGNORE INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
                    VALUES ('20261224230000_AddReversibleInventoryConsumption', '9.0.2');");

                _logger.LogInformation(
                    "Esquema de reversión de consumos de inventario verificado y sincronizado.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Aviso al reparar el esquema de reversión de consumos de inventario: {Message}",
                    ex.InnerException?.Message ?? ex.Message);
            }
        }

        private static readonly string[] LegacyColumnStatements = new[]
        {
            "ALTER TABLE DetallesServicioCuenta MODIFY COLUMN TipoServicio longtext NULL DEFAULT NULL, MODIFY COLUMN UsuarioCarga longtext NULL DEFAULT NULL, MODIFY COLUMN UsuarioTecnico longtext NULL DEFAULT NULL, MODIFY COLUMN CategoriaHonorario longtext NULL DEFAULT NULL;",
            "ALTER TABLE Insumos MODIFY COLUMN UnidadMedidaBase varchar(20) NULL DEFAULT NULL;",
            "ALTER TABLE CuentasServicios MODIFY COLUMN UsuarioCarga longtext NULL DEFAULT NULL, MODIFY COLUMN Estado longtext NULL DEFAULT NULL, MODIFY COLUMN TipoIngreso longtext NULL DEFAULT NULL;",
            "ALTER TABLE OrdenesImagenes MODIFY COLUMN PacienteNombre longtext NULL DEFAULT NULL, MODIFY COLUMN Estado varchar(50) NULL DEFAULT 'Pendiente';",
            "ALTER TABLE OrdenesCirugia MODIFY COLUMN UsuarioCreacion longtext NULL DEFAULT NULL, MODIFY COLUMN Estado longtext NULL DEFAULT NULL;",
            "ALTER TABLE RecibosFacturas MODIFY COLUMN EstadoFiscal longtext NULL DEFAULT NULL;",
            "ALTER TABLE CajasDiarias MODIFY COLUMN Estado longtext NULL DEFAULT NULL;",
            "ALTER TABLE CitasMedicas MODIFY COLUMN Estado longtext NULL DEFAULT NULL;",
            "ALTER TABLE CompromisosPago MODIFY COLUMN UsuarioCreacion longtext NULL DEFAULT NULL;",
            "ALTER TABLE CuentasPorCobrar MODIFY COLUMN Estado longtext NULL DEFAULT NULL;",
            "ALTER TABLE OrdenesDeServicio MODIFY COLUMN TipoIngreso longtext NULL DEFAULT NULL;",
            "ALTER TABLE ServiciosClinicos MODIFY COLUMN TipoServicio longtext NULL DEFAULT NULL, MODIFY COLUMN Activo tinyint(1) NOT NULL DEFAULT 1, MODIFY COLUMN Category int NOT NULL DEFAULT 0;",
            "ALTER TABLE MovimientosInsumo MODIFY COLUMN UnidadMedidaOriginal varchar(20) NULL DEFAULT NULL, MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE TriagesEnfermeria MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE ValoracionesFisicas MODIFY COLUMN GlasgowTotal int NULL DEFAULT NULL, MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL, MODIFY COLUMN Alergias longtext NULL DEFAULT NULL, MODIFY COLUMN AccesosVenosos longtext NULL DEFAULT NULL, MODIFY COLUMN Pertenencias longtext NULL DEFAULT NULL, MODIFY COLUMN AntecedentesMedicos longtext NULL DEFAULT NULL;",
            "ALTER TABLE AuditLogs MODIFY COLUMN UserId longtext NULL DEFAULT NULL;",
            "ALTER TABLE DocumentLogs MODIFY COLUMN UserId varchar(100) NULL DEFAULT NULL, MODIFY COLUMN UserName varchar(200) NULL DEFAULT NULL;",
            "ALTER TABLE AuditLogsPrecios MODIFY COLUMN UsuarioOperador varchar(100) NULL DEFAULT NULL, MODIFY COLUMN AutorizadoPor varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE CajasDiarias MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL, MODIFY COLUMN NombreUsuario longtext NULL DEFAULT NULL;",
            "ALTER TABLE StocksSede MODIFY COLUMN StockActual decimal(18,4) NOT NULL DEFAULT 0.0000;",
            "ALTER TABLE CirugiaLogs MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;",
            "ALTER TABLE HistorialesLimpiezasCamas MODIFY COLUMN UsuarioInicio longtext NULL DEFAULT NULL;",
            "ALTER TABLE HistorialModificacionCuentas MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE CierresInventario MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE CirugiasObservacionesHistorial MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE HonorariosConfig MODIFY COLUMN UsuarioConfiguro longtext NULL DEFAULT NULL;",
            "ALTER TABLE HonorariosMedicosServicios MODIFY COLUMN UsuarioModifico longtext NULL DEFAULT NULL;",
            "ALTER TABLE HonorariumMappingRules MODIFY COLUMN UsuarioCreo longtext NULL DEFAULT NULL;",
            "ALTER TABLE LogsAsignacionHonorario MODIFY COLUMN UsuarioOperador longtext NULL DEFAULT NULL;",
            "ALTER TABLE PagosProveedores MODIFY COLUMN UsuarioId varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE ReservasTemporales MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;",
            "ALTER TABLE SolicitudesInsumosCirugia MODIFY COLUMN UsuarioSolicitud varchar(100) NULL DEFAULT NULL;",
            "ALTER TABLE TransferenciasReposicionStock MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;",
            "ALTER TABLE PedidosInterSedeDetalles MODIFY COLUMN CantidadDespachada decimal(18,4) NOT NULL DEFAULT 0.0000, MODIFY COLUMN CantidadRecibida decimal(18,4) NOT NULL DEFAULT 0.0000;",
            "ALTER TABLE DetalleServiciosMedicosResponsables MODIFY COLUMN MontoHonorario decimal(18,2) NOT NULL DEFAULT 0.00;",
            "ALTER TABLE Notifications MODIFY COLUMN IsRead tinyint(1) NOT NULL DEFAULT 0;",
            "ALTER TABLE ServiciosInsumoRecetas MODIFY COLUMN UnidadMedidaConsumo varchar(20) NULL DEFAULT NULL;"
        };

        private async Task RemediateLegacyColumnsAsync()
        {
            try
            {
                if (_context.Database.IsMySql())
                {
                    foreach (var sql in LegacyColumnStatements)
                    {
                        try
                        {
                            await _context.Database.ExecuteSqlRawAsync(sql);
                        }
                        catch (Exception exSql)
                        {
                            _logger.LogWarning(exSql, "Aviso remediando columna legacy: {Sql}", sql);
                        }
                    }

                    // Saneamiento de fechas MySQL '0000-00-00 00:00:00' para compatibilidad estricta con DateTime .NET
                    foreach (var statement in MySqlZeroDateSanitizer.SanitizationStatements)
                    {
                        try
                        {
                            await _context.Database.ExecuteSqlRawAsync(statement);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Aviso durante el saneamiento de fecha cero: {Statement}", statement.Trim());
                        }
                    }

                    await EnsureColumnModifiedAsync("PagosProveedores", "MontoAbonadoBs");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "TasaCambio", "20260928173433_AddTasaCambioToOrdenCompraInventario");
                    await EnsureColumnExistsAsync("Proveedores", "PorcentajeRetencionIva", "20260928180607_AddPorcentajeRetencionIvaToProveedor");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "MontoDescuentoUSD", "20261013175500_AddMontoDescuentoToOrdenCompraInventario");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "Anulada");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "FechaAnulacion");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "UsuarioAnulacionId");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "MotivoAnulacion");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "EstadoPrevioAnulacion");
                    await EnsureColumnExistsAsync("MovimientosInsumo", "OrdenCompraId");
                    await EnsureColumnExistsAsync("ServiciosClinicos", "MostrarEnCompromiso");
                    await EnsureColumnExistsAsync("DetallesServicioCuenta", "MostrarEnCompromiso");
                    await EnsureColumnExistsAsync("CuentasPorCobrar", "DiasLiquidar");
                    await EnsureColumnExistsAsync("CuentasPorCobrar", "Cuotas");
                    await EnsureColumnExistsAsync("CuentasPorCobrar", "FechaCompromiso");
                    await EnsureColumnExistsAsync("CuentasPorCobrar", "FechaVencimiento");
                    // TipoIngresoId se administra mediante la migración oficial y su conciliación previa.
                    await EnsureColumnExistsAsync("DetallesPago", "Anulado");
                    await EnsureColumnExistsAsync("DetallesPago", "FechaAnulacion");
                    await EnsureColumnExistsAsync("DetallesPago", "UsuarioAnulacionId");
                    await EnsureColumnExistsAsync("DetallesPago", "MotivoAnulacion");
                    await EnsureColumnExistsAsync("PagosProveedores", "Anulado");
                    await EnsureColumnExistsAsync("PagosProveedores", "FechaAnulacion");
                    await EnsureColumnExistsAsync("PagosProveedores", "UsuarioAnulacionId");
                    await EnsureColumnExistsAsync("PagosProveedores", "MotivoAnulacion");

                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            UPDATE Sedes SET TipoIngresoId = 4 WHERE Id = '10000000-0000-0000-0000-000000000002' AND TipoIngresoId IS NULL;
                            UPDATE Sedes SET TipoIngresoId = 3 WHERE Id = '10000000-0000-0000-0000-000000000003' AND TipoIngresoId IS NULL;
                            UPDATE Sedes SET TipoIngresoId = 5 WHERE Id = '10000000-0000-0000-0000-000000000004' AND TipoIngresoId IS NULL;
                        "); // NOSONAR
                    }
                    catch (Exception exSedeTipo)
                    {
                        _logger.LogWarning(exSedeTipo, "Aviso al sincronizar TipoIngresoId en Sedes seed.");
                    }

                    // Verificación defensiva de la columna GrupoOperacionId
                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @col_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS 
                                WHERE TABLE_SCHEMA = DATABASE() 
                                AND LOWER(TABLE_NAME) = LOWER('TransferenciasReposicionStock')
                                AND LOWER(COLUMN_NAME) = LOWER('GrupoOperacionId'));
                            SET @sql = IF(@col_exists = 0, 
                                'ALTER TABLE TransferenciasReposicionStock ADD COLUMN GrupoOperacionId CHAR(36) NULL DEFAULT NULL, ADD INDEX IX_TransferenciasReposicionStock_GrupoOperacionId (GrupoOperacionId);', 
                                'SELECT 1;');
                            PREPARE stmt FROM @sql;
                            EXECUTE stmt;
                            DEALLOCATE PREPARE stmt;
                        ");
                    }
                    catch (Exception exCol)
                    {
                        _logger.LogWarning(exCol, "Aviso al verificar/agregar columna GrupoOperacionId en TransferenciasReposicionStock.");
                    }

                    // Asegurar tabla ConveniosTasasFijas y FK ConvenioTasaFijaId en CuentasPorCobrar (compatible con casing Linux/Windows)
                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS `ConveniosTasasFijas` (
                                `Id` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                                `ConvenioId` int NOT NULL,
                                `TasaFijaBs` decimal(18,4) NOT NULL,
                                `Vigente` tinyint(1) NOT NULL DEFAULT 1,
                                `FechaInicioVigencia` datetime(6) NOT NULL,
                                `FechaFinVigencia` datetime(6) NULL DEFAULT NULL,
                                `UsuarioConfiguroId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL,
                                PRIMARY KEY (`Id`),
                                KEY `IX_ConveniosTasasFijas_ConvenioId_Vigente` (`ConvenioId`, `Vigente`)
                            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                        ");

                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @cxc_table = (SELECT TABLE_NAME FROM information_schema.TABLES
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'cuentasporcobrar'
                                LIMIT 1);
                            SET @col_cxc_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'cuentasporcobrar'
                                AND LOWER(COLUMN_NAME) = 'conveniotasafijaid');
                            SET @sql_cxc = IF(@cxc_table IS NOT NULL AND @col_cxc_exists = 0,
                                CONCAT('ALTER TABLE `', @cxc_table, '` ADD COLUMN `ConvenioTasaFijaId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL, ADD INDEX `IX_CuentasPorCobrar_ConvenioTasaFijaId` (`ConvenioTasaFijaId`);'),
                                'SELECT 1;');
                            PREPARE stmt_cxc FROM @sql_cxc;
                            EXECUTE stmt_cxc;
                            DEALLOCATE PREPARE stmt_cxc;
                        ");

                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @ord_img_table = (SELECT TABLE_NAME FROM information_schema.TABLES
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'ordenesimagenes'
                                LIMIT 1);
                            SET @col_det_img_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'ordenesimagenes'
                                AND LOWER(COLUMN_NAME) = 'detalleservicioid');
                            SET @sql_ord_img = IF(@ord_img_table IS NOT NULL AND @col_det_img_exists = 0,
                                CONCAT('ALTER TABLE `', @ord_img_table, '` ADD COLUMN `DetalleServicioId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL, ADD INDEX `IX_OrdenesImagenes_DetalleServicioId` (`DetalleServicioId`);'),
                                'SELECT 1;');
                            PREPARE stmt_ord_img FROM @sql_ord_img;
                            EXECUTE stmt_ord_img;
                            DEALLOCATE PREPARE stmt_ord_img;
                        ");
                    }
                    catch (Exception exTasaFija)
                    {
                        _logger.LogWarning(exTasaFija, "Aviso al verificar/crear esquema de ConveniosTasasFijas.");
                    }

                    // Verificación defensiva de la columna StockMinimo en Insumos y sincronización inicial desde Sede Principal
                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @col_stock_min_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'insumos'
                                AND LOWER(COLUMN_NAME) = 'stockminimo');
                            SET @sql_stock_min = IF(@col_stock_min_exists = 0,
                                'ALTER TABLE Insumos ADD COLUMN StockMinimo decimal(18,4) NOT NULL DEFAULT 0.0000;',
                                'SELECT 1;');
                            PREPARE stmt_sm FROM @sql_stock_min;
                            EXECUTE stmt_sm;
                            DEALLOCATE PREPARE stmt_sm;
                        ");

                        await _context.Database.ExecuteSqlRawAsync(@"
                            UPDATE Insumos i
                            INNER JOIN StocksSede ss ON ss.InsumoId = i.Id
                                AND ss.SedeId = '10000000-0000-0000-0000-000000000001'
                            SET i.StockMinimo = ss.StockMinimo
                            WHERE i.StockMinimo = 0
                              AND ss.StockMinimo IS NOT NULL
                              AND ss.StockMinimo > 0;
                        ");
                    }
                    catch (Exception exStockMin)
                    {
                        _logger.LogWarning(exStockMin, "Aviso al verificar/agregar columna StockMinimo en Insumos.");
                    }

                    // Verificación defensiva de tablas de Liquidación Agrupada de CxC y FK en DetallesPago
                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS `LiquidacionesLoteCxC` (
                                `Id` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                                `CodigoLote` varchar(40) NOT NULL,
                                `FechaLiquidacion` datetime(6) NOT NULL,
                                `TipoAgrupacion` varchar(30) NOT NULL DEFAULT 'PACIENTE',
                                `NombrePagador` varchar(200) NOT NULL,
                                `IdentificacionPagador` varchar(50) NOT NULL DEFAULT '',
                                `ConvenioId` int NULL,
                                `EsTasaFija` tinyint(1) NOT NULL DEFAULT 0,
                                `MontoTotalAplicadoUSD` decimal(18,2) NOT NULL DEFAULT 0.00,
                                `MontoTotalAplicadoBs` decimal(18,2) NOT NULL DEFAULT 0.00,
                                `CantidadCuentas` int NOT NULL DEFAULT 0,
                                `ReferenciaPrincipal` varchar(150) NULL,
                                `Observaciones` varchar(500) NULL,
                                `UsuarioId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                                `Anulado` tinyint(1) NOT NULL DEFAULT 0,
                                `FechaAnulacion` datetime(6) NULL,
                                `UsuarioAnulacionId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                                `MotivoAnulacion` varchar(500) NULL,
                                PRIMARY KEY (`Id`),
                                UNIQUE KEY `IX_LiquidacionesLoteCxC_CodigoLote` (`CodigoLote`)
                            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                        ");

                        await _context.Database.ExecuteSqlRawAsync(@"
                            CREATE TABLE IF NOT EXISTS `LiquidacionesLoteInstrumentos` (
                                `Id` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                                `LiquidacionLoteId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
                                `MetodoPagoId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL,
                                `MetodoPagoNombre` varchar(120) NOT NULL,
                                `GrupoMoneda` int NOT NULL DEFAULT 1,
                                `ReferenciaBancaria` varchar(150) NOT NULL DEFAULT 'S/R',
                                `MontoOriginal` decimal(18,2) NOT NULL DEFAULT 0.00,
                                `EquivalenteUSD` decimal(18,2) NOT NULL DEFAULT 0.00,
                                `TasaCambioAplicada` decimal(18,4) NOT NULL DEFAULT 1.0000,
                                PRIMARY KEY (`Id`),
                                KEY `IX_LiquidacionesLoteInstrumentos_LiquidacionLoteId` (`LiquidacionLoteId`)
                            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                        ");

                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @col_lote_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS
                                WHERE TABLE_SCHEMA = DATABASE()
                                AND LOWER(TABLE_NAME) = 'detallespago'
                                AND LOWER(COLUMN_NAME) = 'liquidacionloteid');
                            SET @sql_lote = IF(@col_lote_exists = 0,
                                'ALTER TABLE DetallesPago ADD COLUMN LiquidacionLoteId CHAR(36) CHARACTER SET ascii COLLATE ascii_general_ci NULL DEFAULT NULL, ADD INDEX IX_DetallesPago_LiquidacionLoteId (LiquidacionLoteId);',
                                'SELECT 1;');
                            PREPARE stmt_lote FROM @sql_lote;
                            EXECUTE stmt_lote;
                            DEALLOCATE PREPARE stmt_lote;
                        ");
                    }
                    catch (Exception exLoteCxc)
                    {
                        _logger.LogWarning(exLoteCxc, "Aviso al verificar/crear esquema de LiquidacionesLoteCxC.");
                    }

                    _logger.LogInformation("✅ Remediadas exhaustivamente todas las columnas legacy en base de datos SatHospitalario (NULL default permitido para 3FN).");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso al verificar/remediar columnas legacy en base de datos.");
            }
        }

        private async Task NormalizeAuditLogsAsync()
        {
            try
            {
                var logsToFix = await _context.AuditLogs
                    .Where(a => a.ActionType == "TRASLADO_AREA" && a.NewValue != null && (a.NewValue.Contains("30000000-") || a.NewValue.Contains("AreaDestino: Cama") || a.NewValue.Contains("AreaDestino: Habitación") || a.NewValue.Contains("AreaDestino: Box")))
                    .ToListAsync();

                if (logsToFix.Count == 0)
                {
                    return;
                }

                var camas = await _context.AreasClinicas.Include(c => c.Sede).ToListAsync();
                foreach (var log in logsToFix)
                {
                    NormalizeSingleAuditLog(log, camas);
                }

                await _context.SaveChangesAsync();
                _logger.LogInformation("Normalizados {Count} registros históricos de auditoría TRASLADO_AREA.", logsToFix.Count);
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogWarning(ex, "Advertencia: no se pudo normalizar los logs históricos de auditoría.");
            }
        }

        private static void NormalizeSingleAuditLog(AuditLog log, List<AreaClinica> camas)
        {
            var text = log.NewValue;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            var match = System.Text.RegularExpressions.Regex.Match(
                text, 
                @"Cama:\s*([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})", 
                System.Text.RegularExpressions.RegexOptions.None, 
                TimeSpan.FromMilliseconds(250));

            if (match.Success && Guid.TryParse(match.Groups[1].Value, out var camaId))
            {
                ApplyCamaGuidNormalization(log, text, match, camaId, camas);
            }
            else
            {
                ApplyCamaNameNormalization(log, text, camas);
            }
        }

        private static void ApplyCamaGuidNormalization(AuditLog log, string text, System.Text.RegularExpressions.Match match, Guid camaId, List<AreaClinica> camas)
        {
            var cama = camas.FirstOrDefault(c => c.Id == camaId);
            if (cama == null)
            {
                return;
            }

            var sedeNom = cama.Sede?.Nombre ?? "Sede General";
            text = System.Text.RegularExpressions.Regex.Replace(
                text, 
                @"AreaDestino:[^,]+,", 
                $"AreaDestino: {sedeNom},", 
                System.Text.RegularExpressions.RegexOptions.None, 
                TimeSpan.FromMilliseconds(250));
            text = text.Replace(match.Value, $"Cama: {cama.Nombre}");
            log.NewValue = text;
        }

        private static void ApplyCamaNameNormalization(AuditLog log, string text, List<AreaClinica> camas)
        {
            var matchingCama = camas.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c.Nombre) && text.Contains($"AreaDestino: {c.Nombre}"));
            if (matchingCama == null)
            {
                return;
            }

            var sedeNom = matchingCama.Sede?.Nombre ?? "Sede General";
            log.NewValue = text.Replace($"AreaDestino: {matchingCama.Nombre}", $"AreaDestino: {sedeNom}");
        }

        private async Task SeedConfiguracionAsync()
        {
            var existing = await _context.ConfiguracionGeneral
                .OrderBy(c => c.Id)
                .FirstOrDefaultAsync();
            if (existing == null)
            {
                _context.ConfiguracionGeneral.Add(
                    new ConfiguracionGeneral(
                        "SAT HOSPITALARIO - EXCELENCIA",
                        "J-41168255-1",
                        16.00m,
                        "1234",
                        false,
                        false,
                        SistemaSatHospitalario.Infrastructure.Services.DefaultClinicaLogo.DataUri)
                );
                await _context.SaveChangesAsync();
            }
            else if (string.IsNullOrWhiteSpace(existing.LogoBase64))
            {
                existing.Actualizar(
                    existing.NombreEmpresa,
                    existing.Rif,
                    existing.Iva,
                    existing.ClaveSupervisor,
                    existing.FacturarLaboratorio,
                    existing.MostrarDetalleFacturacion,
                    SistemaSatHospitalario.Infrastructure.Services.DefaultClinicaLogo.DataUri);
                await _context.SaveChangesAsync();
            }
        }

        private async Task SeedTasaCambioAsync()
        {
            if (!await _context.TasaCambio.AnyAsync())
            {
                _context.TasaCambio.Add(new TasaCambio(36.50m));
                await _context.SaveChangesAsync();
            }
        }

        /// <summary>
        /// Agrega los métodos institucionales requeridos por el reporte de guardia
        /// sin modificar el esquema ni reactivar métodos que un administrador haya deshabilitado.
        /// </summary>
        private async Task EnsureCatalogoMetodosPagoGuardiaAsync()
        {
            var cambios = false;

            var biopagoExiste = await _context.CatalogoMetodosPago
                .AnyAsync(m => m.Valor.ToUpper() == "BIOPAGO" || m.Nombre.ToUpper().Contains("BIOPAGO"));
            if (!biopagoExiste)
            {
                _context.CatalogoMetodosPago.Add(
                    new CatalogoMetodoPago("BIOPAGO (Bs.)", "Biopago", 2, esVuelto: false, orden: 100));
                cambios = true;
            }

            var binanceExiste = await _context.CatalogoMetodosPago
                .AnyAsync(m => m.Valor.ToUpper() == "BINANCE" || m.Nombre.ToUpper().Contains("BINANCE"));
            if (!binanceExiste)
            {
                _context.CatalogoMetodosPago.Add(
                    new CatalogoMetodoPago("BINANCE ($)", "Binance", 1, esVuelto: false, orden: 110));
                cambios = true;
            }

            if (cambios)
                await _context.SaveChangesAsync();
        }

        private async Task SeedCategoriasInsumoAsync()
        {
            try
            {
                if (!await _context.CategoriasInsumo.AnyAsync())
                {
                    _context.CategoriasInsumo.AddRange(
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Medicamento", "MED", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Medicamento, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Descartable", "DESC", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Descartable, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Material Médico", "MAT-MED", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_MaterialMedico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Reactivo", "REACT", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Reactivo, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Material Quirúrgico", "MAT-QX", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_MaterialQuirurgico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Otro", "OTRO", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Otro, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                    );
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Categorías de insumo base sembradas correctamente.");
                }

                else
                {
                    var baseCategories = new[]
                    {
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Medicamento", "MED", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Medicamento, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Descartable", "DESC", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Descartable, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Material Médico", "MAT-MED", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_MaterialMedico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Reactivo", "REACT", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Reactivo, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Material Quirúrgico", "MAT-QX", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_MaterialQuirurgico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                        new SistemaSatHospitalario.Core.Domain.Entities.Admision.CategoriaInsumo("Otro", "OTRO", SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.CategoriaId_Otro, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                    };

                    var idsExistentes = await _context.CategoriasInsumo.Select(c => c.Id).ToListAsync();
                    var faltantes = baseCategories.Where(b => !idsExistentes.Contains(b.Id)).ToList();
                    if (faltantes.Any())
                    {
                        _context.CategoriasInsumo.AddRange(faltantes);
                        await _context.SaveChangesAsync();
                        _logger.LogInformation("Categorías de insumo base faltantes sembradas correctamente.");
                    }
                }
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogWarning(ex, "Aviso durante la verificación/siembra de CategoriasInsumo.");
            }
        }

        private async Task ConsolidarCuentasPorCobrarDuplicadasAsync()
        {
            try
            {
                var duplicadas = await _context.CuentasPorCobrar
                    .GroupBy(c => c.CuentaServicioId)
                    .Where(g => g.Count() > 1)
                    .Select(g => g.Key)
                    .ToListAsync();

                if (duplicadas.Any())
                {
                    _logger.LogInformation("Consolidando {Count} grupos de CuentasPorCobrar duplicadas.", duplicadas.Count);
                    foreach (var cuentaId in duplicadas)
                    {
                        var grupo = await _context.CuentasPorCobrar
                            .Where(c => c.CuentaServicioId == cuentaId)
                            .OrderByDescending(c => c.FechaCreacion)
                            .ToListAsync();

                        if (grupo.Count > 1)
                        {
                            var principal = grupo[0];
                            var secundarios = grupo.Skip(1).ToList();

                            decimal totalPagado = grupo.Max(g => g.MontoPagadoBase);
                            decimal montoTotal = grupo.Max(g => g.MontoTotalBase);
                            principal.SincronizarMontos(montoTotal, totalPagado);

                            _context.CuentasPorCobrar.RemoveRange(secundarios);
                        }
                    }
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Consolidación de CuentasPorCobrar completada con éxito.");
                }
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogWarning(ex, "Aviso durante la consolidación de CuentasPorCobrar duplicadas.");
            }
        }

        private static async Task<bool> TryExecuteAddColumnDdlAsync(System.Data.Common.DbConnection connection, string tableName, string columnName)
        {
            using var alterCmd = connection.CreateCommand();
            switch ((tableName, columnName))
            {
                case ("OrdenesCompraInventario", "TasaCambio"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `TasaCambio` decimal(18,4) NOT NULL DEFAULT 1.0000;"; // NOSONAR
                    break;
                case ("Proveedores", "PorcentajeRetencionIva"):
                    alterCmd.CommandText = "ALTER TABLE `Proveedores` ADD COLUMN `PorcentajeRetencionIva` decimal(18,2) NOT NULL DEFAULT 75.00;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "MontoDescuentoUSD"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;"; // NOSONAR
                    break;
                case ("ServiciosClinicos", "MostrarEnCompromiso"):
                    alterCmd.CommandText = "ALTER TABLE `ServiciosClinicos` ADD COLUMN `MostrarEnCompromiso` tinyint(1) NOT NULL DEFAULT 0;"; // NOSONAR
                    break;
                case ("DetallesServicioCuenta", "MostrarEnCompromiso"):
                    alterCmd.CommandText = "ALTER TABLE `DetallesServicioCuenta` ADD COLUMN `MostrarEnCompromiso` tinyint(1) NOT NULL DEFAULT 0;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "Anulada"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `Anulada` tinyint(1) NOT NULL DEFAULT 0;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "FechaAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `FechaAnulacion` datetime(6) NULL;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "UsuarioAnulacionId"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `UsuarioAnulacionId` char(36) COLLATE ascii_general_ci NULL;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "MotivoAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MotivoAnulacion` varchar(500) NULL;"; // NOSONAR
                    break;
                case ("OrdenesCompraInventario", "EstadoPrevioAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `EstadoPrevioAnulacion` varchar(50) NULL;"; // NOSONAR
                    break;
                case ("MovimientosInsumo", "OrdenCompraId"):
                    alterCmd.CommandText = "ALTER TABLE `MovimientosInsumo` ADD COLUMN `OrdenCompraId` char(36) COLLATE ascii_general_ci NULL;"; // NOSONAR
                    break;
                case ("Sedes", "TipoIngresoId"):
                    alterCmd.CommandText = "ALTER TABLE `Sedes` ADD COLUMN `TipoIngresoId` int NULL, ADD INDEX `IX_Sedes_TipoIngresoId` (`TipoIngresoId`);"; // NOSONAR
                    break;
                case ("CuentasPorCobrar", "DiasLiquidar"):
                    alterCmd.CommandText = "ALTER TABLE `CuentasPorCobrar` ADD COLUMN `DiasLiquidar` int NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("CuentasPorCobrar", "Cuotas"):
                    alterCmd.CommandText = "ALTER TABLE `CuentasPorCobrar` ADD COLUMN `Cuotas` int NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("CuentasPorCobrar", "FechaCompromiso"):
                    alterCmd.CommandText = "ALTER TABLE `CuentasPorCobrar` ADD COLUMN `FechaCompromiso` datetime(6) NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("CuentasPorCobrar", "FechaVencimiento"):
                    alterCmd.CommandText = "ALTER TABLE `CuentasPorCobrar` ADD COLUMN `FechaVencimiento` datetime(6) NULL DEFAULT NULL, ADD INDEX `IX_CuentasPorCobrar_FechaVencimiento` (`FechaVencimiento`);"; // NOSONAR
                    break;
                case ("DetallesPago", "Anulado"):
                    alterCmd.CommandText = "ALTER TABLE `DetallesPago` ADD COLUMN `Anulado` tinyint(1) NOT NULL DEFAULT 0, ADD INDEX `IX_DetallesPago_Anulado` (`Anulado`);"; // NOSONAR
                    break;
                case ("DetallesPago", "FechaAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `DetallesPago` ADD COLUMN `FechaAnulacion` datetime(6) NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("DetallesPago", "UsuarioAnulacionId"):
                    alterCmd.CommandText = "ALTER TABLE `DetallesPago` ADD COLUMN `UsuarioAnulacionId` char(36) COLLATE ascii_general_ci NULL DEFAULT NULL, ADD INDEX `IX_DetallesPago_UsuarioAnulacionId` (`UsuarioAnulacionId`);"; // NOSONAR
                    break;
                case ("DetallesPago", "MotivoAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `DetallesPago` ADD COLUMN `MotivoAnulacion` varchar(500) NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("PagosProveedores", "Anulado"):
                    alterCmd.CommandText = "ALTER TABLE `PagosProveedores` ADD COLUMN `Anulado` tinyint(1) NOT NULL DEFAULT 0, ADD INDEX `IX_PagosProveedores_Anulado` (`Anulado`);"; // NOSONAR
                    break;
                case ("PagosProveedores", "FechaAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `PagosProveedores` ADD COLUMN `FechaAnulacion` datetime(6) NULL DEFAULT NULL;"; // NOSONAR
                    break;
                case ("PagosProveedores", "UsuarioAnulacionId"):
                    alterCmd.CommandText = "ALTER TABLE `PagosProveedores` ADD COLUMN `UsuarioAnulacionId` char(36) COLLATE ascii_general_ci NULL DEFAULT NULL, ADD INDEX `IX_PagosProveedores_UsuarioAnulacionId` (`UsuarioAnulacionId`);"; // NOSONAR
                    break;
                case ("PagosProveedores", "MotivoAnulacion"):
                    alterCmd.CommandText = "ALTER TABLE `PagosProveedores` ADD COLUMN `MotivoAnulacion` varchar(500) NULL DEFAULT NULL;"; // NOSONAR
                    break;
                default:
                    return false;
            }
            await alterCmd.ExecuteNonQueryAsync();
            return true;
        }

        private static async Task<bool> TryExecuteModifyColumnDdlAsync(System.Data.Common.DbConnection connection, string tableName, string columnName)
        {
            using var alterCmd = connection.CreateCommand();
            switch ((tableName, columnName))
            {
                case ("PagosProveedores", "MontoAbonadoBs"):
                    alterCmd.CommandText = "ALTER TABLE `PagosProveedores` MODIFY COLUMN `MontoAbonadoBs` decimal(18,2) NULL DEFAULT 0.00;"; // NOSONAR
                    break;
                default:
                    return false;
            }
            await alterCmd.ExecuteNonQueryAsync();
            return true;
        }

        private async Task EnsureColumnExistsAsync(string tableName, string columnName, string? migrationId = null)
        {
            try
            {
                if (_context.Database.IsMySql())
                {
                    var connection = _context.Database.GetDbConnection();
                    if (connection.State != global::System.Data.ConnectionState.Open)
                    {
                        await connection.OpenAsync();
                    }

                    using var checkCmd = connection.CreateCommand();
                    checkCmd.CommandText = @"
                        SELECT COUNT(*) FROM information_schema.COLUMNS 
                        WHERE TABLE_SCHEMA = DATABASE() 
                        AND LOWER(TABLE_NAME) = LOWER(@tableName)
                        AND LOWER(COLUMN_NAME) = LOWER(@columnName);";

                    var pTable = checkCmd.CreateParameter();
                    pTable.ParameterName = "@tableName";
                    pTable.Value = tableName;
                    checkCmd.Parameters.Add(pTable);

                    var pCol = checkCmd.CreateParameter();
                    pCol.ParameterName = "@columnName";
                    pCol.Value = columnName;
                    checkCmd.Parameters.Add(pCol);

                    var countObj = await checkCmd.ExecuteScalarAsync();
                    var count = Convert.ToInt32(countObj);
                    if (count == 0)
                    {
                        var applied = await TryExecuteAddColumnDdlAsync(connection, tableName, columnName);
                        if (applied)
                        {
                            _logger.LogInformation("Columna {ColumnName} agregada a {TableName}.", columnName, tableName);
                        }
                    }

                    if (!string.IsNullOrEmpty(migrationId))
                    {
                        using var migCmd = connection.CreateCommand();
                        migCmd.CommandText = "INSERT IGNORE INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`) VALUES (@migId, '9.0.2');";
                        var pMig = migCmd.CreateParameter();
                        pMig.ParameterName = "@migId";
                        pMig.Value = migrationId;
                        migCmd.Parameters.Add(pMig);
                        await migCmd.ExecuteNonQueryAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante EnsureColumnExistsAsync para {TableName}.{ColumnName}", tableName, columnName);
            }
        }

        private async Task EnsureColumnModifiedAsync(string tableName, string columnName)
        {
            try
            {
                if (_context.Database.IsMySql())
                {
                    var connection = _context.Database.GetDbConnection();
                    if (connection.State != global::System.Data.ConnectionState.Open)
                    {
                        await connection.OpenAsync();
                    }

                    using var checkCmd = connection.CreateCommand();
                    checkCmd.CommandText = @"
                        SELECT COUNT(*) FROM information_schema.COLUMNS 
                        WHERE TABLE_SCHEMA = DATABASE() 
                        AND LOWER(TABLE_NAME) = LOWER(@tableName)
                        AND LOWER(COLUMN_NAME) = LOWER(@columnName);";

                    var pTable = checkCmd.CreateParameter();
                    pTable.ParameterName = "@tableName";
                    pTable.Value = tableName;
                    checkCmd.Parameters.Add(pTable);

                    var pCol = checkCmd.CreateParameter();
                    pCol.ParameterName = "@columnName";
                    pCol.Value = columnName;
                    checkCmd.Parameters.Add(pCol);

                    var countObj = await checkCmd.ExecuteScalarAsync();
                    var count = Convert.ToInt32(countObj);
                    if (count > 0)
                    {
                        var modified = await TryExecuteModifyColumnDdlAsync(connection, tableName, columnName);
                        if (modified)
                        {
                            _logger.LogInformation("Columna {ColumnName} modificada en {TableName}.", columnName, tableName);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante EnsureColumnModifiedAsync para {TableName}.{ColumnName}", tableName, columnName);
            }
        }

        private async Task EnsureQuirofanosBaseAsync()
        {
            try
            {
                var cirugiaSede = await _context.Sedes
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(s => s.Id == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia);

                if (cirugiaSede == null)
                {
                    cirugiaSede = new Sede("SEDE-CIRUGIA", "Quirófano / Pabellón Central", esPrincipal: false, SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia);
                    _context.Sedes.Add(cirugiaSede);
                    await _context.SaveChangesAsync();
                }

                var areasClinicas = _context.AreasClinicas.IgnoreQueryFilters();
                var qx1Existe = await areasClinicas.AnyAsync(a =>
                    a.Id == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.AreaId_Cirugia ||
                    (a.SedeId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia &&
                     a.Codigo.ToUpper() == "QX-1"));
                var qx2Existe = await areasClinicas.AnyAsync(a =>
                    a.SedeId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia &&
                    a.Codigo.ToUpper() == "QX-2");

                if (!qx1Existe)
                {
                    _context.AreasClinicas.Add(new AreaClinica(
                        SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia,
                        "QX-1",
                        "Quirófano 1 (Cirugía Mayor)",
                        esAreaAdmision: false,
                        id: SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.AreaId_Cirugia,
                        clasificacionId: SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.ClasificacionId_Quirofano));
                }

                if (!qx2Existe)
                {
                    _context.AreasClinicas.Add(new AreaClinica(
                        SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia,
                        "QX-2",
                        "Quirófano 2 (Cirugía Ambulatoria)",
                        esAreaAdmision: false,
                        clasificacionId: SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.ClasificacionId_Quirofano));
                }

                if (!qx1Existe || !qx2Existe)
                {
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Áreas clínicas base de Quirófano verificadas sin sobrescribir cambios administrativos.");
                }
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogWarning(ex, "Aviso al asegurar quirófanos base en SystemDbInitializer.");
            }
        }

        private async Task EnsureTraumashockEmergenciaAsync()
        {
            try
            {
                var emergenciaSede = await _context.Sedes
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(s => s.Id == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Emergencia);

                if (emergenciaSede == null)
                {
                    emergenciaSede = new Sede(
                        "SEDE-EMERGENCIA",
                        "Área de Emergencia",
                        esPrincipal: false,
                        SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Emergencia);
                    _context.Sedes.Add(emergenciaSede);
                    await _context.SaveChangesAsync();
                }

                var traumashockExiste = await _context.AreasClinicas
                    .IgnoreQueryFilters()
                    .AnyAsync(a =>
                        a.Id == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.UbicacionId_Traumashock ||
                        (a.SedeId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Emergencia &&
                         (a.Codigo.ToUpper() == "TRAUMASHOCK" ||
                          a.Nombre.ToUpper().Contains("TRAUMASHOCK"))));

                if (!traumashockExiste)
                {
                    var traumashock = new AreaClinica(
                        SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Emergencia,
                        "TRAUMASHOCK",
                        "Traumashock (Emergencia)",
                        esAreaAdmision: true,
                        id: SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.UbicacionId_Traumashock,
                        clasificacionId: SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.ClasificacionId_Cama);

                    _context.AreasClinicas.Add(traumashock);
                    await _context.SaveChangesAsync();
                    _logger.LogInformation("Garantizada ubicación Traumashock en Área de Emergencia.");
                }
            }
            catch (Exception ex)
            {
                _context.ChangeTracker.Clear();
                _logger.LogWarning(ex, "Aviso al asegurar ubicación Traumashock en SystemDbInitializer.");
            }
        }
    }
}