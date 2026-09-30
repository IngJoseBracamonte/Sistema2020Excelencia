using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct MedicoCambioAuditInfo(
        Guid? MedicoAnteriorId,
        string? MedicoAnteriorNombre,
        Guid? MedicoNuevoId,
        string? MedicoNuevoNombre);

    public class LogAsignacionHonorario
    {
        public Guid Id { get; private set; }
        public Guid DetalleServicioId { get; private set; }
        public string NombreServicio { get; private set; }
        public string TipoAccion { get; private set; } // ASIGNACION_MANUAL, ASIGNACION_DEFAULT, REASIGNACION, CONFIG_DEFAULT
        public Guid? MedicoAnteriorId { get; private set; }
        public string? MedicoAnteriorNombre { get; private set; }
        public Guid? MedicoNuevoId { get; private set; }
        public string? MedicoNuevoNombre { get; private set; }
        public Guid? UsuarioOperadorId { get; private set; }
        public DateTime FechaAccion { get; private set; }
        public string? Observaciones { get; private set; }

        public virtual DetalleServicioCuenta DetalleServicio { get; private set; } = null!;
        public virtual Medico? MedicoAnterior { get; private set; }
        public virtual Medico? MedicoNuevo { get; private set; }

        protected LogAsignacionHonorario() { }

        public LogAsignacionHonorario(
            Guid detalleServicioId, 
            string nombreServicio, 
            string tipoAccion,
            MedicoCambioAuditInfo cambioMedico,
            Guid? usuarioOperadorId, 
            string? observaciones = null)
        {
            Id = Guid.NewGuid();
            DetalleServicioId = detalleServicioId;
            NombreServicio = nombreServicio;
            TipoAccion = tipoAccion;
            MedicoAnteriorId = cambioMedico.MedicoAnteriorId;
            MedicoAnteriorNombre = cambioMedico.MedicoAnteriorNombre;
            MedicoNuevoId = cambioMedico.MedicoNuevoId;
            MedicoNuevoNombre = cambioMedico.MedicoNuevoNombre;
            // 3FN: poblar la FK si el texto es un GUID válido
            UsuarioOperadorId = usuarioOperadorId;
            FechaAccion = DateTime.UtcNow;
            Observaciones = observaciones;
        }
    }
}
