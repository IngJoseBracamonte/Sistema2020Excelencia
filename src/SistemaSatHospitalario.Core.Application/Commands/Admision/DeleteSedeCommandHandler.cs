using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class DeleteSedeCommandHandler : IRequestHandler<DeleteSedeCommand, Unit>
    {
        private readonly IApplicationDbContext _context;

        public DeleteSedeCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Unit> Handle(DeleteSedeCommand request, CancellationToken cancellationToken)
        {
            var entity = await _context.Sedes
                .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

            if (entity == null)
            {
                throw new InvalidOperationException("La sede no existe.");
            }

            if (entity.EsPrincipal)
            {
                throw new InvalidOperationException("No se puede desactivar la Sede Principal del sistema.");
            }

            if (!entity.Activo)
            {
                return Unit.Value;
            }

            var areas = await _context.AreasClinicas
                .Where(a => a.SedeId == request.Id)
                .ToListAsync(cancellationToken);

            if (areas.Any(a => a.Activo && a.Estado != EstadoUbicacion.Disponible))
            {
                throw new InvalidOperationException(
                    "No se puede desactivar la sede porque tiene camas, boxes o quirófanos ocupados o retenidos actualmente.");
            }

            if (_context.CuentasServicios != null)
            {
                var tieneCuentasEnAreas = await _context.CuentasServicios
                    .AsNoTracking()
                    .AnyAsync(c => c.EstadoId == EstadoCuentaConstants.AbiertaId
                                   && c.AreaClinica != null
                                   && c.AreaClinica.SedeId == request.Id,
                        cancellationToken);

                if (tieneCuentasEnAreas)
                {
                    throw new InvalidOperationException(
                        "No se puede desactivar la sede porque posee cuentas de pacientes abiertas vinculadas a sus áreas o camas.");
                }

                if (entity.TipoIngresoId.HasValue)
                {
                    var otraSedeActivaMismoTipo = await _context.Sedes
                        .AsNoTracking()
                        .AnyAsync(s => s.Id != entity.Id && s.Activo && s.TipoIngresoId == entity.TipoIngresoId.Value,
                            cancellationToken);

                    if (!otraSedeActivaMismoTipo)
                    {
                        var tieneCuentasSinCama = await _context.CuentasServicios
                            .AsNoTracking()
                            .AnyAsync(c => c.EstadoId == EstadoCuentaConstants.AbiertaId
                                           && c.AreaClinicaId == null
                                           && c.TipoIngresoId == entity.TipoIngresoId.Value,
                                cancellationToken);

                        if (tieneCuentasSinCama)
                        {
                            throw new InvalidOperationException(
                                "No se puede desactivar la única sede activa para este tipo de ingreso mientras existan cuentas abiertas en curso.");
                        }
                    }
                }
            }

            if (_context.StocksSedes != null)
            {
                var tieneStockDisponible = await _context.StocksSedes
                    .AsNoTracking()
                    .AnyAsync(st => st.SedeId == request.Id && st.StockActual > 0m, cancellationToken);

                if (tieneStockDisponible)
                {
                    throw new InvalidOperationException(
                        "No se puede desactivar la sede porque aún registra stock de medicamentos/insumos mayor a cero. Transfiera el stock primero.");
                }
            }

            entity.SetEstado(false);

            // Cascade inactivation to all its AreasClinicas in database
            foreach (var area in areas)
            {
                area.SetEstado(false);
            }

            await _context.SaveChangesAsync(cancellationToken);

            return Unit.Value;
        }
    }
}
