using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CreateSedeCommandHandler : IRequestHandler<CreateSedeCommand, Guid>
    {
        private readonly IApplicationDbContext _context;

        public CreateSedeCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Guid> Handle(CreateSedeCommand request, CancellationToken cancellationToken)
        {
            if (request.EsPrincipal)
            {
                var principalExists = await _context.Sedes
                    .AnyAsync(s => s.EsPrincipal && s.Activo, cancellationToken);
                if (principalExists)
                {
                    throw new InvalidOperationException("Ya existe una sede principal activa.");
                }
            }

            var codeExists = await _context.Sedes
                .AnyAsync(s => s.Codigo == request.Codigo, cancellationToken);
            if (codeExists)
            {
                throw new InvalidOperationException($"Ya existe una sede con el código '{request.Codigo}'.");
            }

            if (request.EsPrincipal && request.TipoIngresoId.HasValue)
            {
                throw new InvalidOperationException("La sede principal actúa como almacén central y no puede vincularse a un tipo de ingreso clínico.");
            }

            if (request.TipoIngresoId.HasValue && _context.TiposIngreso != null)
            {
                var tipoExiste = await _context.TiposIngreso
                    .AnyAsync(t => t.Id == request.TipoIngresoId.Value && t.Activo, cancellationToken);
                if (!tipoExiste)
                {
                    throw new InvalidOperationException("El tipo de ingreso clínico especificado no existe o está inactivo.");
                }
            }

            var entity = new Sede(
                request.Codigo,
                request.Nombre,
                request.EsPrincipal,
                null,
                request.EsPrincipal ? null : request.TipoIngresoId);
            _context.Sedes.Add(entity);
            await _context.SaveChangesAsync(cancellationToken);
            return entity.Id;
        }
    }
}
