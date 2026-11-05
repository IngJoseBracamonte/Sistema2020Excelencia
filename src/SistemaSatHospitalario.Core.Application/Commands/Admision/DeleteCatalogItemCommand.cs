using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class DeleteCatalogItemCommand : IRequest<bool>
    {
        public Guid Id { get; set; }
        public string? UsuarioId { get; set; }
    }

    public class DeleteCatalogItemCommandHandler : IRequestHandler<DeleteCatalogItemCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteCatalogItemCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(DeleteCatalogItemCommand request, CancellationToken cancellationToken)
        {
            var item = await _context.ServiciosClinicos.FindAsync(new object[] { request.Id }, cancellationToken);
            if (item == null) return false;

            // Verificar si el servicio ha sido utilizado en transacciones o cuentas clínicas
            var enUso = await _context.DetallesServicioCuenta.AnyAsync(d => d.ServicioId == item.Id, cancellationToken);
            if (!enUso)
            {
                // Si nunca se utilizó (ej. stubs generados automáticamente o creados por error), eliminar físicamente
                var recetas = await _context.ServiciosInsumoRecetas
                    .Where(r => r.ServicioClinicoId == item.Id)
                    .ToListAsync(cancellationToken);

                if (recetas.Count > 0)
                {
                    _context.ServiciosInsumoRecetas.RemoveRange(recetas);
                }

                _context.ServiciosClinicos.Remove(item);
            }
            else
            {
                // Soft-Delete para preservar integridad referencial de facturación histórica y auditoría
                item.Desactivar(request.UsuarioId ?? "Sistema");
            }
            
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
