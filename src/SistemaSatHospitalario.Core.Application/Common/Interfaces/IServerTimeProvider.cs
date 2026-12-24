using System;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    /// <summary>
    /// Returns server-local wall-clock time. It can optionally prefer the native MySQL host clock.
    /// </summary>
    public interface IServerTimeProvider
    {
        Task<DateTime> GetNowAsync(CancellationToken cancellationToken = default);
    }
}
