using System;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    /// <summary>Provides clock values using the timezone configured on the server/container.</summary>
    public class MachineDateTimeProvider : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow;

        public DateTime HospitalNow => VenezuelaTimeHelper.Now();

        public DateTime TodayUtc => LocalDateToUtc(HospitalNow.Date);

        public DateTime TomorrowUtc => LocalDateToUtc(HospitalNow.Date.AddDays(1));

        private static DateTime LocalDateToUtc(DateTime localDate)
        {
            var localMidnight = DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified);
            return TimeZoneInfo.ConvertTimeToUtc(localMidnight, TimeZoneInfo.Local);
        }
    }
}
