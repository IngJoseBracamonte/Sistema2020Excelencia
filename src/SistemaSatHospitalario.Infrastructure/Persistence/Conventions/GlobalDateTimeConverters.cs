using System;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Conventions
{
    /// <summary>
    /// Convertidor de valores global para EF Core (Timestamps transaccionales UTC).
    /// Convierte fechas DateTime.MinValue o anteriores al año 1900 en null,
    /// y restaura DateTimeKind.Utc al materializar desde MySQL DATETIME(6) para que el serializador JSON
    /// emita el sufijo 'Z' y el navegador proyecte la hora exacta de Venezuela (UTC-4).
    /// </summary>
    public class NullableDateTimeZeroConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableDateTimeZeroConverter()
            : base(
                v => v,
                v => !v.HasValue || v.Value == DateTime.MinValue || v.Value.Year < 1900
                    ? null
                    : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc))
        {
        }
    }

    /// <summary>
    /// Convertidor de valores global para EF Core (Timestamps transaccionales UTC).
    /// Normaliza fechas DateTime obligatorias si provienen en cero de MySQL,
    /// y restaura DateTimeKind.Utc al leer desde MySQL DATETIME(6).
    /// </summary>
    public class DateTimeZeroConverter : ValueConverter<DateTime, DateTime>
    {
        public DateTimeZeroConverter()
            : base(
                v => v,
                v => v == DateTime.MinValue || v.Year < 1900
                    ? DateTime.MinValue
                    : DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }

    /// <summary>
    /// Convertidor para horarios de agenda y fechas calendario locales (sin huso horario UTC).
    /// Preserva DateTimeKind.Unspecified para que el serializador JSON no agregue sufijo 'Z'.
    /// </summary>
    public class LocalDateTimeZeroConverter : ValueConverter<DateTime, DateTime>
    {
        public LocalDateTimeZeroConverter()
            : base(
                v => DateTime.SpecifyKind(v, DateTimeKind.Unspecified),
                v => v == DateTime.MinValue || v.Year < 1900
                    ? DateTime.MinValue
                    : DateTime.SpecifyKind(v, DateTimeKind.Unspecified))
        {
        }
    }

    /// <summary>
    /// Convertidor nullable para fechas calendario locales (ej. FechaNacimiento, FechaVencimiento).
    /// Preserva DateTimeKind.Unspecified para evitar desfases de huso horario.
    /// </summary>
    public class NullableLocalDateTimeZeroConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableLocalDateTimeZeroConverter()
            : base(
                v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Unspecified) : null,
                v => !v.HasValue || v.Value == DateTime.MinValue || v.Value.Year < 1900
                    ? null
                    : DateTime.SpecifyKind(v.Value, DateTimeKind.Unspecified))
        {
        }
    }
}
