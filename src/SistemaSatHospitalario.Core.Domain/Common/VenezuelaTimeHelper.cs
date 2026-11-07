using System;

namespace SistemaSatHospitalario.Core.Domain.Common
{
    /// <summary>
    /// Utilidad de dominio para normalizar fechas y horas al huso horario operativo del hospital
    /// en Venezuela (America/Caracas, UTC-4 fijo sin horario de verano).
    /// </summary>
    public static class VenezuelaTimeHelper
    {
        public const int OffsetHours = -4;
        public static readonly TimeSpan VenezuelaOffset = TimeSpan.FromHours(OffsetHours);

        /// <summary>
        /// Retorna la fecha y hora actual de Venezuela (UTC-4) con DateTimeKind.Unspecified (reloj de pared local).
        /// </summary>
        public static DateTime Now()
        {
            return DateTime.SpecifyKind(DateTime.UtcNow.AddHours(OffsetHours), DateTimeKind.Unspecified);
        }

        /// <summary>
        /// Retorna la fecha actual (00:00:00) de Venezuela (UTC-4).
        /// </summary>
        public static DateTime Today()
        {
            return Now().Date;
        }

        /// <summary>
        /// Convierte un DateTime a la hora local de Venezuela (UTC-4) si su Kind es Utc.
        /// Si ya es Local o Unspecified, preserva su valor de reloj de pared.
        /// </summary>
        public static DateTime ToVenezuelaTime(DateTime value)
        {
            if (value == DateTime.MinValue || value == DateTime.MaxValue)
            {
                return value;
            }

            if (value.Kind == DateTimeKind.Utc)
            {
                return DateTime.SpecifyKind(value.AddHours(OffsetHours), DateTimeKind.Unspecified);
            }

            return value;
        }
    }
}

