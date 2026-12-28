using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class AbrirCajaCommand : IRequest<Guid>
    {
        public decimal MontoInicialDivisa { get; set; }
        public decimal MontoInicialBs { get; set; }
        public string UsuarioId { get; set; } = string.Empty;
        public string NombreUsuario { get; set; } = string.Empty;
        public Guid? SedeId { get; set; }
    }

    public class AbrirCajaCommandHandler : IRequestHandler<AbrirCajaCommand, Guid>
    {
        private readonly ICajaAdministrativaRepository _repository;
        private readonly ICajaTurnoResolverService? _turnoResolver;
        private readonly ICurrentUserService? _currentUser;

        public AbrirCajaCommandHandler(
            ICajaAdministrativaRepository repository,
            ICajaTurnoResolverService? turnoResolver = null,
            ICurrentUserService? currentUser = null)
        {
            _repository = repository;
            _turnoResolver = turnoResolver;
            _currentUser = currentUser;
        }

        public async Task<Guid> Handle(AbrirCajaCommand request, CancellationToken cancellationToken)
        {
            var usuarioId = _currentUser?.UserId?.ToString() ?? request.UsuarioId;
            if (!Guid.TryParse(usuarioId, out var userGuid) || userGuid == Guid.Empty)
                throw new UnauthorizedAccessException("No se pudo identificar al usuario que abre el turno.");

            var nombre = _currentUser?.UserName ?? request.NombreUsuario;
            if (_turnoResolver != null)
            {
                var turno = await _turnoResolver.AbrirTurnoAsync(
                    userGuid,
                    nombre,
                    request.MontoInicialDivisa,
                    request.MontoInicialBs,
                    request.SedeId,
                    cancellationToken);
                return turno.Id;
            }

            var cajaAbierta = await _repository.ObtenerCajaAbiertaPorUsuarioAsync(usuarioId, cancellationToken);
            if (cajaAbierta != null) return cajaAbierta.Id;

            var nuevaCaja = new CajaDiaria(
                request.MontoInicialDivisa,
                request.MontoInicialBs,
                usuarioId,
                nombre);

            await _repository.AgregarCajaAsync(nuevaCaja, cancellationToken);
            await _repository.GuardarCambiosAsync(cancellationToken);
            return nuevaCaja.Id;
        }
    }
}