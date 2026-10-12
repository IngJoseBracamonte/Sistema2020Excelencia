using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Dapper;
using System.Linq;
using SistemaSatHospitalario.Core.Domain.DTOs.Legacy;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Infrastructure.Common.Helpers;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Legacy
{
    public class LegacyLabRepository : ILegacyLabRepository
    {
        private readonly Sistema2020LegacyDbContext _context;
        private readonly ILegacyQueryService _queryService;
        private readonly ILegacyErrorReportingService _logger;

        public LegacyLabRepository(
            Sistema2020LegacyDbContext context, 
            ILegacyQueryService queryService, 
            ILegacyErrorReportingService logger)
        {
            _context = context;
            _queryService = queryService;
            _logger = logger;
        }

        public LegacyLabRepository(
            Sistema2020LegacyDbContext context, 
            ILegacyQueryService queryService, 
            IConfiguration configuration,
            ILegacyErrorReportingService logger)
            : this(context, queryService, logger)
        {
        }

        public async Task<int> GenerarOrdenLaboratorioAsync(
            OrdenLegacy orden, 
            List<PerfilesFacturadosLegacy> perfilesAFacturar, 
            List<ResultadosPacienteLegacy> resultados, 
            CancellationToken cancellationToken)
        {
            var connection = _context.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken);
            }

            // [DIAGNOSTIC] Check schema of perfilesfacturados to fix "Unknown column" error
            try {
                if (_context.Database.IsMySql())
                {
                    using var cmd = connection.CreateCommand();
                    cmd.CommandText = "SHOW COLUMNS FROM perfilesfacturados";
                    using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                    var columns = new List<string>();
                    while (await reader.ReadAsync(cancellationToken)) columns.Add(reader[0].ToString() ?? "");
                    _logger.LogTrace($"[SCHEMA-DIAGNOSTIC] perfilesfacturados columns: {string.Join(", ", columns)}");
                }
            } catch (Exception ex) {
                _logger.LogError($"[SCHEMA-DIAGNOSTIC] Failed to read schema: {ex.Message}");
            }

            // 1. Datos de la Orden (Header Trace)
            _logger.LogTrace($"[LEGACY-REPO] Generando Orden para Paciente Legacy ID: {orden.IdPersona}, Convenio: {orden.IDConvenio}");
            
            try 
            {
                // Determinar Número de Día (Lógica Legacy)
                int count = await _queryService.GetCurrentDayOrderCountAsync(cancellationToken);
                orden.NumeroDia = count + 1;
                _logger.LogTrace($"[LEGACY-REPO] Número de Orden asignado para el día: {orden.NumeroDia}");

                // Defensive: Si IDTasa no está asignado o es 0, buscar la tasa más reciente de tasadia para evitar violación de FK
                if (orden.IDTasa <= 0)
                {
                    try
                    {
                        var latestTasaId = await connection.ExecuteScalarAsync<int?>(
                            "SELECT Id FROM tasadia ORDER BY Id DESC LIMIT 1");
                        if (latestTasaId.HasValue && latestTasaId.Value > 0)
                        {
                            orden.IDTasa = latestTasaId.Value;
                            _logger.LogTrace($"[LEGACY-REPO] IDTasa resuelto defensivamente: {orden.IDTasa}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogTrace($"[LEGACY-REPO] No se pudo resolver IDTasa de tasadia: {ex.Message}");
                    }
                }

                using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                try
                {
                    // 1. Cabecera de Orden (Raw SQL)
                    string sqlOrden;
                    if (_context.Database.IsSqlite())
                    {
                        sqlOrden = @"
                            INSERT INTO ordenes (IdPersona, Fecha, HoraIngreso, NumeroDia, EstadoDeOrden, IDConvenio, IDTasa, IdCierreDeCaja, Muestra, PrecioF, Usuario, VALIDADA) 
                            VALUES (@IdPersona, @Fecha, @HoraIngreso, @NumeroDia, @EstadoDeOrden, @IDConvenio, @IDTasa, @IdCierreDeCaja, @Muestra, @PrecioF, @Usuario, @VALIDADA);
                            SELECT last_insert_rowid();";
                    }
                    else
                    {
                        sqlOrden = @"
                            INSERT INTO ordenes (IdPersona, Fecha, HoraIngreso, NumeroDia, EstadoDeOrden, IDConvenio, IDTasa, IdCierreDeCaja, Muestra, PrecioF, Usuario, VALIDADA) 
                            VALUES (@IdPersona, @Fecha, @HoraIngreso, @NumeroDia, @EstadoDeOrden, @IDConvenio, @IDTasa, @IdCierreDeCaja, @Muestra, @PrecioF, @Usuario, @VALIDADA);
                            SELECT LAST_INSERT_ID();";
                    }
                    
                    var idOrden = await connection.ExecuteScalarAsync<int>(sqlOrden, new {
                        orden.IdPersona,
                        Fecha = DateTime.Today,
                        orden.HoraIngreso,
                        orden.NumeroDia,
                        orden.EstadoDeOrden,
                        orden.IDConvenio,
                        orden.IDTasa,
                        orden.IdCierreDeCaja,
                        orden.Muestra,
                        orden.PrecioF,
                        orden.Usuario,
                        orden.VALIDADA
                    }, transaction);

                    orden.IdOrden = idOrden;
                    _logger.LogTrace($"[LEGACY-REPO] 'orden' insertada via Raw SQL (ID: {idOrden})");

                    // 2. Perfiles Facturados (Raw SQL - Evita errores de PK IdFacturado)
                    if (perfilesAFacturar.Any())
                    {
                        const string sqlPerfil = @"
                            INSERT INTO perfilesfacturados (IdOrden, IdPersona, IdPerfil, PrecioPerfil, Facturado) 
                            VALUES (@IdOrden, @IdPersona, @IdPerfil, @PrecioPerfil, @Facturado)";
                        
                        foreach (var p in perfilesAFacturar)
                        {
                            p.IdOrden = idOrden;
                            await connection.ExecuteAsync(sqlPerfil, new {
                                IdOrden = idOrden,
                                p.IdPersona,
                                p.IdPerfil,
                                p.PrecioPerfil,
                                Facturado = "S"
                            }, transaction);
                        }
                        _logger.LogTrace($"[LEGACY-REPO] {perfilesAFacturar.Count} perfiles insertados via Raw SQL.");
                    }

                    // 3. Resultados (Raw SQL)
                    var perfilIds = perfilesAFacturar.Select(p => p.IdPerfil).Distinct().ToList();
                    var analysesList = (await _queryService.GetAnalysesForProfilesAsync(perfilIds, cancellationToken, transaction)).ToList();
                    
                    if (analysesList.Any())
                    {
                        const string sqlResultado = @"
                            INSERT INTO resultadospaciente (IdPaciente, IdOrden, IdAnalisis, IDOrganizador, IdConvenio, EstadoDeResultado, FechaIngreso, HoraIngreso, PorEnviar) 
                            VALUES (@IdPaciente, @IdOrden, @IdAnalisis, @IDOrganizador, @IdConvenio, @EstadoDeResultado, @FechaIngreso, @HoraIngreso, 0)";
                        
                        foreach (var a in analysesList)
                        {
                            await connection.ExecuteAsync(sqlResultado, new {
                                IdPaciente = orden.IdPersona,
                                IdOrden = idOrden,
                                IdAnalisis = a.IdAnalisis,
                                IDOrganizador = a.IDOrganizador,
                                IdConvenio = orden.IDConvenio,
                                EstadoDeResultado = 1,
                                FechaIngreso = DateTime.Today,
                                HoraIngreso = orden.HoraIngreso
                            }, transaction);
                        }
                    }

                    await transaction.CommitAsync(cancellationToken);
                    return idOrden;
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    var innerMsg = ex.InnerException?.Message ?? "Sin InnerException";
                    _logger.LogError($"[LEGACY-REPO] [TRANSACTION] ROLLBACK | Outer: {ex.Message} | Inner: {innerMsg}", ex);
                    throw;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"[LEGACY-REPO] Error persistente al generar orden", ex);
                throw;
            }
        }

        public async Task<DatosPersonalesLegacy?> GetPatientByCedulaAsync(string cedula, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = @"SELECT IdPersona, Cedula, Nombre, Apellidos, Sexo, Fecha, Correo, TipoCorreo, Celular, Telefono, CodigoCelular, CodigoTelefono, Direccion
                                     FROM datospersonales WHERE Cedula = @cedula LIMIT 1";
                return await connection.QueryFirstOrDefaultAsync<DatosPersonalesLegacy>(sql, new { cedula });
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetPatientByCedulaAsync: {ex.Message}", ex);
                return null;
            }
        }

        public async Task<DatosPersonalesLegacy?> GetPatientByIdAsync(string legacyId, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = @"SELECT IdPersona, Cedula, Nombre, Apellidos, Sexo, Fecha, Correo, TipoCorreo, Celular, Telefono, CodigoCelular, CodigoTelefono, Direccion
                                     FROM datospersonales WHERE IdPersona = @legacyId LIMIT 1";
                var res = await connection.QueryFirstOrDefaultAsync<dynamic>(sql, new { legacyId });
                if (res == null) return null;
                
                return new DatosPersonalesLegacy {
                    IdPersona = (int)res.IdPersona,
                    Cedula = (string)res.Cedula,
                    Nombre = (string)res.Nombre,
                    Apellidos = (string)res.Apellidos,
                    Sexo = (string)res.Sexo,
                    Fecha = (string)res.Fecha,
                    Correo = (string)res.Correo,
                    TipoCorreo = (string)res.TipoCorreo,
                    Celular = (string)res.Celular,
                    Telefono = (string)res.Telefono,
                    CodigoCelular = (string)res.CodigoCelular,
                    CodigoTelefono = (string)res.CodigoTelefono,
                    Direccion = (string)res.Direccion
                };
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetPatientByIdAsync: {ex.Message}", ex);
                return null;
            }
        }

        public async Task<List<DatosPersonalesLegacy>> SearchPatientsLimitedAsync(string term, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = @"SELECT IdPersona, Cedula, Nombre, Apellidos, Sexo, Fecha, Correo, TipoCorreo, Celular, Telefono, CodigoCelular, CodigoTelefono, Direccion
                                     FROM datospersonales 
                                     WHERE Cedula LIKE @term OR Nombre LIKE @term OR Apellidos LIKE @term 
                                     LIMIT 20";
                var result = await connection.QueryAsync<DatosPersonalesLegacy>(sql, new { term = $"%{term}%" });
                return result.ToList();
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] SearchPatientsLimitedAsync: {ex.Message}", ex);
                return new List<DatosPersonalesLegacy>();
            }
        }

        public async Task<List<PerfilLegacy>> GetAvailableProfilesAsync(CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string TableNamePerfilCapitalized = "Perfil";
                var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string tableName = "perfil";

                if (_context.Database.IsMySql())
                {
                    // 1. Intentar SHOW COLUMNS FROM `perfil` (directo en la base de datos de la conexión)
                    try
                    {
                        using var cmd = connection.CreateCommand();
                        cmd.CommandText = "SHOW COLUMNS FROM `perfil`";
                        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                        while (await reader.ReadAsync(cancellationToken))
                        {
                            columns.Add(reader.GetString(0));
                        }
                    }
                    catch
                    {
                        // Fallback: casing de tabla `Perfil`
                        try
                        {
                            using var cmd = connection.CreateCommand();
                            cmd.CommandText = "SHOW COLUMNS FROM `Perfil`";
                            using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                            tableName = TableNamePerfilCapitalized;
                            while (await reader.ReadAsync(cancellationToken))
                            {
                                columns.Add(reader.GetString(0));
                            }
                        }
                        catch
                        {
                            // Fallback secundario: INFORMATION_SCHEMA
                            try
                            {
                                var dbName = connection.Database ?? string.Empty;
                                var infoCols = await connection.QueryAsync<string>(
                                    "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE (LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) OR LOWER(TABLE_SCHEMA) = LOWER(@db)) AND LOWER(TABLE_NAME) = 'perfil'",
                                    new { db = dbName });
                                foreach (var c in infoCols) columns.Add(c);
                            }
                            catch
                            {
                                // Si no hay permisos de INFORMATION_SCHEMA, se usarán las columnas canónicas legacy
                            }
                        }
                    }
                }
                else if (_context.Database.IsSqlite())
                {
                    var pragmaCols = await connection.QueryAsync<dynamic>("PRAGMA table_info(perfil)");
                    foreach (var c in pragmaCols)
                    {
                        columns.Add((string)c.name);
                    }
                }

                // Consultas SQL constantes estáticas compiladas (inmunes a inyecciones SQL S2077)
                const string sqlPerfilStandardLower = "SELECT IdPerfil, NombrePerfil AS Descripcion, Precio, PrecioDolar, Activo AS Estado FROM `perfil`";
                const string sqlPerfilStandardUpper = "SELECT IdPerfil, NombrePerfil AS Descripcion, Precio, PrecioDolar, Activo AS Estado FROM `Perfil`";
                const string sqlPerfilDescLower = "SELECT IdPerfil, Descripcion, Precio, PrecioDolar, Activo AS Estado FROM `perfil`";
                const string sqlPerfilDescUpper = "SELECT IdPerfil, Descripcion, Precio, PrecioDolar, Activo AS Estado FROM `Perfil`";

                string safeTable = string.Equals(tableName, TableNamePerfilCapitalized, StringComparison.OrdinalIgnoreCase) ? TableNamePerfilCapitalized : "perfil";
                bool useDesc = columns.Contains("Descripcion");
                string sql;
                if (string.Equals(safeTable, TableNamePerfilCapitalized, StringComparison.OrdinalIgnoreCase))
                {
                    sql = useDesc ? sqlPerfilDescUpper : sqlPerfilStandardUpper;
                }
                else
                {
                    sql = useDesc ? sqlPerfilDescLower : sqlPerfilStandardLower;
                }

                IEnumerable<PerfilLegacy> result;
                try
                {
                    result = await connection.QueryAsync<PerfilLegacy>(sql);
                }
                catch (global::System.Exception qEx)
                {
                    // Si falló por casing de tabla en MySQL, reintentar con 'Perfil' en mayúscula
                    if (_context.Database.IsMySql() && !string.Equals(safeTable, "Perfil", StringComparison.OrdinalIgnoreCase))
                    {
                        sql = useDesc ? sqlPerfilDescUpper : sqlPerfilStandardUpper;
                        result = await connection.QueryAsync<PerfilLegacy>(sql);
                    }
                    else
                    {
                        throw new InvalidOperationException($"Error ejecutando SQL: {sql}", qEx);
                    }
                }

                var list = result.ToList();
                _logger.LogTrace($"[LEGACY-REPO] GetAvailableProfilesAsync: Se recuperaron {list.Count} perfiles de la base de datos.");
                return list;
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetAvailableProfilesAsync: {ex.Message}", ex);
                return new List<PerfilLegacy>();
            }
        }

        public async Task<int> CreatePatientLegacyAsync(DatosPersonalesLegacy patient, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                string sql;
                if (_context.Database.IsSqlite())
                {
                    sql = @"
                        INSERT INTO datospersonales (Cedula, Nombre, Apellidos, Sexo, Fecha, Correo, TipoCorreo, Celular, Telefono, CodigoCelular, CodigoTelefono, Direccion) 
                        VALUES (@Cedula, @Nombre, @Apellidos, @Sexo, @Fecha, @Correo, @TipoCorreo, @Celular, @Telefono, @CodigoCelular, @CodigoTelefono, @Direccion);
                        SELECT last_insert_rowid();";
                }
                else
                {
                    sql = @"
                        INSERT INTO datospersonales (Cedula, Nombre, Apellidos, Sexo, Fecha, Correo, TipoCorreo, Celular, Telefono, CodigoCelular, CodigoTelefono, Direccion) 
                        VALUES (@Cedula, @Nombre, @Apellidos, @Sexo, @Fecha, @Correo, @TipoCorreo, @Celular, @Telefono, @CodigoCelular, @CodigoTelefono, @Direccion);
                        SELECT LAST_INSERT_ID();";
                }
                    
                var id = await connection.ExecuteScalarAsync<int>(sql, patient);
                patient.IdPersona = id;
                return id;
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] CreatePatientLegacyAsync: {ex.Message}", ex);
                return 0;
            }
        }

        public async Task<bool> UpdatePatientLegacyAsync(DatosPersonalesLegacy patient, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = @"
                    UPDATE datospersonales 
                    SET Cedula = @Cedula,
                        Nombre = @Nombre, 
                        Apellidos = @Apellidos, 
                        Celular = @Celular, 
                        Telefono = @Telefono, 
                        Sexo = @Sexo, 
                        Fecha = @Fecha, 
                        Correo = @Correo, 
                        TipoCorreo = @TipoCorreo, 
                        CodigoCelular = @CodigoCelular, 
                        CodigoTelefono = @CodigoTelefono,
                        Direccion = @Direccion
                    WHERE IdPersona = @IdPersona";

                var rows = await connection.ExecuteAsync(sql, patient);
                return rows > 0;
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] UpdatePatientLegacyAsync: {ex.Message}", ex);
                return false;
            }
        }

        public async Task<List<int>> GetLegacyAgreementsIdsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = "SELECT IDConvenio FROM convenios"; // Basado en el nombre estándar
                var result = await connection.QueryAsync<int>(sql);
                return result.ToList();
            }
            catch (global::System.Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetLegacyAgreementsIdsAsync: {ex.Message}", ex);
                return new List<int>();
            }
        }
 
        public async Task<int?> GetMuestraStatusAsync(int legacyOrderId, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                const string sql = "SELECT Muestra FROM ordenes WHERE IdOrden = @legacyOrderId LIMIT 1";
                return await connection.QueryFirstOrDefaultAsync<int?>(sql, new { legacyOrderId });
            }
            catch (Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetMuestraStatusAsync (Order: {legacyOrderId}): {ex.Message}", ex);
                return null;
            }
        }

        public async Task<List<(int IdPerfil, string Descripcion, bool TieneResultados)>> GetProfilesWithResultStatusAsync(int legacyOrderId, CancellationToken cancellationToken)
        {
            try
            {
                var connection = _context.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(cancellationToken);

                // 1. Obtener perfiles facturados para la orden (resiliente a NombrePerfil vs Descripcion y perfil vs Perfil)
                IEnumerable<dynamic> perfilesData;
                try
                {
                    const string sqlPerfilesNombre = @"SELECT pf.IdPerfil, p.NombrePerfil AS Descripcion 
                                                FROM perfilesfacturados pf 
                                                JOIN perfil p ON pf.IdPerfil = p.IdPerfil 
                                                WHERE pf.IdOrden = @legacyOrderId";
                    perfilesData = await connection.QueryAsync<dynamic>(sqlPerfilesNombre, new { legacyOrderId });
                }
                catch
                {
                    try
                    {
                        const string sqlPerfilesDesc = @"SELECT pf.IdPerfil, p.Descripcion AS Descripcion 
                                                    FROM perfilesfacturados pf 
                                                    JOIN perfil p ON pf.IdPerfil = p.IdPerfil 
                                                    WHERE pf.IdOrden = @legacyOrderId";
                        perfilesData = await connection.QueryAsync<dynamic>(sqlPerfilesDesc, new { legacyOrderId });
                    }
                    catch
                    {
                        const string sqlPerfilesFallback = @"SELECT pf.IdPerfil, p.NombrePerfil AS Descripcion 
                                                    FROM perfilesfacturados pf 
                                                    JOIN Perfil p ON pf.IdPerfil = p.IdPerfil 
                                                    WHERE pf.IdOrden = @legacyOrderId";
                        perfilesData = await connection.QueryAsync<dynamic>(sqlPerfilesFallback, new { legacyOrderId });
                    }
                }
                
                var perfiles = perfilesData.Select(x => new { IdPerfil = (int)x.IdPerfil, Descripcion = (string)(x.Descripcion ?? $"Perfil #{x.IdPerfil}") }).ToList();

                // 2. Obtener resultados de la orden
                const string sqlResultados = "SELECT IdAnalisis, ValorResultado FROM resultadospaciente WHERE IdOrden = @legacyOrderId";
                var resultadosData = await connection.QueryAsync<dynamic>(sqlResultados, new { legacyOrderId });
                var resultados = resultadosData.Select(x => new { IdAnalisis = (int)x.IdAnalisis, ValorResultado = (string)x.ValorResultado }).ToList();

                // 3. Obtener mapeo de perfiles a análisis
                const string sqlMapeo = "SELECT IdPerfil, IdAnalisis FROM perfilesanalisis";
                var mapeosData = await connection.QueryAsync<dynamic>(sqlMapeo);
                var mapeos = mapeosData.Select(x => new { IdPerfil = (int)x.IdPerfil, IdAnalisis = (int)x.IdAnalisis }).ToList();

                var result = new List<(int IdPerfil, string Descripcion, bool TieneResultados)>();
                foreach (var p in perfiles)
                {
                    var analisisIdsForPerfil = mapeos
                        .Where(m => m.IdPerfil == p.IdPerfil)
                        .Select(m => m.IdAnalisis)
                        .ToList();

                    bool tieneResultados = resultados
                        .Any(r => analisisIdsForPerfil.Contains(r.IdAnalisis) && !string.IsNullOrEmpty(r.ValorResultado));

                    result.Add((p.IdPerfil, p.Descripcion, tieneResultados));
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError($"[LEGACY ERROR] GetProfilesWithResultStatusAsync (Order: {legacyOrderId}): {ex.Message}", ex);
                return new List<(int IdPerfil, string Descripcion, bool TieneResultados)>();
            }
        }
    }
}
