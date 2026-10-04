# Blueprint de Arquitectura: Resiliencia en Migraciones EF Core y SystemDbInitializer

## 1. Executive Summary
El arranque de la solución en contenedores Docker y entornos Cloud (Render, Aiven MySQL) experimentaba excepciones durante la ejecución de `_context.Database.MigrateAsync()` en `SystemDbInitializer.InitializeAsync()`. Este fallo se originaba por la estricta política gestionada `sql_require_primary_key = ON`, sumada a la ausencia de sincronización previa en `__EFMigrationsHistory` cuando columnas o tablas base ya existían en bases de datos heredadas o restauradas. La solución implementa un bypass de sesión a nivel de conexión, conciliación defensiva e idempotente de metadatos de migración, y ordenamiento estricto de saneamiento DDL.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    participant Host as WebAPI Host Bootstrapper
    participant Init as SystemDbInitializer
    participant Conn as DbConnection (Pomelo MySql)
    participant Hist as __EFMigrationsHistory
    participant EF as EF Core Migrator
    participant Seeds as Seeders (Config, Tasa, Audit)

    Host->>Init: InitializeAsync()
    alt Provider es Relacional (MySQL)
        Init->>Conn: OpenAsync()
        Init->>Conn: SET SESSION sql_require_primary_key = 0;
        Init->>Hist: CREATE TABLE IF NOT EXISTS __EFMigrationsHistory
        Note over Init,Hist: Conciliación Idempotente (Baseline Sync)
        Init->>Hist: INSERT IGNORE 20260911160227_NombreDeLaMigracion (Si AbonosRecibos existe)
        Init->>Hist: INSERT IGNORE 20260925050343_AddIvaAndRetenciones... (Si MontoBaseImponibleUSD existe)
        Init->>Hist: INSERT IGNORE 20260928173433_AddTasaCambio... (Si TasaCambio existe)
        Init->>Hist: INSERT IGNORE 20260928180607_AddPorcentajeRetencionIva... (Si PorcentajeRetencionIva existe)
        Init->>EF: MigrateAsync() (Solo aplica migraciones no conciliadas)
    end
    Init->>Init: RemediateLegacyColumnsAsync()
    Init->>Seeds: SeedConfiguracionAsync(), SeedTasaCambioAsync(), etc.
    Init-->>Host: Base de datos inicializada correctamente
```

## 3. Core Technical Implementation

### A. Bypass de Política de Sesión y Verificación de BD
En nubes gestionadas (Aiven, DigitalOcean, Azure), la directiva `sql_require_primary_key = 1` bloquea operaciones DDL de EF Core que generan tablas auxiliares o tablas temporales:

```csharp
var connection = _context.Database.GetDbConnection();
if (connection.State != System.Data.ConnectionState.Open)
{
    await connection.OpenAsync();
}

using (var cmd = connection.CreateCommand())
{
    cmd.CommandText = "SET SESSION sql_require_primary_key = 0;";
    await cmd.ExecuteNonQueryAsync();
}
```

### B. Conciliación Idempotente de Migraciones Baseline
Si una base de datos ya contiene físicamente tablas (`AbonosRecibos`) o columnas (`TasaCambio`, `PorcentajeRetencionIva`, `MontoBaseImponibleUSD`) pero la tabla `__EFMigrationsHistory` carece del registro histórico correspondiente (común tras restauraciones o ejecuciones de scripts DDL manuales), EF Core intentará volver a crearlas arrojando errores `1050 Table already exists` o `1060 Duplicate column name`.

El método `EnsureSessionPolicyAndBaselineMigrationsAsync` valida la existencia física en `information_schema` y registra la migración en `__EFMigrationsHistory` antes de invocar `MigrateAsync()`:

```csharp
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
```

### C. Secuencia de Ejecución Reordenada
1. **Preparación de Sesión y Conciliación**: Crea la base de datos si no existe, ajusta `sql_require_primary_key = 0`, y pre-sincroniza `__EFMigrationsHistory`.
2. **Aplicación de Migraciones (`MigrateAsync`)**: Ejecuta únicamente las migraciones verdaderamente pendientes.
3. **Remediación de Columnas Legacy (`RemediateLegacyColumnsAsync`)**: Opera sobre tablas cuya existencia está garantizada, aplicando nullabilidad, compatibilidad 3FN y saneamiento de fechas cero `0000-00-00 00:00:00`.
4. **Sembrado de Datos Base (Seeds)**: Configuración general, tasa de cambio y categorías de insumo.

## 4. Security & Reliability Analysis
- **Prevención de Inyección SQL (SonarQube csharpsquid:S2077)**: La reconciliación utiliza parámetros tipados (`@migId`) y la creación de la base de datos valida el nombre contra una expresión regular alfanumérica estricta (`^[a-zA-Z0-9_]+$`).
- **Compatibilidad con Entornos de Prueba**: Si el contexto utiliza `UseInMemoryDatabase` o un proveedor no relacional, las llamadas a APIs relacionales son eludidas de forma transparente (`_context.Database.IsRelational()`), preservando el aislamiento de pruebas unitarias.
- **Idempotencia Garantizada**: Múltiples arranques concurrentes o reinicios del contenedor no duplican registros ni provocan bloqueos en MySQL.

## 5. Senior Recommendations
1. **Evitar Scripts DDL Manuales sin Registro de Migración**: Cada alteración de esquema realizada por procedimientos de remediación debe registrar de inmediato su identificador correspondiente en `__EFMigrationsHistory`.
2. **Monitoreo de Logs de Inicialización**: Mantener el patrón de logging `LogWarning` defensivo para no impedir el levantamiento del contenedor (`degraded mode`) ante contingencias de red transitorias.
