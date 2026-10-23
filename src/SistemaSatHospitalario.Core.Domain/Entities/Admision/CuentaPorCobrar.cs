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

        // Colección de ítems de garantía prendaria (1:N)
        public virtual ICollection<GarantiaItem> GarantiasItems { get; private set; } = new List<GarantiaItem>();

        public virtual CuentaServicios Cuenta { get; private set; } = null!;

        // --- Patrón State (GoF) ---
        private ICuentaPorCobrarState? _currentState;
        public ICuentaPorCobrarState CurrentState => _currentState ??= CuentaPorCobrarStateFactory.GetState(Estado, MontoTotalBase, MontoPagadoBase);

        protected CuentaPorCobrar() { }

        public CuentaPorCobrar(Guid cuentaId, Guid pacienteId, decimal total, decimal pagado)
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

        public void ActualizarMetadataDocumentos(string? quienAutorizo, string? doctorProcedimiento, string? informacionAdicional)
        {
            QuienAutorizo = quienAutorizo;
            DoctorProcedimiento = doctorProcedimiento;
            InformacionAdicional = informacionAdicional;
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