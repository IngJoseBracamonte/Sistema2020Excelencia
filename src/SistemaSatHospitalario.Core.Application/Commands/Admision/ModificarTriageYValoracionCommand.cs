using System;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ModificarTriageYValoracionCommand : TriageYValoracionBaseCommand
    {
        public Guid TriageId { get; set; }
        public Guid ValoracionId { get; set; }
    }
}
