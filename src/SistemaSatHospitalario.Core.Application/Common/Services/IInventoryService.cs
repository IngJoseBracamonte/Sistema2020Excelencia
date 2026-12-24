using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Common.Services
{
    public readonly record struct DeductServiceContext(
        Guid DetalleId,
        Guid ServiceId,
        string ServiceCodigo,
        string ServiceDescripcion,
        decimal CantidadServicio,
        Guid CuentaId,
        Guid? SedeId = null,
        Guid? UsuarioCargaId = null);

    public readonly record struct RecordMovementParams(
        Guid InsumoId,
        Guid SedeId,
        string TipoMovimiento,
        decimal CantidadOriginal,
        UnidadMedidaEnum UnidadMedidaOriginal,
        Guid? UsuarioId,
        string Motivo);

    public interface IInventoryService
    {
        Task DeductInventoryForServiceDetailAsync(
            DeductServiceContext context,
            CancellationToken cancellationToken);

        /// <summary>
        /// Returns the components consumed by one service detail to their original warehouse.
        /// Changes are tracked but not saved; the caller persists the cancellation atomically.
        /// </summary>
        Task<int> RestoreInventoryForServiceDetailAsync(
            Guid detalleId,
            Guid cuentaId,
            Guid? usuarioId,
            CancellationToken cancellationToken);

        Task RecordMovementAsync(
            RecordMovementParams movementParams,
            CancellationToken cancellationToken);

        Task RecordDiscardAsync(
            Guid insumoId,
            decimal cantidad,
            string motivo,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            Guid? sedeId = null,
            CancellationToken cancellationToken = default);

        Task PerformClosingAsync(
            Guid sedeId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            string observaciones,
            List<CierreDetalleInputDto> detalles,
            CancellationToken cancellationToken);

        Task DispatchPedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            Dictionary<Guid, decimal>? cantidadesAprobadas = null,
            Dictionary<Guid, string>? observacionesPorDetalle = null,
            CancellationToken cancellationToken = default);

        Task RejectPedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            string motivo,
            CancellationToken cancellationToken = default);

        Task ReceivePedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            Dictionary<Guid, decimal> discrepancias,
            CancellationToken cancellationToken = default);
    }

    public record CierreDetalleInputDto(Guid InsumoId, decimal StockReal);
}
