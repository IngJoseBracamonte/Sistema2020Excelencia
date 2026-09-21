# Resiliencia Global de Fechas, GUIDs y Sanitización de Modelos (Pabellón y Admisión)

## 1. Executive Summary
Este documento describe la arquitectura global de sanitización de tipos y resiliencia de datos implementada para eliminar de raíz los errores `400 Bad Request` y `500 InvalidCastException` originados por incompatibilidades de tipos entre MySQL (fechas en cero `0000-00-00 00:00:00`), cadenas vacías en GUIDs/Fechas y deserialización en ASP.NET Core .NET 9. Se diseñó un esquema defensivo multicapa que opera a nivel de Driver MySQL, Convenciones Globales de Entity Framework Core, Convertidores JSON globales y Manejo Reactivo en Frontend (Angular Signals).

## 2. Architectural Blueprint

```mermaid
flowchart TD
    subgraph Frontend["Frontend (Angular 19+ Signals)"]
        UI["pabellon-gestion.component.ts"]
        State["Signals: guardandoCirugia, errorNuevaCirugia"]
        Relational["Preselección Relacional: areaClinicaId / sedeQuirofanoId"]
        UI --> State
        UI --> Relational
    end

    subgraph API["ASP.NET Core .NET 9 WebAPI"]
        JsonLayer["GlobalJsonConverters (AddJsonOptions)"]
        ConvDate["NullableDateTimeJsonConverter / DateTimeJsonConverter"]
        ConvGuid["GuidJsonConverter"]
        JsonLayer --> ConvDate
        JsonLayer --> ConvGuid
    end

    subgraph Application["Core.Application (MediatR CQRS)"]
        Command["CrearOrdenCirugiaCommandHandler"]
        Projections["Proyecciones Defensivas .Select()"]
        Command --> Projections
    end

    subgraph Infrastructure["Infrastructure & Persistence"]
        EFConv["EF Core ConfigureConventions"]
        ZeroConv["NullableDateTimeZeroConverter (DateTime.MinValue <-> null)"]
        ConnBuilder["ConnectionStringHelper (ConvertZeroDateTime=True)"]
        EFConv --> ZeroConv
    end

    subgraph Database["MySQL Database (Legacy & Modern)"]
        LegacyDates["Registros 0000-00-00 00:00:00 en Cuentas/Pacientes"]
        ModernTables["OrdenesCirugia, CuentasServicios, etc."]
    end

    Frontend -- "HTTP POST /api/Pabellon/Ordenes" --> JsonLayer
    JsonLayer -- "DTO deserializado y limpio" --> Command
    Command -- "Queries optimizadas" --> EFConv
    EFConv -- "MySqlConnector con ConvertZeroDateTime=True" --> Database
```

### Capas del Sistema de Sanitización Global

1. **Capa 1: Driver MySQL (`ConnectionStringHelper` & `MySqlDatabaseProvider`)**:
   - Se asegura de forma mandatoria la directiva `ConvertZeroDateTime=True` en todas las cadenas de conexión (`SatHospitalarioDbContext` y `SatHospitalarioIdentityDbContext`).
   - Evita que `MySqlConnector` lance `System.InvalidCastException: Unable to convert MySQL date/time to System.DateTime` al encontrar valores heredados de bases de datos legacy (`0000-00-00 00:00:00`).

2. **Capa 2: Convenciones Globales EF Core (`ConfigureConventions` & `GlobalDateTimeConverters`)**:
   - En `SatHospitalarioDbContext.ConfigureConventions`, se mapean globalmente todos los tipos `DateTime?` y `DateTime` mediante `NullableDateTimeZeroConverter` y `DateTimeZeroConverter`.
   - Cuando MySQL retorna `DateTime.MinValue` (debido a `ConvertZeroDateTime=True`), el convertidor de EF Core lo transforma automáticamente en `null` para campos anulables, previniendo excepciones lógicas de dominio.

3. **Capa 3: Convertidores JSON Globales de WebAPI (`GlobalJsonConverters`)**:
   - Registrados en `builder.Services.AddControllers().AddJsonOptions(...)`.
   - `NullableDateTimeJsonConverter`: Tolera cadenas vacías `""`, espacios, formatos ISO 8601 con/sin zona horaria, y `0000-00-00`, retornando `null` de forma segura.
   - `DateTimeJsonConverter`: Garantiza que valores inválidos retornen `DateTime.MinValue` o la fecha parseada sin arrojar `JsonException` (evitando el `400 Bad Request` automático del model binder).
   - `GuidJsonConverter`: Convierte `""` o `null` en `Guid.Empty` o `null` de forma resiliente.

4. **Capa 4: Desacoplamiento y Proyecciones en Application CQRS**:
   - En `CrearOrdenCirugiaCommandHandler`, se reemplazó la carga de entidades completas en métodos auxiliares (`ResolverCuentaIdAsync`, `AsignarCirujanoPrincipalAsync`, `AgregarRequisitosActivosAsync`) por proyecciones directas `.Select(x => ...)`.
   - Esto minimiza el impacto de columnas de fecha no normalizadas en tablas auxiliares y acelera el tiempo de respuesta.

5. **Capa 5: Frontend Reactivo con Angular Signals**:
   - En `pabellon-gestion.component.ts`, se implementaron los signals `guardandoCirugia` y `errorNuevaCirugia`.
   - El botón de guardado se deshabilita mientras se procesa la solicitud (`[disabled]="guardandoCirugia()"`).
   - El callback `error:` captura y desenmascara el mensaje de error del backend en una alerta visual (`bg-red-500/10 border-red-500/30 text-red-300`), impidiendo que el fallo suba al `global-error-handler.ts` de forma no controlada.

## 3. Core Technical Implementation

### A. Convertidores JSON Globales (`GlobalJsonConverters.cs`)
```csharp
public class NullableDateTimeJsonConverter : JsonConverter<DateTime?>
{
    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str) || str.StartsWith("0000-00-00")) return null;
            if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt;
        }
        return null;
    }
}
```

### B. Convenciones de EF Core (`SatHospitalarioDbContext.cs`)
```csharp
protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
{
    base.ConfigureConventions(configurationBuilder);
    configurationBuilder.Properties<DateTime?>().HaveConversion<NullableDateTimeZeroConverter>();
    configurationBuilder.Properties<DateTime>().HaveConversion<DateTimeZeroConverter>();
}
```

### C. Normalización de Connection String (`ConnectionStringHelper.cs`)
```csharp
builder.ConvertZeroDateTime = true;
builder.AllowUserVariables = true;
```

### D. Saneamiento Seguro de Fechas Cero en Base de Datos (`MySqlZeroDateSanitizer.cs`)
Bajo los modos `STRICT_TRANS_TABLES` y `NO_ZERO_DATE` de MySQL 5.7+/8.0+, cualquier comparación directa de una columna `DATETIME` contra el literal `'0000-00-00 00:00:00'` (`WHERE Columna = '0000-00-00 00:00:00'`) genera la excepción:
```
MySqlConnector.MySqlException (0x80004005): Incorrect datetime value: '0000-00-00 00:00:00' for column '...' at row 1
```
Esto ocurre porque MySQL intenta convertir el literal `'0000-00-00 00:00:00'` en un tipo binario `DATETIME`, lo cual está explícitamente prohibido por el validador de fechas del motor.

**Solución Implementada**:
Conversión de la columna a `CHAR` antes de la evaluación para realizar una comparación de cadenas pura, evitando el parser de fechas:
```sql
UPDATE CuentasServicios SET FechaCierre = NULL WHERE CAST(FechaCierre AS CHAR) LIKE '0000-00-00%';
UPDATE PacientesAdmision SET FechaNacimiento = NULL WHERE CAST(FechaNacimiento AS CHAR) LIKE '0000-00-00%';
```
Además, en `SystemDbInitializer`, la ejecución se realiza por sentencia aislada (en un bucle `foreach` con `try/catch` individual), garantizando que si una columna o tabla opcional difiere entre versiones de la base de datos, las demás tablas (`PacientesAdmision`, `CuentasServicios`, `CajasDiarias`, etc.) se sanean sin ser interrumpidas.

## 4. Security, Normalization & Quality
- **TDD Primero**: Se construyeron suites de pruebas completas en `ConnectionStringHelperTests.cs`, `GlobalJsonConvertersTests.cs`, `MySqlZeroDateSanitizerTests.cs`, `CrearOrdenCirugiaCommandHandlerTests.cs` y `pabellon-gestion.component.spec.ts`.
- **Base de Datos Normalizada**: Preselección en el frontend basada 100% en GUIDs (`areaClinicaId`, `medicoId`) y sin identificadores de texto plano.
- **Sin descripciones superfluas**: Mantiene las vistas limpias y ceñidas al diseño Glassmorphic/Tailwind existente.

## 5. Verification
- Pruebas unitarias backend: 100% aprobadas (`MySqlZeroDateSanitizerTests`, `ConnectionStringHelperTests`, `GlobalJsonConvertersTests`, etc.).
- Pruebas unitarias frontend: 100% aprobadas.
- Compilación Release WebAPI: 0 errores, 0 advertencias críticas.

