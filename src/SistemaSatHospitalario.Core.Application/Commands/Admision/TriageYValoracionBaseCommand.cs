using MediatR;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public abstract class TriageYValoracionBaseCommand : TriageYValoracionClinicalData, IRequest<TriageYValoracionDto>
    {
        // Modular update selectors
        public bool RegistrarConstantesVitales { get; set; } = true;
        public bool RegistrarValoracionFisica { get; set; } = true;
        public bool RegistrarAntecedentes { get; set; } = true;
        public bool RegistrarEstadoActual { get; set; } = true;

        public string UsuarioRegistro { get; set; } = string.Empty;
    }
}
