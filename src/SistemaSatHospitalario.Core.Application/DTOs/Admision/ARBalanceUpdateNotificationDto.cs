using System;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public record ARBalanceUpdateNotificationDto(
        Guid ArId,
        Guid CuentaId,
        decimal MontoTotal,
        decimal MontoPagado,
        decimal SaldoPendiente,
        string Estado,
        Guid? UsuarioId = null
    );
}
