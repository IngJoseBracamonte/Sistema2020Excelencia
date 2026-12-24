using System;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    /// <summary>
    /// [PHASE-6] Standardized Provider for Date/Time operations.
    /// Prevents "Manual Offset Bugs" by centralizing Hospital Local Time logic.
    /// </summary>
    public interface IDateTimeProvider
    {
        /// <summary>
        /// Precise UTC Now.
        /// </summary>
        DateTime UtcNow { get; }

        /// <summary>
        /// Local wall-clock time configured on the server/container (TZ).
        /// </summary>
        DateTime HospitalNow { get; }

        /// <summary>
        /// Start of the current server-local day converted to UTC.
        /// </summary>
        DateTime TodayUtc { get; }

        /// <summary>
        /// Start of the next server-local day converted to UTC.
        /// </summary>
        DateTime TomorrowUtc { get; }
    }
}
