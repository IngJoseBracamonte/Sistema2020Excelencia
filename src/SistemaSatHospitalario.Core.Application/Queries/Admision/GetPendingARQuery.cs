using System;
using System.Collections.Generic;
using MediatR;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPendingARQuery : IRequest<List<PendingARDto>>
    {
        public string? SearchTerm { get; set; }
        public string? Estado { get; set; } // Pendiente, Cobrada
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool? SoloCompromiso { get; set; }
        public string? TipoCartera { get; set; } // TODOS, PARTICULAR, SEGURO
        public bool? SoloGarantia { get; set; }
        public bool? SoloTasaFija { get; set; }
    }
}
