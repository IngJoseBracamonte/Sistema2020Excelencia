using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public sealed record LiquidacionLoteDatos(
        string CodigoLote,
        string TipoAgrupacion,
        string NombrePagador,
        string IdentificacionPagador,
        int? ConvenioId,
        bool EsTasaFija,
        decimal MontoTotalAplicadoUSD,
        decimal MontoTotalAplicadoBs,
        int CantidadCuentas,
        string? ReferenciaPrincipal = null,
        string? Observaciones = null,
        Guid? UsuarioId = null);

    public sealed record LiquidacionLoteInstrumentoDatos(
        Guid? MetodoPagoId,
        string MetodoPagoNombre,
        int GrupoMoneda,
        string ReferenciaBancaria,
        decimal MontoOriginal,
        decimal EquivalenteUSD,
        decimal TasaCambioAplicada);

    public class LiquidacionLoteCxC
    {
        public Guid Id { get; private set; }
        public string CodigoLote { get; private set; } = string.Empty;
        public DateTime FechaLiquidacion { get; private set; }
        public string TipoAgrupacion { get; private set; } = "PACIENTE"; // PACIENTE | CONVENIO | RESPONSABLE
        public string NombrePagador { get; private set; } = string.Empty;
        public string IdentificacionPagador { get; private set; } = string.Empty;
        public int? ConvenioId { get; private set; }
        public bool EsTasaFija { get; private set; }
        public decimal MontoTotalAplicadoUSD { get; private set; }
        public decimal MontoTotalAplicadoBs { get; private set; }
        public int CantidadCuentas { get; private set; }
        public string? ReferenciaPrincipal { get; private set; }
        public string? Observaciones { get; private set; }
        public Guid? UsuarioId { get; private set; }

        // Auditoría de Anulación Reversible
        public bool Anulado { get; private set; }
        public DateTime? FechaAnulacion { get; private set; }
        public Guid? UsuarioAnulacionId { get; private set; }
        public string? MotivoAnulacion { get; private set; }

        private readonly List<LiquidacionLoteInstrumento> _instrumentos = new();
        public virtual IReadOnlyCollection<LiquidacionLoteInstrumento> Instrumentos => _instrumentos.AsReadOnly();

        private readonly List<DetallePago> _detallesPago = new();
        public virtual IReadOnlyCollection<DetallePago> DetallesPago => _detallesPago.AsReadOnly();

        protected LiquidacionLoteCxC() { }

        public LiquidacionLoteCxC(LiquidacionLoteDatos datos)
        {
            ArgumentNullException.ThrowIfNull(datos);

            if (string.IsNullOrWhiteSpace(datos.CodigoLote))
                throw new ArgumentException("El código de lote es obligatorio.", nameof(datos));
            if (datos.MontoTotalAplicadoUSD <= 0m)
                throw new ArgumentOutOfRangeException(nameof(datos), "El monto total aplicado debe ser mayor a cero.");
            if (datos.CantidadCuentas <= 0)
                throw new ArgumentOutOfRangeException(nameof(datos), "La cantidad de cuentas debe ser mayor a cero.");

            Id = Guid.NewGuid();
            CodigoLote = datos.CodigoLote.Trim().ToUpperInvariant();
            FechaLiquidacion = DateTime.UtcNow;
            TipoAgrupacion = string.IsNullOrWhiteSpace(datos.TipoAgrupacion) ? "PACIENTE" : datos.TipoAgrupacion.Trim().ToUpperInvariant();
            NombrePagador = string.IsNullOrWhiteSpace(datos.NombrePagador) ? "Cliente" : datos.NombrePagador.Trim();
            IdentificacionPagador = datos.IdentificacionPagador?.Trim() ?? string.Empty;
            ConvenioId = datos.ConvenioId;
            EsTasaFija = datos.EsTasaFija;
            MontoTotalAplicadoUSD = Math.Round(datos.MontoTotalAplicadoUSD, 2, MidpointRounding.AwayFromZero);
            MontoTotalAplicadoBs = Math.Round(datos.MontoTotalAplicadoBs, 2, MidpointRounding.AwayFromZero);
            CantidadCuentas = datos.CantidadCuentas;
            ReferenciaPrincipal = string.IsNullOrWhiteSpace(datos.ReferenciaPrincipal) ? null : datos.ReferenciaPrincipal.Trim();
            Observaciones = string.IsNullOrWhiteSpace(datos.Observaciones) ? null : datos.Observaciones.Trim();
            UsuarioId = (datos.UsuarioId.HasValue && datos.UsuarioId.Value != Guid.Empty) ? datos.UsuarioId : null;
            Anulado = false;
        }

        public LiquidacionLoteInstrumento AgregarInstrumento(LiquidacionLoteInstrumentoDatos datos)
        {
            var instrumento = new LiquidacionLoteInstrumento(Id, datos);
            _instrumentos.Add(instrumento);
            return instrumento;
        }

        public void Anular(Guid? usuarioId, string motivo)
        {
            if (Anulado)
                throw new InvalidOperationException("El lote de liquidación ya se encuentra anulado.");
            if (string.IsNullOrWhiteSpace(motivo))
                throw new ArgumentException("El motivo de anulación es obligatorio.", nameof(motivo));

            Anulado = true;
            FechaAnulacion = DateTime.UtcNow;
            UsuarioAnulacionId = (usuarioId.HasValue && usuarioId.Value != Guid.Empty) ? usuarioId : null;
            MotivoAnulacion = motivo.Trim();
        }
    }

    public class LiquidacionLoteInstrumento
    {
        public Guid Id { get; private set; }
        public Guid LiquidacionLoteId { get; private set; }
        public Guid? MetodoPagoId { get; private set; }
        public string MetodoPagoNombre { get; private set; } = string.Empty;
        public int GrupoMoneda { get; private set; } = 1; // 1 = USD, 2 = Bs
        public string ReferenciaBancaria { get; private set; } = string.Empty;
        public decimal MontoOriginal { get; private set; }
        public decimal EquivalenteUSD { get; private set; }
        public decimal TasaCambioAplicada { get; private set; }

        public virtual LiquidacionLoteCxC LiquidacionLote { get; private set; } = null!;

        protected LiquidacionLoteInstrumento() { }

        public LiquidacionLoteInstrumento(Guid liquidacionLoteId, LiquidacionLoteInstrumentoDatos datos)
        {
            ArgumentNullException.ThrowIfNull(datos);

            if (liquidacionLoteId == Guid.Empty)
                throw new ArgumentException("El ID de lote es obligatorio.", nameof(liquidacionLoteId));
            if (datos.MontoOriginal == 0m)
                throw new ArgumentException("El monto del instrumento no puede ser cero.", nameof(datos));

            Id = Guid.NewGuid();
            LiquidacionLoteId = liquidacionLoteId;
            MetodoPagoId = datos.MetodoPagoId;
            MetodoPagoNombre = string.IsNullOrWhiteSpace(datos.MetodoPagoNombre) ? "Pago" : datos.MetodoPagoNombre.Trim();
            GrupoMoneda = datos.GrupoMoneda;
            ReferenciaBancaria = string.IsNullOrWhiteSpace(datos.ReferenciaBancaria) ? "S/R" : datos.ReferenciaBancaria.Trim();
            MontoOriginal = Math.Round(datos.MontoOriginal, 2, MidpointRounding.AwayFromZero);
            EquivalenteUSD = Math.Round(datos.EquivalenteUSD, 2, MidpointRounding.AwayFromZero);
            TasaCambioAplicada = datos.TasaCambioAplicada > 0m ? datos.TasaCambioAplicada : 1m;
        }
    }
}
