using System;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class RegistrarTriageYValoracionCommand : TriageYValoracionBaseCommand
    {
        public Guid CuentaServicioId { get; set; }
    }
}
