using System;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public enum SetEspecialidadConsultaDefaultErrorCode
    {
        None = 0,
        EspecialidadNotFound,
        EspecialidadInactive,
        ServicioNotFound,
        ServicioInactive,
        ServicioNotConsultation,
        ServicioAssignedToAnotherEspecialidad,
        ServicioAlreadyDefaultForAnotherEspecialidad
    }

    public sealed record SetEspecialidadConsultaDefaultResult(
        bool Success,
        SetEspecialidadConsultaDefaultErrorCode ErrorCode = SetEspecialidadConsultaDefaultErrorCode.None,
        string? Message = null);

    public sealed class SetEspecialidadConsultaDefaultCommand : IRequest<SetEspecialidadConsultaDefaultResult>
    {
        public Guid EspecialidadId { get; init; }
        public Guid ServicioId { get; init; }
    }
}
