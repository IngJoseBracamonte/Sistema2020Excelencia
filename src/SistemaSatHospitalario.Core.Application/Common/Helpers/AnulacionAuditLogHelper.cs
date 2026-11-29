using System;
using System.Threading;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public static class AnulacionAuditLogHelper
    {
        public const string AnulacionPagoPaciente = "ANULACION_PAGO_PACIENTE";
        public const string RestauracionPagoPaciente = "RESTAURACION_PAGO_PACIENTE";
        public const string AnulacionPagoProveedor = "ANULACION_PAGO_PROVEEDOR";
        public const string RestauracionPagoProveedor = "RESTAURACION_PAGO_PROVEEDOR";
        public const string AnulacionOrdenCompra = "ANULACION_ORDEN_COMPRA";
        public const string RestauracionOrdenCompra = "RESTAURACION_ORDEN_COMPRA";

        public static readonly string[] AccionesAnulacion =
        {
            AnulacionPagoPaciente,
            RestauracionPagoPaciente,
            AnulacionPagoProveedor,
            RestauracionPagoProveedor,
            AnulacionOrdenCompra,
            RestauracionOrdenCompra
        };

        public static async Task RegistrarEventoAsync(
            IApplicationDbContext context,
            IUserAuditLogger? fileAuditLogger,
            Guid? usuarioId,
            string? usuarioNombre,
            string actionType,
            Guid entidadReferenciaId,
            string estadoAnteriorResumen,
            string descripcionDetalle,
            CancellationToken cancellationToken)
        {
            var actor = !string.IsNullOrWhiteSpace(usuarioNombre)
                ? usuarioNombre.Trim()
                : (usuarioId.HasValue && usuarioId.Value != Guid.Empty ? usuarioId.Value.ToString() : "Administrador");

            var validUserId = (usuarioId.HasValue && usuarioId.Value != Guid.Empty) ? usuarioId : null;

            if (context.AuditLogs != null)
            {
                var auditLog = new AuditLog(
                    actionType: actionType,
                    usuarioIdentityId: validUserId,
                    oldValue: $"Operador: {actor} | EntidadId: {entidadReferenciaId} | Previo: {estadoAnteriorResumen}",
                    newValue: descripcionDetalle);

                await context.AuditLogs.AddAsync(auditLog, cancellationToken);
            }

            if (fileAuditLogger != null)
            {
                await fileAuditLogger.LogActionAsync(
                    actor,
                    actionType,
                    entidadReferenciaId,
                    descripcionDetalle);
            }
        }
    }
}
