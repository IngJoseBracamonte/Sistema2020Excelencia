using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ActivarSedeCommandHandler : IRequestHandler<ActivarSedeCommand, Unit>
    {
        private readonly IApplicationDbContext _context;

        public ActivarSedeCommandHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<Unit> Handle(ActivarSedeCommand request, CancellationToken cancellationToken)
        {
            var entity = await _context.Sedes
                .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

            if (entity == null)
            {
                throw new InvalidOperationException("La sede no existe.");
            }

            entity.SetEstado(true);
            await _context.SaveChangesAsync(cancellationToken);
            return Unit.Value;
        }
    }
}
