using System;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class UpdateAreaClinicaCommand : IRequest<Unit>
    {
        public Guid Id { get; set; }
        public Guid? SedeId { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public bool Activo { get; set; } = true;
        public bool? EsAreaAdmision { get; set; }
        public Guid? ClasificacionId { get; set; }
    }
}
