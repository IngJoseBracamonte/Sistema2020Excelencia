using System;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class AbrirCuentaClinicaCommand : IRequest<Guid>
    {
        public Guid PacienteId { get; set; }
        public string? RawPacienteId { get; set; }
        public string TipoIngreso { get; set; } = string.Empty; // Particular, Seguro, Hospitalizacion, UCI, Emergencia
        public int? ConvenioId { get; set; }
        public Guid? MedicoId { get; set; }
        public Guid? AreaClinicaId { get; set; }
        public bool PermitirBypassExcepcionMedica { get; set; }
        public SistemaSatHospitalario.Core.Application.DTOs.Admision.ResponsableIngresoDto? Responsable { get; set; }
    }
}
