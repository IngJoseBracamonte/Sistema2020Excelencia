using System;

namespace SistemaSatHospitalario.Core.Domain.Common
{
    /// <summary>
    /// Normaliza las fechas de pared usando la zona horaria local configurada en el host/contenedor.
    /// La zona horaria se establece mediante TZ en Docker; no se aplica un offset fijo.
    /// </summary>
    public static class VenezuelaTimeHelper
    {
        // Se conservan por compatibilidad con consumidores antiguos. No se utilizan para conversiones.
        public const int OffsetHours = -4;
        public static readonly TimeSpan VenezuelaOffset = TimeSpan.FromHours(OffsetHours);

        /// <summary>Hora local del servidor como reloj de pared (sin sufijo UTC en la serialización).</summary>
        public static DateTime Now()
        {
            return DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
        }

        /// <summary>Fecha local actual del servidor.</summary>
        public static DateTime Today()
        {
            return Now().Date;
        }

        /// <summary>
        /// Convierte marcas UTC a la zona horaria local configurada en el servidor.
        /// Los valores Local o Unspecified se conservan porque ya representan hora de pared.
        /// </summary>
        public static DateTime ToVenezuelaTime(DateTime value)
        {
            if (value == DateTime.MinValue || value == DateTime.MaxValue)
                return value;

            if (value.Kind == DateTimeKind.Utc)
                return TimeZoneInfo.ConvertTimeFromUtc(value, TimeZoneInfo.Local);

            return value;
        }
    }
}
