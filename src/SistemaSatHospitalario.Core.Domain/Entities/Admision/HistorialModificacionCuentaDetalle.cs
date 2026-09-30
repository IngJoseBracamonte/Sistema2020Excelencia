using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct ModificacionDetalleMontos(
        decimal PrecioAnterior,
        decimal PrecioNuevo,
        decimal HonorarioAnterior,
        decimal HonorarioNuevo,
        decimal CantidadAnterior,
        decimal CantidadNueva);

    public class HistorialModificacionCuentaDetalle
    {
        public Guid Id { get; private set; }
        public Guid HistorialModificacionCuentaId { get; private set; }
        public Guid DetalleServicioId { get; private set; }
        public decimal PrecioAnterior { get; private set; }
        public decimal PrecioNuevo { get; private set; }
        public decimal HonorarioAnterior { get; private set; }
        public decimal HonorarioNuevo { get; private set; }
        public decimal CantidadAnterior { get; private set; }
        public decimal CantidadNueva { get; private set; }

        public virtual HistorialModificacionCuenta HistorialModificacionCuenta { get; private set; } = null!;
        public virtual DetalleServicioCuenta DetalleServicio { get; private set; } = null!;

        private HistorialModificacionCuentaDetalle() { }

        public HistorialModificacionCuentaDetalle(
            Guid historialModificacionCuentaId, 
            Guid detalleServicioId, 
            ModificacionDetalleMontos montos)
        {
            if (historialModificacionCuentaId == Guid.Empty) throw new ArgumentException("El historial es requerido.", nameof(historialModificacionCuentaId));
            if (detalleServicioId == Guid.Empty) throw new ArgumentException("El detalle de servicio es requerido.", nameof(detalleServicioId));

            Id = Guid.NewGuid();
            HistorialModificacionCuentaId = historialModificacionCuentaId;
            DetalleServicioId = detalleServicioId;
            PrecioAnterior = montos.PrecioAnterior;
            PrecioNuevo = montos.PrecioNuevo;
            HonorarioAnterior = montos.HonorarioAnterior;
            HonorarioNuevo = montos.HonorarioNuevo;
            CantidadAnterior = montos.CantidadAnterior;
            CantidadNueva = montos.CantidadNueva;
        }
    }
}