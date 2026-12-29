using System;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public readonly record struct CierreGuardiaDateRangeResult(
        DateTime DesdeLocal,
        DateTime HastaLocal,
        DateTime DesdeUtc,
        DateTime HastaUtc);

    /// <summary>Convierte ventanas de guardia en hora de Venezuela (UTC-4) a UTC sin depender del SO.</summary>
    public static class CierreGuardiaDateRange
    {
        public static CierreGuardiaDateRangeResult FromVenezuela(
            DateTime fechaDesde,
            TimeSpan horaDesde,
            DateTime fechaHasta,
            TimeSpan horaHasta)
        {
            if (horaDesde < TimeSpan.Zero || horaDesde >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException(nameof(horaDesde));
            if (horaHasta < TimeSpan.Zero || horaHasta >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException(nameof(horaHasta));

            var desdeLocal = DateTime.SpecifyKind(fechaDesde.Date.Add(horaDesde), DateTimeKind.Unspecified);
            var hastaLocal = DateTime.SpecifyKind(fechaHasta.Date.Add(horaHasta), DateTimeKind.Unspecified);

            // Si ambos extremos tienen la misma fecha y la hora final es anterior/igual,
            // se interpreta como una guardia que cruza medianoche.
            if (hastaLocal <= desdeLocal && fechaHasta.Date == fechaDesde.Date)
                hastaLocal = hastaLocal.AddDays(1);

            if (hastaLocal <= desdeLocal)
                throw new ArgumentException("El rango de fechas y horas de la guardia es inválido.");

            // 00:00 en Venezuela (UTC-4) corresponde a 04:00 UTC.
            var desdeUtc = DateTime.SpecifyKind(desdeLocal, DateTimeKind.Utc).AddHours(4);
            var hastaUtc = DateTime.SpecifyKind(hastaLocal, DateTimeKind.Utc).AddHours(4);

            return new CierreGuardiaDateRangeResult(desdeLocal, hastaLocal, desdeUtc, hastaUtc);
        }

        public static DateTime ToVenezuelaTime(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc)
                return DateTime.SpecifyKind(value.AddHours(-4), DateTimeKind.Unspecified);

            return DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        }
    }
}
