using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.State;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class CuentaPorCobrar
    {
        public Guid Id { get; private set; }
        public Guid CuentaServicioId { get; private set; }
        public Guid PacienteId { get; private set; }
        public decimal MontoTotalBase { get; private set; }
        public decimal MontoPagadoBase { get; private set; }

        // ✅ Propiedad calculada dinámica (Ignorada automáticamente en persistencia)
        // Regla 16: Tolerancia <= 0.005 USD (ej. 0.001) para considerar saldada la cuenta sin deudas fantasmas
        public decimal SaldoPendienteBase
        {
            get
            {
                if (Estado == EstadoConstants.Cobrada) return 0m;
                var saldo = MontoTotalBase - MontoPagadoBase;
                return saldo <= 0.005m ? 0m : saldo;
            }
        }

        public DateTime FechaCreacion { get; private set; }
        public string Estado { get; private set; } // Pendiente, Parcial, Pagada / Cobrada
        public bool IsAudited { get; private set; }

        // Auditoría e Identidad (3FN Limpio)
        public Guid? UsuarioAuditoriaId { get; private set; }
        public string? UsuarioAuditoria { get; private set; } // Alias legacy opcional
        public DateTime? FechaAuditoria { get; private set; }

        public bool CompromisoGenerado { get; private set; }
        public bool GarantiaGenerada { get; private set; }
        
        public string? QuienAutorizo { get; private set; }
        public string? DoctorProcedimiento { get; private set; }
        public string? InformacionAdicional { get; private set; }

        public int? DiasLiquidar { get; private set; }
        public int? Cuotas { get; private set; }
        public DateTime? FechaCompromiso { get; private set; }
        public DateTime? FechaVencimiento { get; private set; }
        public Guid? ConvenioTasaFijaId { get; private set; }

        // Colección de ítems de garantía prendaria (1:N)
        public virtual ICollection<GarantiaItem> GarantiasItems { get; private set; } = new List<GarantiaItem>();

        public virtual CuentaServicios Cuenta { get; private set; } = null!;
        public virtual ConvenioTasaFija? ConvenioTasaFija { get; private set; }

        // --- Patrón State (GoF) ---
        private ICuentaPorCobrarState? _currentState;
        public ICuentaPorCobrarState CurrentState => _currentState ??= CuentaPorCobrarStateFactory.GetState(Estado, MontoTotalBase, MontoPagadoBase);

        protected CuentaPorCobrar() { }

        public CuentaPorCobrar(Guid cuentaId, Guid pacienteId, decimal total, decimal pagado, Guid? convenioTasaFijaId = null)
        {
            Id = Guid.NewGuid();
            CuentaServicioId = cuentaId;
            PacienteId = pacienteId;
            MontoTotalBase = total;
            if (total > 0 && pagado >= (total - 0.005m))
            {
                MontoPagadoBase = total;
            }
            else
            {
                MontoPagadoBase = pagado;
            }
            ConvenioTasaFijaId = convenioTasaFijaId;
            FechaCreacion = DateTime.UtcNow;
            _currentState = CuentaPorCobrarStateFactory.GetState(null, MontoTotalBase, MontoPagadoBase);
            Estado = _currentState.NombreEstado;
            IsAudited = false;
        }

        // --- Helpers Internos de Estado (invocados por ICuentaPorCobrarState) ---
        internal void SetEstadoInternal(string nuevoEstado, ICuentaPorCobrarState stateInstance)
        {
            Estado = nuevoEstado;
            _currentState = stateInstance;
        }

        internal void SetMontoPagadoInternal(decimal nuevoMontoPagado)
        {
            MontoPagadoBase = nuevoMontoPagado;
        }

        internal void SetMontoTotalInternal(decimal nuevoTotal)
        {
            MontoTotalBase = nuevoTotal;
        }

        internal void SetAuditoriaInternal(Guid usuarioId, string? usuarioNombreAlias)
        {
            IsAudited = true;
            UsuarioAuditoriaId = usuarioId;
            UsuarioAuditoria = usuarioNombreAlias;
            FechaAuditoria = DateTime.UtcNow;
        }

        // --- Métodos de Dominio Encapsulados (State Pattern) ---
        public void RegistrarAbono(decimal montoAbonoUSD)
        {
            CurrentState.RegistrarAbono(this, montoAbonoUSD);
        }

        public void MarcarComoCobrada()
        {
            CurrentState.LiquidarTotal(this);
        }

        public void MarcarComoAuditada(Guid? usuarioId, string? usuarioNombreAlias = null)
        {
            CurrentState.Auditar(this, usuarioId, usuarioNombreAlias);
        }

        public void Anular(string motivo, Guid? usuarioId)
        {
            CurrentState.Anular(this, motivo, usuarioId);
        }

        public void MarcarCompromisoGenerado() => CompromisoGenerado = true;

        public void MarcarGarantiaGenerada() => GarantiaGenerada = true;

        public void AsignarConvenioTasaFija(Guid? convenioTasaFijaId) => ConvenioTasaFijaId = convenioTasaFijaId;

        public void ActualizarMetadataDocumentos(
            string? quienAutorizo,
            string? doctorProcedimiento,
            string? informacionAdicional,
            int? diasLiquidar = null,
            int? cuotas = null,
            DateTime? fechaCompromiso = null,
            DateTime? fechaVencimiento = null)
        {
            QuienAutorizo = quienAutorizo;
            DoctorProcedimiento = doctorProcedimiento;
            InformacionAdicional = informacionAdicional;

            if (diasLiquidar.HasValue && diasLiquidar.Value > 0)
            {
                DiasLiquidar = diasLiquidar.Value;
                Cuotas = cuotas.HasValue && cuotas.Value > 0 ? cuotas.Value : (Cuotas ?? 1);
                var baseDate = (fechaCompromiso.HasValue && fechaCompromiso.Value != default
                    ? VenezuelaTimeHelper.ToVenezuelaTime(fechaCompromiso.Value)
                    : (FechaCompromiso ?? VenezuelaTimeHelper.ToVenezuelaTime(FechaCreacion))).Date;
                FechaCompromiso = baseDate;
                FechaVencimiento = fechaVencimiento.HasValue && fechaVencimiento.Value != default
                    ? VenezuelaTimeHelper.ToVenezuelaTime(fechaVencimiento.Value).Date
                    : baseDate.AddDays(diasLiquidar.Value);
            }
            else
            {
                if (cuotas.HasValue && cuotas.Value > 0)
                {
                    Cuotas = cuotas.Value;
                }
                if (fechaCompromiso.HasValue && fechaCompromiso.Value != default)
                {
                    FechaCompromiso = VenezuelaTimeHelper.ToVenezuelaTime(fechaCompromiso.Value).Date;
                }
                if (fechaVencimiento.HasValue && fechaVencimiento.Value != default)
                {
                    FechaVencimiento = VenezuelaTimeHelper.ToVenezuelaTime(fechaVencimiento.Value).Date;
                }
            }
        }

        public void RegistrarCondicionesCompromiso(
            int? diasLiquidar,
            int? cuotas,
            DateTime? fechaCompromiso,
            DateTime? fechaVencimiento,
            string? informacionAdicional = null,
            string? quienAutorizo = null,
            string? doctorProcedimiento = null)
        {
            CompromisoGenerado = true;

            var diasEfectivos = diasLiquidar.HasValue && diasLiquidar.Value > 0
                ? diasLiquidar.Value
                : (DiasLiquidar.HasValue && DiasLiquidar.Value > 0 ? DiasLiquidar.Value : 21);

            var cuotasEfectivas = cuotas.HasValue && cuotas.Value > 0
                ? cuotas.Value
                : (Cuotas.HasValue && Cuotas.Value > 0 ? Cuotas.Value : 1);

            var fechaBase = (fechaCompromiso.HasValue && fechaCompromiso.Value != default
                ? VenezuelaTimeHelper.ToVenezuelaTime(fechaCompromiso.Value)
                : (FechaCompromiso ?? VenezuelaTimeHelper.ToVenezuelaTime(FechaCreacion))).Date;

            DateTime fechaVenc;
            if (diasLiquidar.HasValue && diasLiquidar.Value > 0)
            {
                fechaVenc = fechaBase.AddDays(diasEfectivos);
            }
            else if (fechaVencimiento.HasValue && fechaVencimiento.Value != default)
            {
                fechaVenc = VenezuelaTimeHelper.ToVenezuelaTime(fechaVencimiento.Value).Date;
            }
            else
            {
                fechaVenc = fechaBase.AddDays(diasEfectivos);
            }

            DiasLiquidar = diasEfectivos;
            Cuotas = cuotasEfectivas;
            FechaCompromiso = fechaBase;
            FechaVencimiento = fechaVenc;

            if (informacionAdicional != null)
            {
                InformacionAdicional = string.IsNullOrWhiteSpace(informacionAdicional) ? null : informacionAdicional.Trim();
            }

            if (!string.IsNullOrWhiteSpace(quienAutorizo))
            {
                QuienAutorizo = quienAutorizo.Trim();
            }

            if (!string.IsNullOrWhiteSpace(doctorProcedimiento))
            {
                DoctorProcedimiento = doctorProcedimiento.Trim();
            }
        }

        public static int? CalcularDiasVencidos(
            DateTime? fechaVencimiento,
            decimal saldoPendiente,
            string? estado,
            DateTime? fechaReferenciaVet = null)
        {
            if (!fechaVencimiento.HasValue || fechaVencimiento.Value == default)
            {
                return null;
            }

            if (saldoPendiente <= 0.005m ||
                string.Equals(estado, EstadoConstants.Cobrada, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(estado, EstadoConstants.Pagada, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(estado, "Saldada", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            var hoyVet = (fechaReferenciaVet ?? VenezuelaTimeHelper.Today()).Date;
            var vencDate = VenezuelaTimeHelper.ToVenezuelaTime(fechaVencimiento.Value).Date;
            return hoyVet > vencDate ? (hoyVet - vencDate).Days : 0;
        }

        public void CambiarPacienteAdministrativo(Guid nuevoPacienteId)
        {
            if (nuevoPacienteId == Guid.Empty) throw new ArgumentException("El PacienteId no puede ser vacío.");
            PacienteId = nuevoPacienteId;
        }

        public void ActualizarMontoTotalAdministrativo(decimal nuevoTotal)
        {
            CurrentState.ActualizarMontoTotal(this, nuevoTotal);
        }

        public void SincronizarMontos(decimal nuevoTotal, decimal nuevoMontoPagado)
        {
            MontoTotalBase = nuevoTotal;
            if (nuevoTotal > 0 && nuevoMontoPagado >= (nuevoTotal - 0.005m))
            {
                MontoPagadoBase = nuevoTotal;
                SetEstadoInternal(EstadoConstants.Cobrada, new CobradaARState());
            }
            else
            {
                MontoPagadoBase = nuevoMontoPagado;
                if (MontoPagadoBase > 0)
                {
                    SetEstadoInternal(EstadoConstants.Parcial, new ParcialARState());
                }
                else
                {
                    SetEstadoInternal(EstadoConstants.Pendiente, new PendienteARState());
                }
            }
        }
    }
}