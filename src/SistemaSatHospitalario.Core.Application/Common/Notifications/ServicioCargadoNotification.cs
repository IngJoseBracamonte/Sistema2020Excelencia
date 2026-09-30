using System;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Common.Notifications
{
    public readonly record struct ServicioCargadoParams(
        string TipoServicio,
        string OrigenCarga,
        Guid PacienteId,
        string NombrePaciente,
        string AreaOrigen,
        string ServicioDescripcion,
        Guid? MedicoId = null,
        DateTime? HoraCita = null);

    public class ServicioCargadoNotification : INotification
    {
        public string TipoServicio { get; }
        public string OrigenCarga { get; }
        public Guid PacienteId { get; }
        public string NombrePaciente { get; }
        public string AreaOrigen { get; }
        public string ServicioDescripcion { get; }
        public Guid? MedicoId { get; }
        public DateTime? HoraCita { get; }
        public DateTime FechaCarga { get; }

        public ServicioCargadoNotification(ServicioCargadoParams p)
        {
            TipoServicio = p.TipoServicio ?? string.Empty;
            OrigenCarga = p.OrigenCarga ?? string.Empty;
            PacienteId = p.PacienteId;
            NombrePaciente = p.NombrePaciente ?? string.Empty;
            AreaOrigen = p.AreaOrigen ?? string.Empty;
            ServicioDescripcion = p.ServicioDescripcion ?? string.Empty;
            MedicoId = p.MedicoId;
            HoraCita = p.HoraCita;
            FechaCarga = DateTime.UtcNow;
        }
    }
}
