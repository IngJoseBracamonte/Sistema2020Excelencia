using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ActualizarCortesiaDetalleCommand : IRequest<bool>
    {
        public Guid DetalleId { get; set; }
        public bool IncluidoEnTarifaBase { get; set; }
        public string UsuarioModificacion { get; set; } = string.Empty;

        public ActualizarCortesiaDetalleCommand()
        {
        }

        public ActualizarCortesiaDetalleCommand(Guid detalleId, bool incluidoEnTarifaBase, string usuarioModificacion)
        {
            DetalleId = detalleId;
            IncluidoEnTarifaBase = incluidoEnTarifaBase;
            UsuarioModificacion = usuarioModificacion;
        }
    }

    public class ActualizarCortesiaDetalleCommandHandler : IRequestHandler<ActualizarCortesiaDetalleCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ILogger<ActualizarCortesiaDetalleCommandHandler> _logger;

        public ActualizarCortesiaDetalleCommandHandler(IApplicationDbContext context, ILogger<ActualizarCortesiaDetalleCommandHandler> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> Handle(ActualizarCortesiaDetalleCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.UsuarioModificacion))
            {
                throw new UnauthorizedAccessException("Se requiere el usuario autenticado para autorizar o modificar el estado de cortesía.");
            }

            _logger.LogInformation("Usuario [{Usuario}] actualizando estado de cortesía para Detalle {DetalleId}. Incluido en tarifa base: {Incluido}",
                request.UsuarioModificacion, request.DetalleId, request.IncluidoEnTarifaBase);

            var detalle = await _context.DetallesServicioCuenta
                .FirstOrDefaultAsync(d => d.Id == request.DetalleId, cancellationToken);

            if (detalle == null)
            {
                throw new InvalidOperationException($"No se encontró el detalle de servicio con ID {request.DetalleId}");
            }

            if (request.IncluidoEnTarifaBase)
            {
                // Marcar como cortesía (establece precio a 0)
                detalle.MarcarComoIncluidoEnTarifaBase();
                _logger.LogInformation("Detalle {DetalleId} marcado como incluido en tarifa base (Cortesía). Precio establecido a 0.", request.DetalleId);
            }
            else
            {
                // Restaurar precio original consultando directamente al catálogo para evitar Price Tampering
                var baseService = await _context.ServiciosClinicos
                    .FirstOrDefaultAsync(s => s.Id == detalle.ServicioId, cancellationToken);

                decimal precioRestaurar = baseService?.PrecioBase ?? detalle.PrecioCatalogoHistorico;

                detalle.RemoverDeTarifaBase(precioRestaurar);
                _logger.LogInformation("Detalle {DetalleId} removido de tarifa base. Precio restaurado a: {Precio} (Precio Catálogo: {CatalogPrice})",
                    request.DetalleId, precioRestaurar, baseService?.PrecioBase);
            }

            // Sincronización reactiva con CuentasPorCobrar si ya existe deuda registrada para esta cuenta
            var arExistente = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == detalle.CuentaServicioId, cancellationToken);
            if (arExistente != null)
            {
                var cuenta = await _context.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == detalle.CuentaServicioId, cancellationToken);
                if (cuenta != null)
                {
                    arExistente.ActualizarMontoTotalAdministrativo(cuenta.CalcularTotal());
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
