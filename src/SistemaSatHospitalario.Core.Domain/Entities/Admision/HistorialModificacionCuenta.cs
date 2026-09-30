using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct HistorialModificacionContexto(
        Guid? PacienteAnteriorId,
        Guid? PacienteNuevoId,
        string? TipoIngresoAnterior,
        string? TipoIngresoNuevo,
        int? ConvenioAnteriorId,
        int? ConvenioNuevoId);

    public readonly record struct HistorialModificacionTotales(
        decimal TotalAnteriorUSD,
        decimal TotalNuevoUSD,
        decimal ReciboTotalAnteriorUSD,
        decimal ReciboTotalNuevoUSD,
        decimal ReciboVueltoAnteriorUSD,
        decimal ReciboVueltoNuevoUSD,
        decimal ReciboPagadoUSD,
        decimal CxCSaldoAnteriorUSD,
        decimal CxCSaldoNuevoUSD);

    public class HistorialModificacionCuenta
    {
        public Guid Id { get; private set; }
        public Guid CuentaServicioId { get; private set; }
        public DateTime FechaModificacion { get; private set; }
        
        // Auditoría e Identidad (3FN Limpio)
        public Guid? UsuarioId { get; private set; }
        
        // Paciente anterior y nuevo
        public Guid? PacienteAnteriorId { get; private set; }
        public Guid? PacienteNuevoId { get; private set; }

        // Tipo de ingreso/Convenio anterior y nuevo
        public string? TipoIngresoAnterior { get; private set; }
        public string? TipoIngresoNuevo { get; private set; }
        public int? ConvenioAnteriorId { get; private set; }
        public int? ConvenioNuevoId { get; private set; }

        // Totales de la cuenta anterior y nuevo
        public decimal TotalAnteriorUSD { get; private set; }
        public decimal TotalNuevoUSD { get; private set; }

        // Totales de recibo (pagado y vuelto) anterior y nuevo
        public decimal ReciboTotalAnteriorUSD { get; private set; }
        public decimal ReciboTotalNuevoUSD { get; private set; }
        public decimal ReciboVueltoAnteriorUSD { get; private set; }
        public decimal ReciboVueltoNuevoUSD { get; private set; }
        public decimal ReciboPagadoUSD { get; private set; }

        // Cuentas por Cobrar saldo anterior y nuevo
        public decimal CxCSaldoAnteriorUSD { get; private set; }
        public decimal CxCSaldoNuevoUSD { get; private set; }

        // Colección de detalles de servicios modificados (1:N)
        public virtual ICollection<HistorialModificacionCuentaDetalle> DetallesModificados { get; private set; } = new List<HistorialModificacionCuentaDetalle>();

        protected HistorialModificacionCuenta() { }

        public HistorialModificacionCuenta(
            Guid cuentaServicioId,
            string usuario,
            HistorialModificacionContexto contexto,
            HistorialModificacionTotales totales,
            Guid? usuarioId = null)
        {
            Id = Guid.NewGuid();
            CuentaServicioId = cuentaServicioId;
            FechaModificacion = DateTime.UtcNow;
            UsuarioId = usuarioId ?? (Guid.TryParse(usuario, out var parsed) ? parsed : (Guid?)null);
            
            PacienteAnteriorId = contexto.PacienteAnteriorId;
            PacienteNuevoId = contexto.PacienteNuevoId;

            TipoIngresoAnterior = contexto.TipoIngresoAnterior;
            TipoIngresoNuevo = contexto.TipoIngresoNuevo;
            ConvenioAnteriorId = contexto.ConvenioAnteriorId;
            ConvenioNuevoId = contexto.ConvenioNuevoId;

            TotalAnteriorUSD = totales.TotalAnteriorUSD;
            TotalNuevoUSD = totales.TotalNuevoUSD;

            ReciboTotalAnteriorUSD = totales.ReciboTotalAnteriorUSD;
            ReciboTotalNuevoUSD = totales.ReciboTotalNuevoUSD;
            ReciboVueltoAnteriorUSD = totales.ReciboVueltoAnteriorUSD;
            ReciboVueltoNuevoUSD = totales.ReciboVueltoNuevoUSD;
            ReciboPagadoUSD = totales.ReciboPagadoUSD;

            CxCSaldoAnteriorUSD = totales.CxCSaldoAnteriorUSD;
            CxCSaldoNuevoUSD = totales.CxCSaldoNuevoUSD;
        }
    }
}