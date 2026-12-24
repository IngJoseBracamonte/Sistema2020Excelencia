using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class ConsumoServicioRealizado
    {
        public Guid Id { get; private set; }
        public Guid DetalleServicioCuentaId { get; private set; }
        public Guid InsumoId { get; private set; }
        public decimal CantidadConsumidaBase { get; private set; }
        public decimal CostoTotalUSD { get; private set; }
        public DateTime FechaConsumo { get; private set; }

        // Persist the exact warehouse that was debited so a cancellation returns stock to the same site.
        // Nullable to support consumption records created before this field existed.
        public Guid? SedeId { get; private set; }
        public DateTime? FechaReversion { get; private set; }
        public bool EstaRevertido => FechaReversion.HasValue;

        public virtual DetalleServicioCuenta DetalleServicioCuenta { get; private set; }
        public virtual Insumo Insumo { get; private set; }

        protected ConsumoServicioRealizado() { }

        public ConsumoServicioRealizado(
            Guid detalleServicioCuentaId,
            Guid insumoId,
            decimal cantidadConsumidaBase,
            decimal costoTotalUSD,
            Guid? sedeId = null)
        {
            Id = Guid.NewGuid();
            DetalleServicioCuentaId = detalleServicioCuentaId;
            InsumoId = insumoId;
            CantidadConsumidaBase = cantidadConsumidaBase;
            CostoTotalUSD = costoTotalUSD;
            FechaConsumo = DateTime.UtcNow;
            SedeId = sedeId.HasValue && sedeId.Value != Guid.Empty ? sedeId : null;
        }

        public void AsignarSedeReversion(Guid sedeId)
        {
            if (sedeId == Guid.Empty)
                throw new ArgumentException("La sede de reingreso no puede ser vacía.", nameof(sedeId));

            if (SedeId.HasValue && SedeId.Value != sedeId)
                throw new InvalidOperationException("No se puede cambiar la sede original del consumo.");

            SedeId = sedeId;
        }

        /// <summary>
        /// Marca el consumo como revertido una sola vez. Repetir la anulación no vuelve a sumar stock.
        /// </summary>
        public bool MarcarComoRevertido(DateTime? fechaReversion = null)
        {
            if (FechaReversion.HasValue)
                return false;

            FechaReversion = fechaReversion ?? DateTime.UtcNow;
            return true;
        }
    }
}
