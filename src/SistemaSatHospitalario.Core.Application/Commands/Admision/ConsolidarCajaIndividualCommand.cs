using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ConsolidarCajaIndividualCommand : IRequest<Guid>
    {
        public Guid CajaId { get; set; }
    }

    public class ConsolidarCajaIndividualCommandHandler : IRequestHandler<ConsolidarCajaIndividualCommand, Guid>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IServerTimeProvider? _serverTime;

        public ConsolidarCajaIndividualCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUser,
            IServerTimeProvider? serverTime = null)
        {
            _context = context;
            _currentUser = currentUser;
            _serverTime = serverTime;
        }

        public async Task<Guid> Handle(ConsolidarCajaIndividualCommand request, CancellationToken cancellationToken)
        {
            if (!_currentUser.IsAdmin() && !_currentUser.IsInRole("Administrador") && !_currentUser.IsInRole("Supervisor"))
                throw new UnauthorizedAccessException("Solo Administración o Supervisión puede consolidar un turno.");

            var caja = await _context.CajasDiarias
                .FirstOrDefaultAsync(c => c.Id == request.CajaId, cancellationToken);
            if (caja == null)
                throw new InvalidOperationException("No se encontró la caja solicitada.");

            if (caja.EstadoId != EstadoCajaConstants.CerradaPorAsistenteId)
                throw new InvalidOperationException("Solo se pueden consolidar turnos cerrados por el cajero.");

            var ahora = _serverTime != null
                ? await _serverTime.GetNowAsync(cancellationToken)
                : VenezuelaTimeHelper.Now();
            caja.ConsolidarCaja(_currentUser.UserId, ahora);
            await _context.SaveChangesAsync(cancellationToken);
            return caja.Id;
        }
    }
}