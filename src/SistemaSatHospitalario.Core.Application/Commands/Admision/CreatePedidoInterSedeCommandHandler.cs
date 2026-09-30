using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CreatePedidoInterSedeCommandHandler : IRequestHandler<CreatePedidoInterSedeCommand, Guid>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public CreatePedidoInterSedeCommandHandler(IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        public async Task<Guid> Handle(CreatePedidoInterSedeCommand request, CancellationToken cancellationToken)
        {
            // Regla de Negocio 1: Flujo Unidireccional - La Sede Proveedora SIEMPRE es la Sede Principal
            var sedeProveedoraId = SeedConstants.SedeId_Principal;

            // Regla Técnica 2: Correlativo Atómico (PED-YYYY-XXXX) centralizado
            var correlativo = await SistemaSatHospitalario.Core.Application.Common.Helpers.PedidoInterSedeHelper.GenerarSiguienteCorrelativoAsync(_context, cancellationToken);

            var pedido = new PedidoInterSede(
                correlativo,
                request.Dto.SedeSolicitanteId,
                sedeProveedoraId,
                _currentUserService.UserId,
                request.Dto.Observaciones
            );

            foreach (var linea in request.Dto.Lineas)
            {
                var detalle = new PedidoInterSedeDetalle(linea.InsumoId, linea.CantidadSolicitada);
                pedido.AgregarDetalle(detalle);
            }

            _context.PedidosInterSede.Add(pedido);
            await _context.SaveChangesAsync(cancellationToken);

            return pedido.Id;
        }
    }
}
