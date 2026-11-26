using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct ServicioItemPrecios(decimal Precio, decimal Honorario = 0m, decimal Cantidad = 1m);

    public readonly record struct DetalleServicioConfig(
        int? TipoServicioId = null,
        Guid? AreaClinicaId = null,
        Guid? DetallePadreId = null,
        Guid? UsuarioCargaId = null,
        string? LegacyMappingId = null,
        string? TipoServicioTexto = null,
        bool? MostrarEnCompromiso = null
    );

    public class DetalleServicioCuenta
    {
        public Guid Id { get; private set; }
        public Guid CuentaServicioId { get; private set; }
        public Guid ServicioId { get; private set; }
        public string Descripcion { get; private set; }
        public decimal Precio { get; private set; }
        public decimal Honorario { get; private set; }
        public decimal Cantidad { get; private set; }

        public int TipoServicioId { get; private set; }

        /// <summary>FK lógica a Usuarios (Identity, PK Guid) del usuario que cargó el servicio.</summary>
        public Guid? UsuarioCargaId { get; private set; }
        public DateTime FechaCarga { get; private set; }
        public string? LegacyMappingId { get; private set; }
        public Guid? MedicoResponsableId { get; private set; }

        public Guid? AreaClinicaId { get; private set; }

        // Vínculo relacional Padre-Hijo (Informe vinculado a Estudio Base)
        public Guid? DetallePadreId { get; private set; }
        public virtual DetalleServicioCuenta? DetallePadre { get; private set; }

        public bool IncluidoEnTarifaBase { get; private set; }
        public decimal PrecioCatalogoHistorico { get; private set; }
        public bool MostrarEnCompromiso { get; private set; }
        public virtual CuentaServicios CuentaServicio { get; private set; }
        public virtual AreaClinica? AreaClinica { get; private set; }
        [System.ComponentModel.DataAnnotations.Schema.ForeignKey(nameof(TipoServicioId))]
        public virtual TipoServicio? TipoServicioNav { get; private set; }
        public virtual System.Collections.Generic.ICollection<DetalleServicioMedicoResponsable> MedicosResponsables { get; private set; } = new System.Collections.Generic.List<DetalleServicioMedicoResponsable>();

        public void AgregarMedicoResponsable(Guid medicoId, string rol, decimal montoHonorario)
        {
            MedicosResponsables.Add(new DetalleServicioMedicoResponsable(Id, medicoId, rol, montoHonorario));
        }

        public decimal ObtenerSubtotal() => IncluidoEnTarifaBase ? 0.00m : (Precio * Cantidad);

        public void MarcarComoIncluidoEnTarifaBase()
        {
            if (IncluidoEnTarifaBase) return;
            PrecioCatalogoHistorico = Precio;
            Precio = 0.00m;
            IncluidoEnTarifaBase = true;
        }

        public void RemoverDeTarifaBase(decimal precioRestaurado)
        {
            if (!IncluidoEnTarifaBase) return;
            Precio = precioRestaurado;
            PrecioCatalogoHistorico = 0.00m;
            IncluidoEnTarifaBase = false;
        }

        public bool Realizado { get; private set; }
        public DateTime? FechaRealizacion { get; private set; }
        public Guid? UsuarioTecnicoId { get; private set; }

        protected DetalleServicioCuenta() { }

        public DetalleServicioCuenta(
            Guid cuentaServicioId,
            Guid servicioId,
            string descripcion,
            ServicioItemPrecios precios,
            DetalleServicioConfig config = default)
        {
            Id = Guid.NewGuid();
            CuentaServicioId = cuentaServicioId;
            ServicioId = servicioId;
            Descripcion = descripcion ?? throw new ArgumentNullException(nameof(descripcion));
            Precio = precios.Precio;
            Honorario = precios.Honorario;
            Cantidad = precios.Cantidad;
            TipoServicioId = config.TipoServicioId ?? Constants.TipoServicioConstants.Insumo;
            UsuarioCargaId = config.UsuarioCargaId;
            LegacyMappingId = config.LegacyMappingId;
            FechaCarga = DateTime.UtcNow;
            Realizado = false;
            AreaClinicaId = config.AreaClinicaId;
            DetallePadreId = config.DetallePadreId;
            MostrarEnCompromiso = config.MostrarEnCompromiso ?? false;
        }

        public void AsignarDetallePadre(Guid detallePadreId)
        {
            DetallePadreId = detallePadreId;
        }

        public void AsignarAreaClinica(Guid areaClinicaId)
        {
            AreaClinicaId = areaClinicaId;
        }

        public void MarcarRealizado(Guid? usuarioId)
        {
            if (Realizado) return;

            Realizado = true;
            FechaRealizacion = DateTime.UtcNow;
            UsuarioTecnicoId = usuarioId;
        }

        /// <summary>3FN: variante con FK explícita al usuario de Identity.</summary>
        public void MarcarRealizado(Guid usuarioId, string? usuarioNombreAlias = null)
        {
            if (Realizado) return;
            if (usuarioId == Guid.Empty) throw new ArgumentException("El ID de usuario no puede ser vacío.", nameof(usuarioId));

            Realizado = true;
            FechaRealizacion = DateTime.UtcNow;
            UsuarioTecnicoId = usuarioId;
        }

        public void AsignarMedicoResponsable(Guid medicoId, decimal? honorario = null)
        {
            MedicoResponsableId = medicoId;
            if (honorario.HasValue)
            {
                Honorario = honorario.Value;
            }
        }

        public void LimpiarMedicoResponsable()
        {
            MedicoResponsableId = null;
            Honorario = 0.00m;
        }

        public void ModificarPreciosAdministrativos(decimal nuevoPrecio, decimal nuevoHonorario)
        {
            Precio = nuevoPrecio;
            Honorario = nuevoHonorario;
            if (IncluidoEnTarifaBase && nuevoPrecio > 0m)
            {
                IncluidoEnTarifaBase = false;
                PrecioCatalogoHistorico = 0.00m;
            }
        }

        public void ModificarCantidadAdministrativa(decimal nuevaCantidad)
        {
            Cantidad = nuevaCantidad;
        }
    }
}
