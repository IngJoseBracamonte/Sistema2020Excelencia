using System;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Domain.State
{
    /// <summary>
    /// Contrato del Patrón State (GoF) para el ciclo de vida y transiciones financieras de CuentaPorCobrar.
    /// Protege invariantes de dominio, previene sobrecobros / dobles cobros y maneja tolerancias de redondeo en USD.
    /// </summary>
    public interface ICuentaPorCobrarState
    {
        string NombreEstado { get; }

        void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD);
        void LiquidarTotal(CuentaPorCobrar cuenta);
        void Auditar(CuentaPorCobrar cuenta, Guid? usuarioId, string? usuarioAlias);
        void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId);
        void ActualizarMontoTotal(CuentaPorCobrar cuenta, decimal nuevoTotalUSD);
    }

    public abstract class BaseCuentaPorCobrarState : ICuentaPorCobrarState
    {
        public abstract string NombreEstado { get; }

        protected const decimal ToleranciaCentavosUSD = 0.005m;

        protected static Guid ValidarUsuarioAutenticado(Guid? usuarioId)
        {
            if (!usuarioId.HasValue || usuarioId.Value == Guid.Empty)
            {
                throw new ArgumentException("La operación requiere un usuario autenticado válido en el sistema.", nameof(usuarioId));
            }

            return usuarioId.Value;
        }

        public virtual void Auditar(CuentaPorCobrar cuenta, Guid? usuarioId, string? usuarioAlias)
        {
            var id = ValidarUsuarioAutenticado(usuarioId);
            cuenta.SetAuditoriaInternal(id, usuarioAlias);
        }

        public virtual void ActualizarMontoTotal(CuentaPorCobrar cuenta, decimal nuevoTotalUSD)
        {
            if (nuevoTotalUSD < 0)
                throw new ArgumentException("El monto total de la cuenta no puede ser negativo.", nameof(nuevoTotalUSD));

            cuenta.SetMontoTotalInternal(nuevoTotalUSD);

            if (cuenta.MontoPagadoBase >= (cuenta.MontoTotalBase - ToleranciaCentavosUSD) && cuenta.MontoTotalBase > 0)
            {
                cuenta.SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
            }
            else if (cuenta.MontoPagadoBase > 0)
            {
                cuenta.SetEstadoInternal(EstadoConstants.Parcial, new ParcialARState());
            }
            else
            {
                cuenta.SetEstadoInternal(EstadoConstants.Pendiente, new PendienteARState());
            }
        }

        public abstract void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD);
        public abstract void LiquidarTotal(CuentaPorCobrar cuenta);
        public abstract void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId);
    }

    public class PendienteARState : BaseCuentaPorCobrarState
    {
        public override string NombreEstado => EstadoConstants.Pendiente;

        public override void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD)
        {
            if (montoAbonoUSD <= 0)
                throw new ArgumentException("El monto a abonar debe ser estrictamente mayor a cero.", nameof(montoAbonoUSD));

            decimal saldoRestante = cuenta.SaldoPendienteBase;
            if (montoAbonoUSD > (saldoRestante + ToleranciaCentavosUSD))
            {
                throw new InvalidOperationException($"El monto del abono ($ {montoAbonoUSD:N2}) supera el saldo pendiente de la cuenta ($ {saldoRestante:N2}).");
            }

            decimal nuevoPagado = cuenta.MontoPagadoBase + montoAbonoUSD;

            if (nuevoPagado >= (cuenta.MontoTotalBase - ToleranciaCentavosUSD))
            {
                cuenta.SetMontoPagadoInternal(cuenta.MontoTotalBase);
                cuenta.SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
            }
            else
            {
                cuenta.SetMontoPagadoInternal(nuevoPagado);
                cuenta.SetEstadoInternal(EstadoConstants.Parcial, new ParcialARState());
            }
        }

        public override void LiquidarTotal(CuentaPorCobrar cuenta)
        {
            cuenta.SetMontoPagadoInternal(cuenta.MontoTotalBase);
            cuenta.SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
        }

        public override void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId)
        {
            ValidarUsuarioAutenticado(usuarioId);
            if (string.IsNullOrWhiteSpace(motivo))
                throw new ArgumentException("El motivo de anulación es requerido.", nameof(motivo));

            cuenta.SetEstadoInternal(EstadoConstants.Anulada, new AnuladaARState());
        }
    }

    public class ParcialARState : BaseCuentaPorCobrarState
    {
        public override string NombreEstado => EstadoConstants.Parcial;

        public override void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD)
        {
            if (montoAbonoUSD <= 0)
                throw new ArgumentException("El monto a abonar debe ser estrictamente mayor a cero.", nameof(montoAbonoUSD));

            decimal saldoRestante = cuenta.SaldoPendienteBase;
            if (montoAbonoUSD > (saldoRestante + ToleranciaCentavosUSD))
            {
                throw new InvalidOperationException($"El monto del abono ($ {montoAbonoUSD:N2}) supera el saldo pendiente de la cuenta ($ {saldoRestante:N2}).");
            }

            decimal nuevoPagado = cuenta.MontoPagadoBase + montoAbonoUSD;

            if (nuevoPagado >= (cuenta.MontoTotalBase - ToleranciaCentavosUSD))
            {
                cuenta.SetMontoPagadoInternal(cuenta.MontoTotalBase);
                cuenta.SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
            }
            else
            {
                cuenta.SetMontoPagadoInternal(nuevoPagado);
                cuenta.SetEstadoInternal(EstadoConstants.Parcial, this);
            }
        }

        public override void LiquidarTotal(CuentaPorCobrar cuenta)
        {
            cuenta.SetMontoPagadoInternal(cuenta.MontoTotalBase);
            cuenta.SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
        }

        public override void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId)
        {
            throw new InvalidOperationException("No se puede anular una cuenta con abonos parciales registrados sin reversar o devolver previamente los cobros.");
        }
    }

    public class CobradaARState : BaseCuentaPorCobrarState
    {
        public override string NombreEstado => EstadoConstants.Cobrada;

        public override void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD)
        {
            throw new InvalidOperationException("Operación denegada: La cuenta por cobrar ya se encuentra totalmente saldada/cobrada. No admite abonos adicionales.");
        }

        public override void LiquidarTotal(CuentaPorCobrar cuenta)
        {
            // Idempotente o no-op si ya está cobrada
        }

        public override void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId)
        {
            throw new InvalidOperationException("Operación denegada: No se puede anular una cuenta que ya ha sido completamente cobrada y liquidada.");
        }

        public override void ActualizarMontoTotal(CuentaPorCobrar cuenta, decimal nuevoTotalUSD)
        {
            throw new InvalidOperationException("Operación denegada: No se puede modificar el monto total de una cuenta que ya fue cobrada y cerrada.");
        }
    }

    public class AnuladaARState : BaseCuentaPorCobrarState
    {
        public override string NombreEstado => EstadoConstants.Anulada;

        public override void RegistrarAbono(CuentaPorCobrar cuenta, decimal montoAbonoUSD)
        {
            throw new InvalidOperationException("Operación denegada: La cuenta por cobrar se encuentra anulada.");
        }

        public override void LiquidarTotal(CuentaPorCobrar cuenta)
        {
            throw new InvalidOperationException("Operación denegada: La cuenta por cobrar se encuentra anulada.");
        }

        public override void Anular(CuentaPorCobrar cuenta, string motivo, Guid? usuarioId)
        {
            // Ya anulada
        }

        public override void ActualizarMontoTotal(CuentaPorCobrar cuenta, decimal nuevoTotalUSD)
        {
            throw new InvalidOperationException("Operación denegada: No se puede modificar el monto de una cuenta anulada.");
        }
    }

    public static class CuentaPorCobrarStateFactory
    {
        public static ICuentaPorCobrarState GetState(string? estado, decimal total = 0, decimal pagado = 0)
        {
            if (string.Equals(estado, EstadoConstants.Cobrada, StringComparison.OrdinalIgnoreCase))
                return new CobradaARState();

            if (string.Equals(estado, EstadoConstants.Parcial, StringComparison.OrdinalIgnoreCase))
                return new ParcialARState();

            if (string.Equals(estado, EstadoConstants.Anulada, StringComparison.OrdinalIgnoreCase))
                return new AnuladaARState();

            if (string.Equals(estado, EstadoConstants.Pendiente, StringComparison.OrdinalIgnoreCase))
            {
                if (total > 0 && pagado >= (total - 0.005m))
                    return new CobradaARState();
                if (pagado > 0)
                    return new ParcialARState();
                return new PendienteARState();
            }

            // Fallback resiliente según saldos
            if (total > 0 && pagado >= (total - 0.005m))
                return new CobradaARState();
            if (pagado > 0)
                return new ParcialARState();

            return new PendienteARState();
        }
    }
}
