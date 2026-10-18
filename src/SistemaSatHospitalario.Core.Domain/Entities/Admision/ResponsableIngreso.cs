using System;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class ResponsableIngreso : BaseEntity
    {
        public Guid Id { get; private set; }
        public Guid CuentaServicioId { get; private set; }

        public string NombresApellidos { get; private set; } = null!;
        public string CedulaPasaporte { get; private set; } = null!;
        public string Parentesco { get; private set; } = null!;
        public string TelefonoPrincipal { get; private set; } = null!;
        public string? TelefonoSecundario { get; private set; }
        public string? DireccionHabitacion { get; private set; }
        public bool EsGaranteFinanciero { get; private set; }
        public bool EsContactoEmergencia { get; private set; }

        public virtual CuentaServicios Cuenta { get; private set; } = null!;

        protected ResponsableIngreso() { }

        public ResponsableIngreso(
            Guid cuentaServicioId,
            string nombresApellidos,
            string cedulaPasaporte,
            string parentesco,
            string telefonoPrincipal,
            string? telefonoSecundario = null,
            string? direccionHabitacion = null,
            bool esGaranteFinanciero = true,
            bool esContactoEmergencia = true)
        {
            if (cuentaServicioId == Guid.Empty)
                throw new ArgumentException("El ID de la cuenta de servicios no puede estar vacío.", nameof(cuentaServicioId));

            if (string.IsNullOrWhiteSpace(nombresApellidos))
                throw new ArgumentException("Los nombres y apellidos del responsable son obligatorios.", nameof(nombresApellidos));

            if (string.IsNullOrWhiteSpace(cedulaPasaporte))
                throw new ArgumentException("La cédula o pasaporte del responsable es obligatoria.", nameof(cedulaPasaporte));

            if (string.IsNullOrWhiteSpace(parentesco))
                throw new ArgumentException("El parentesco o relación del responsable es obligatorio.", nameof(parentesco));

            if (string.IsNullOrWhiteSpace(telefonoPrincipal))
                throw new ArgumentException("El teléfono principal del responsable es obligatorio.", nameof(telefonoPrincipal));

            Id = Guid.NewGuid();
            CuentaServicioId = cuentaServicioId;
            NombresApellidos = nombresApellidos.Trim();
            CedulaPasaporte = cedulaPasaporte.Trim().ToUpperInvariant();
            Parentesco = parentesco.Trim();
            TelefonoPrincipal = telefonoPrincipal.Trim();
            TelefonoSecundario = string.IsNullOrWhiteSpace(telefonoSecundario) ? null : telefonoSecundario.Trim();
            DireccionHabitacion = string.IsNullOrWhiteSpace(direccionHabitacion) ? null : direccionHabitacion.Trim();
            EsGaranteFinanciero = esGaranteFinanciero;
            EsContactoEmergencia = esContactoEmergencia;
        }

        public void ActualizarDatos(
            string nombresApellidos,
            string cedulaPasaporte,
            string parentesco,
            string telefonoPrincipal,
            string? telefonoSecundario = null,
            string? direccionHabitacion = null,
            bool esGaranteFinanciero = true,
            bool esContactoEmergencia = true)
        {
            if (string.IsNullOrWhiteSpace(nombresApellidos))
                throw new ArgumentException("Los nombres y apellidos del responsable son obligatorios.", nameof(nombresApellidos));

            if (string.IsNullOrWhiteSpace(cedulaPasaporte))
                throw new ArgumentException("La cédula o pasaporte del responsable es obligatoria.", nameof(cedulaPasaporte));

            if (string.IsNullOrWhiteSpace(parentesco))
                throw new ArgumentException("El parentesco o relación del responsable es obligatorio.", nameof(parentesco));

            if (string.IsNullOrWhiteSpace(telefonoPrincipal))
                throw new ArgumentException("El teléfono principal del responsable es obligatorio.", nameof(telefonoPrincipal));

            NombresApellidos = nombresApellidos.Trim();
            CedulaPasaporte = cedulaPasaporte.Trim().ToUpperInvariant();
            Parentesco = parentesco.Trim();
            TelefonoPrincipal = telefonoPrincipal.Trim();
            TelefonoSecundario = string.IsNullOrWhiteSpace(telefonoSecundario) ? null : telefonoSecundario.Trim();
            DireccionHabitacion = string.IsNullOrWhiteSpace(direccionHabitacion) ? null : direccionHabitacion.Trim();
            EsGaranteFinanciero = esGaranteFinanciero;
            EsContactoEmergencia = esContactoEmergencia;
        }
    }
}
