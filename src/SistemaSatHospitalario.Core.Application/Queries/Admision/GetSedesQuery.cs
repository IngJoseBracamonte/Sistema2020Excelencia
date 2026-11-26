using System.Collections.Generic;
using MediatR;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetSedesQuery : IRequest<List<SedeDto>>
    {
        public bool IncludeInactive { get; set; } = true;
        public bool SoloClinicas { get; set; }
    }
}
