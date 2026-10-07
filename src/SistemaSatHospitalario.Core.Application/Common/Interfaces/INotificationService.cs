using System;
using System.Threading;
using System.Threading.Tasks;

using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Interfaces
{
    public interface INotificationService
    {
        Task SendValidationAlertAsync(string title, string message, string category, object? metadata = null, CancellationToken ct = default);
        Task SendNotificationToGroupAsync(string groupName, string title, string message, string category = "General", object? metadata = null, CancellationToken ct = default);
        Task CreatePersistentNotificationAsync(string title, string message, string type, Guid? targetUserGuidId = null, string? targetRole = null, string? actionUrl = null, CancellationToken ct = default);
        Task BroadcastARBalanceUpdateAsync(ARBalanceUpdateNotificationDto notification, CancellationToken ct = default);

    }
}
