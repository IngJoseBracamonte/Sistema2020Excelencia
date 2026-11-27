using System;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ActivarSedeCommand : IRequest<Unit>
    {
        public Guid Id { get; set; }
    }
}
