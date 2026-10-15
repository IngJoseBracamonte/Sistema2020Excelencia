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
                await NormalizeAuditLogsAsync();
                await SeedCategoriasInsumoAsync();
                await ConsolidarCuentasPorCobrarDuplicadasAsync();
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

                var createSql = string.Equals(databaseName, "SatHospitalario_Testing", StringComparison.OrdinalIgnoreCase)
                    ? testingDbCreateSql
                    : defaultDbCreateSql;

                using var cmd = connection.CreateCommand();
                cmd.CommandText = createSql;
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
                    "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'AbonosRecibos';",
                    "20260911160227_NombreDeLaMigracion");

                // Conciliación IVA y Retenciones en OrdenesCompraInventario (20260925050343_AddIvaAndRetencionesToOrdenCompraInventario)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'OrdenesCompraInventario' AND COLUMN_NAME = 'MontoBaseImponibleUSD';",
                    "20260925050343_AddIvaAndRetencionesToOrdenCompraInventario");

                // Conciliación TasaCambio en OrdenesCompraInventario (20260928173433_AddTasaCambioToOrdenCompraInventario)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'OrdenesCompraInventario' AND COLUMN_NAME = 'TasaCambio';",
                    "20260928173433_AddTasaCambioToOrdenCompraInventario");

                // Conciliación PorcentajeRetencionIva en Proveedores (20260928180607_AddPorcentajeRetencionIvaToProveedor)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Proveedores' AND COLUMN_NAME = 'PorcentajeRetencionIva';",
                    "20260928180607_AddPorcentajeRetencionIvaToProveedor");

                // Conciliación MostrarEnCompromiso y MontoDescuentoUSD (20261013181342_AddMostrarEnCompromisoAndMontoDescuento)
                await SyncMigrationIfItemExistsAsync(
                    "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'OrdenesCompraInventario' AND COLUMN_NAME = 'MontoDescuentoUSD';",
                    "20261013181342_AddMostrarEnCompromisoAndMontoDescuento");

                _logger.LogInformation("✅ Política de sesión y conciliación de migraciones base ejecutadas correctamente.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante la preparación de la sesión o conciliación de migraciones base: {Message}", ex.InnerException?.Message ?? ex.Message);
            }
        }

        private async Task RemediateLegacyColumnsAsync()
        {
            try
            {
                if (_context.Database.IsMySql())
                {
                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE DetallesServicioCuenta 
                            MODIFY COLUMN TipoServicio longtext NULL DEFAULT NULL,
                            MODIFY COLUMN UsuarioCarga longtext NULL DEFAULT NULL,
                            MODIFY COLUMN UsuarioTecnico longtext NULL DEFAULT NULL,
                            MODIFY COLUMN CategoriaHonorario longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE Insumos 
                            MODIFY COLUMN UnidadMedidaBase varchar(20) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CuentasServicios 
                            MODIFY COLUMN UsuarioCarga longtext NULL DEFAULT NULL,
                            MODIFY COLUMN Estado longtext NULL DEFAULT NULL,
                            MODIFY COLUMN TipoIngreso longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE OrdenesImagenes 
                            MODIFY COLUMN PacienteNombre longtext NULL DEFAULT NULL,
                            MODIFY COLUMN Estado varchar(50) NULL DEFAULT 'Pendiente';
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE OrdenesCirugia 
                            MODIFY COLUMN UsuarioCreacion longtext NULL DEFAULT NULL,
                            MODIFY COLUMN Estado longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE RecibosFacturas 
                            MODIFY COLUMN EstadoFiscal longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CajasDiarias 
                            MODIFY COLUMN Estado longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CitasMedicas 
                            MODIFY COLUMN Estado longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CompromisosPago 
                            MODIFY COLUMN UsuarioCreacion longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CuentasPorCobrar 
                            MODIFY COLUMN Estado longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE OrdenesDeServicio 
                            MODIFY COLUMN TipoIngreso longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE ServiciosClinicos 
                            MODIFY COLUMN TipoServicio longtext NULL DEFAULT NULL,
                            MODIFY COLUMN Activo tinyint(1) NOT NULL DEFAULT 1,
                            MODIFY COLUMN Category int NOT NULL DEFAULT 0;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE MovimientosInsumo 
                            MODIFY COLUMN UnidadMedidaOriginal varchar(20) NULL DEFAULT NULL,
                            MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE TriagesEnfermeria 
                            MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE ValoracionesFisicas 
                            MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL,
                            MODIFY COLUMN Alergias longtext NULL DEFAULT NULL,
                            MODIFY COLUMN AccesosVenosos longtext NULL DEFAULT NULL,
                            MODIFY COLUMN Pertenencias longtext NULL DEFAULT NULL,
                            MODIFY COLUMN AntecedentesMedicos longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE AuditLogs 
                            MODIFY COLUMN UserId longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE DocumentLogs 
                            MODIFY COLUMN UserId varchar(100) NULL DEFAULT NULL,
                            MODIFY COLUMN UserName varchar(200) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE AuditLogsPrecios 
                            MODIFY COLUMN UsuarioOperador varchar(100) NULL DEFAULT NULL,
                            MODIFY COLUMN AutorizadoPor varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CajasDiarias 
                            MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL,
                            MODIFY COLUMN NombreUsuario longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE StocksSede 
                            MODIFY COLUMN StockActual decimal(18,4) NOT NULL DEFAULT 0.0000;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CirugiaLogs 
                            MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE HistorialesLimpiezasCamas 
                            MODIFY COLUMN UsuarioInicio longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE HistorialModificacionCuentas 
                            MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CierresInventario 
                            MODIFY COLUMN Usuario varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE CirugiasObservacionesHistorial 
                            MODIFY COLUMN UsuarioRegistro varchar(100) NULL DEFAULT NULL;
                    ");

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

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE HonorariosConfig 
                            MODIFY COLUMN UsuarioConfiguro longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE HonorariosMedicosServicios 
                            MODIFY COLUMN UsuarioModifico longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE HonorariumMappingRules 
                            MODIFY COLUMN UsuarioCreo longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE LogsAsignacionHonorario 
                            MODIFY COLUMN UsuarioOperador longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE PagosProveedores 
                            MODIFY COLUMN UsuarioId varchar(100) NULL DEFAULT NULL;
                    ");

                    await EnsureColumnModifiedAsync("PagosProveedores", "MontoAbonadoBs");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "TasaCambio", "20260928173433_AddTasaCambioToOrdenCompraInventario");
                    await EnsureColumnExistsAsync("Proveedores", "PorcentajeRetencionIva", "20260928180607_AddPorcentajeRetencionIvaToProveedor");
                    await EnsureColumnExistsAsync("OrdenesCompraInventario", "MontoDescuentoUSD", "20261013175500_AddMontoDescuentoToOrdenCompraInventario");
                    await EnsureColumnExistsAsync("ServiciosClinicos", "MostrarEnCompromiso");
                    await EnsureColumnExistsAsync("DetallesServicioCuenta", "MostrarEnCompromiso");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE ReservasTemporales 
                            MODIFY COLUMN UsuarioId longtext NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE SolicitudesInsumosCirugia 
                            MODIFY COLUMN UsuarioSolicitud varchar(100) NULL DEFAULT NULL;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE TransferenciasReposicionStock 
                            MODIFY COLUMN UsuarioId varchar(100) NULL DEFAULT NULL;
                    ");

                    // Verificación defensiva de la columna GrupoOperacionId
                    try
                    {
                        await _context.Database.ExecuteSqlRawAsync(@"
                            SET @col_exists = (SELECT COUNT(*) FROM information_schema.COLUMNS 
                                WHERE TABLE_SCHEMA = DATABASE() 
                                AND TABLE_NAME = 'TransferenciasReposicionStock' 
                                AND COLUMN_NAME = 'GrupoOperacionId');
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

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE PedidosInterSedeDetalles 
                            MODIFY COLUMN CantidadDespachada decimal(18,4) NOT NULL DEFAULT 0.0000,
                            MODIFY COLUMN CantidadRecibida decimal(18,4) NOT NULL DEFAULT 0.0000;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE DetalleServiciosMedicosResponsables 
                            MODIFY COLUMN MontoHonorario decimal(18,2) NOT NULL DEFAULT 0.00;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE Notifications 
                            MODIFY COLUMN IsRead tinyint(1) NOT NULL DEFAULT 0;
                    ");

                    await _context.Database.ExecuteSqlRawAsync(@"
                        ALTER TABLE ServiciosInsumoRecetas 
                            MODIFY COLUMN UnidadMedidaConsumo varchar(20) NULL DEFAULT NULL;
                    ");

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
            if (!await _context.ConfiguracionGeneral.AnyAsync())
            {
                _context.ConfiguracionGeneral.Add(
                    new ConfiguracionGeneral("SAT HOSPITALARIO - EXCELENCIA", "J-12345678-9", 16.00m, "1234", false, false)
                );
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
                _logger.LogWarning(ex, "Aviso durante la consolidación de CuentasPorCobrar duplicadas.");
            }
        }

        private static string? GetAddColumnSql(string tableName, string columnName) => (tableName, columnName) switch
        {
            ("OrdenesCompraInventario", "TasaCambio") => "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `TasaCambio` decimal(18,4) NOT NULL DEFAULT 1.0000;",
            ("Proveedores", "PorcentajeRetencionIva") => "ALTER TABLE `Proveedores` ADD COLUMN `PorcentajeRetencionIva` decimal(18,2) NOT NULL DEFAULT 75.00;",
            ("OrdenesCompraInventario", "MontoDescuentoUSD") => "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;",
            ("ServiciosClinicos", "MostrarEnCompromiso") => "ALTER TABLE `ServiciosClinicos` ADD COLUMN `MostrarEnCompromiso` tinyint(1) NOT NULL DEFAULT 0;",
            ("DetallesServicioCuenta", "MostrarEnCompromiso") => "ALTER TABLE `DetallesServicioCuenta` ADD COLUMN `MostrarEnCompromiso` tinyint(1) NOT NULL DEFAULT 0;",
            _ => null
        };

        private static string? GetModifyColumnSql(string tableName, string columnName) => (tableName, columnName) switch
        {
            ("PagosProveedores", "MontoAbonadoBs") => "ALTER TABLE `PagosProveedores` MODIFY COLUMN `MontoAbonadoBs` decimal(18,2) NULL DEFAULT 0.00;",
            _ => null
        };

        private async Task EnsureColumnExistsAsync(string tableName, string columnName, string? migrationId = null)
        {
            var alterSql = GetAddColumnSql(tableName, columnName);
            if (string.IsNullOrEmpty(alterSql))
            {
                return;
            }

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
                        AND TABLE_NAME = @tableName 
                        AND COLUMN_NAME = @columnName;";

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
                        using var alterCmd = connection.CreateCommand();
                        alterCmd.CommandText = alterSql;
                        await alterCmd.ExecuteNonQueryAsync();
                        _logger.LogInformation("Columna {ColumnName} agregada a {TableName}.", columnName, tableName);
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
            var alterSql = GetModifyColumnSql(tableName, columnName);
            if (string.IsNullOrEmpty(alterSql))
            {
                return;
            }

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
                        AND TABLE_NAME = @tableName 
                        AND COLUMN_NAME = @columnName;";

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
                        using var alterCmd = connection.CreateCommand();
                        alterCmd.CommandText = alterSql;
                        await alterCmd.ExecuteNonQueryAsync();
                        _logger.LogInformation("Columna {ColumnName} modificada en {TableName}.", columnName, tableName);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante EnsureColumnModifiedAsync para {TableName}.{ColumnName}", tableName, columnName);
            }
        }
    }
}