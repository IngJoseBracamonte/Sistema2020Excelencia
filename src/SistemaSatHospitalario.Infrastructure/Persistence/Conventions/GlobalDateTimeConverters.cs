using System;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Conventions
{
    /// <summary>
    /// Convertidor de valores global para EF Core.
    /// Convierte fechas DateTime.MinValue o anteriores al año 1900
    /// (típicamente originadas por '0000-00-00 00:00:00' en MySQL) en null para todos los campos DateTime?.
    /// </summary>
    public class NullableDateTimeZeroConverter : ValueConverter<DateTime?, DateTime?>
    {
        public NullableDateTimeZeroConverter()
            : base(
                v => v,
                v => v.HasValue && (v.Value == DateTime.MinValue || v.Value.Year < 1900) ? null : v)
        {
        }
    }

    /// <summary>
    /// Convertidor de valores global para EF Core.
    /// Normaliza fechas DateTime obligatorias si provienen en cero de MySQL.
    /// </summary>
    public class DateTimeZeroConverter : ValueConverter<DateTime, DateTime>
    {
        public DateTimeZeroConverter()
            : base(
                v => v,
                v => v == DateTime.MinValue || v.Year < 1900 ? DateTime.MinValue : v)
        {
        }
    }
}
