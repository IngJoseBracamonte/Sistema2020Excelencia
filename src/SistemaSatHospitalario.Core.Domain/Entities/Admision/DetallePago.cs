using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class DetallePago
    {
        public Guid Id { get; protected set; }
        public Guid ReciboFacturaId { get; protected set; }
        public Guid? MetodoPagoId { get; protected set; }
        public string ReferenciaBancaria { get; protected set; }
        public decimal MontoAbonadoMoneda { get; protected set; }
        public decimal EquivalenteAbonadoBase { get; protected set; }
        public decimal TasaCambioAplicada { get; protected set; }
        public DateTime FechaPago { get; protected set; }
        public Guid? UsuarioCargaId { get; protected set; }
        public Guid? LiquidacionLoteId { get; protected set; }

        // Auditoría de Anulación Reversible (3FN Pura)
        public bool Anulado { get; protected set; }
        public DateTime? FechaAnulacion { get; protected set; }
        public Guid? UsuarioAnulacionId { get; protected set; }
        public string? MotivoAnulacion { get; protected set; }

        public ReciboFactura ReciboFactura { get; protected set; }
        public virtual LiquidacionLoteCxC? LiquidacionLote { get; protected set; }

        [System.ComponentModel.DataAnnotations.Schema.ForeignKey(nameof(MetodoPagoId))]
        public virtual CatalogoMetodoPago? MetodoPagoNav { get; protected set; }

        protected DetallePago() { }

        public DetallePago(Guid reciboFacturaId, Guid? metodoPagoId, string referenciaBancaria, decimal montoAbonadoMoneda, decimal equivalenteAbonadoBase, decimal tasaCambioAplicada, Guid? usuarioCargaId)
        {
            if (montoAbonadoMoneda == 0) throw new ArgumentException("El monto no puede ser 0.");
            Id = Guid.NewGuid();
            ReciboFacturaId = reciboFacturaId;
            MetodoPagoId = metodoPagoId;
            ReferenciaBancaria = referenciaBancaria;
            MontoAbonadoMoneda = montoAbonadoMoneda;
            EquivalenteAbonadoBase = equivalenteAbonadoBase;
            TasaCambioAplicada = tasaCambioAplicada;
            UsuarioCargaId = usuarioCargaId;
            FechaPago = DateTime.UtcNow;
            Anulado = false;
        }

        public void VincularLiquidacionLote(Guid liquidacionLoteId)
        {
            if (liquidacionLoteId != Guid.Empty)
            {
                LiquidacionLoteId = liquidacionLoteId;
            }
        }

        public void Anular(Guid? usuarioId, string motivo)
        {
            if (Anulado)
                throw new InvalidOperationException("El registro de pago ya se encuentra anulado.");

            if (string.IsNullOrWhiteSpace(motivo))
                throw new ArgumentException("El motivo de anulación es obligatorio.", nameof(motivo));

            Anulado = true;
            FechaAnulacion = DateTime.UtcNow;
            UsuarioAnulacionId = (usuarioId.HasValue && usuarioId.Value != Guid.Empty) ? usuarioId : null;
            MotivoAnulacion = motivo.Trim();
        }

        public void Restaurar()
        {
            if (!Anulado)
                throw new InvalidOperationException("El registro de pago no se encuentra anulado.");

            Anulado = false;
            FechaAnulacion = null;
            UsuarioAnulacionId = null;
            MotivoAnulacion = null;
        }
    }
}
