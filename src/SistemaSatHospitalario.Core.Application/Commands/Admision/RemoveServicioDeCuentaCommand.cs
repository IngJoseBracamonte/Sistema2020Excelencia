using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class RemoveServicioDeCuentaCommand : IRequest<bool>
    {
        public Guid CuentaId { get; set; }
        public Guid DetalleId { get; set; }
        public Guid? MedicoId { get; set; } // V4.6 Precision Metadata
        public DateTime? HoraCita { get; set; } // V4.6 Precision Metadata
    }

    public class RemoveServicioDeCuentaCommandHandler : IRequestHandler<RemoveServicioDeCuentaCommand, bool>
    {
        private readonly IBillingRepository _repository;
        private readonly IApplicationDbContext? _context;
        private readonly IInventoryService? _inventoryService;

        public RemoveServicioDeCuentaCommandHandler(
            IBillingRepository repository,
            IApplicationDbContext? context = null,
            IInventoryService? inventoryService = null)
        {
            _repository = repository;
            _context = context;
            _inventoryService = inventoryService;
        }

        public async Task<bool> Handle(RemoveServicioDeCuentaCommand request, CancellationToken cancellationToken)
        {
            var cuenta = await _repository.ObtenerCuentaPorIdAsync(request.CuentaId, cancellationToken);
            if (cuenta == null)
            {
                throw new InvalidOperationException("La cuenta especificada no existe.");
            }

            var detalle = cuenta.Detalles.FirstOrDefault(d => d.Id == request.DetalleId);
            if (detalle == null)
            {
                await _repository.GuardarCambiosAsync(cancellationToken);
                return true;
            }

            await ValidarRestriccionImagenologiaAsync(request.CuentaId, detalle, cancellationToken);
            await CancelarCitaMedicaSiAplicaAsync(request, detalle, cancellationToken);

            var padreId = detalle.DetallePadreId;
            var eraInforme = detalle.TipoServicioId == TipoServicioConstants.Informe || padreId.HasValue;
            var eraEstudioImagen = !eraInforme
                && (detalle.TipoServicioId == TipoServicioConstants.RX || detalle.TipoServicioId == TipoServicioConstants.Tomo);
            var padreDescripcion = padreId.HasValue
                ? cuenta.Detalles.FirstOrDefault(d => d.Id == padreId.Value)?.Descripcion
                : null;

            // Return BOM/direct-insumo consumption for the detail and any dependent details
            // before removing them. The inventory service only tracks changes; this handler's
            // SaveChanges persists the stock, return movements and detail removal together.
            var detallesAEliminar = cuenta.Detalles
                .Where(d => d.Id == request.DetalleId || d.DetallePadreId == request.DetalleId)
                .ToList();

            foreach (var detalleAEliminar in detallesAEliminar)
            {
                if (_inventoryService != null)
                {
                    await _inventoryService.RestoreInventoryForServiceDetailAsync(
                        detalleAEliminar.Id,
                        cuenta.Id,
                        usuarioId: null,
                        cancellationToken);
                }
                else if (_context?.ConsumosServiciosRealizados != null &&
                         await _context.ConsumosServiciosRealizados.AnyAsync(
                             c => c.DetalleServicioCuentaId == detalleAEliminar.Id && c.FechaReversion == null,
                             cancellationToken))
                {
                    throw new InvalidOperationException(
                        "No se puede anular este servicio porque el servicio de reversión de inventario no está disponible.");
                }
            }

            RemoverDetalleYDependencias(cuenta, request.DetalleId);

            bool huboCambiosOrdenImagen = false;
            if (eraInforme)
            {
                huboCambiosOrdenImagen = await RevertirRequiereInformeSiAplicaAsync(cuenta, padreId, padreDescripcion, cancellationToken);
            }
            else if (eraEstudioImagen)
            {
                huboCambiosOrdenImagen = await AnularOrdenImagenPendienteAsync(cuenta.Id, detalle.Id, detalle.Descripcion, cancellationToken);
            }

            await SincronizarCuentaPorCobrarAsync(cuenta.Id, cuenta.CalcularTotal(), cuenta.EstaAbierta, cancellationToken);

            await _repository.GuardarCambiosAsync(cancellationToken);
            if (_context != null && huboCambiosOrdenImagen)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            return true;
        }

        private async Task<bool> AnularOrdenImagenPendienteAsync(
            Guid cuentaId,
            Guid detalleId,
            string descripcionEstudio,
            CancellationToken cancellationToken)
        {
            if (_context?.OrdenesImagenes == null) return false;

            var orden = await _context.OrdenesImagenes
                .FirstOrDefaultAsync(o => o.DetalleServicioId == detalleId && o.Estado == EstadoOrdenImagen.Pendiente, cancellationToken);

            orden ??= await _context.OrdenesImagenes
                .Where(o => o.CuentaId == cuentaId
                         && o.Estudio == descripcionEstudio
                         && o.DetalleServicioId == null
                         && o.Estado == EstadoOrdenImagen.Pendiente)
                .OrderByDescending(o => o.FechaCreacion)
                .FirstOrDefaultAsync(cancellationToken);

            if (orden == null) return false;

            orden.Estado = EstadoOrdenImagen.Anulado;
            orden.FechaProcesado = DateTime.UtcNow;
            orden.ProcesadoPor = "Anulado desde Facturación";
            return true;
        }

        private async Task<bool> RevertirRequiereInformeSiAplicaAsync(
            CuentaServicios cuenta,
            Guid? padreId,
            string? padreDescripcion,
            CancellationToken cancellationToken)
        {
            if (_context?.OrdenesImagenes == null) return false;

            if (padreId.HasValue)
            {
                bool sigueConInforme = cuenta.Detalles.Any(d => d.DetallePadreId == padreId);
                if (!sigueConInforme)
                {
                    var ordenVinculada = await _context.OrdenesImagenes
                        .Where(o => o.DetalleServicioId == padreId.Value && o.Estado == EstadoOrdenImagen.Pendiente)
                        .OrderByDescending(o => o.FechaCreacion)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (ordenVinculada == null && !string.IsNullOrEmpty(padreDescripcion))
                    {
                        ordenVinculada = await _context.OrdenesImagenes
                            .Where(o => o.CuentaId == cuenta.Id
                                     && o.Estudio == padreDescripcion
                                     && o.DetalleServicioId == null
                                     && o.Estado == EstadoOrdenImagen.Pendiente)
                            .OrderByDescending(o => o.FechaCreacion)
                            .FirstOrDefaultAsync(cancellationToken);
                    }

                    if (ordenVinculada != null && string.IsNullOrEmpty(ordenVinculada.Informe))
                    {
                        ordenVinculada.RequiereInforme = false;
                        return true;
                    }
                }
                return false;
            }

            int informesRestantes = cuenta.Detalles.Count(d => d.TipoServicioId == TipoServicioConstants.Informe);
            var ordenesConInforme = await _context.OrdenesImagenes
                .Where(o => o.CuentaId == cuenta.Id && o.Estado == EstadoOrdenImagen.Pendiente && o.RequiereInforme)
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync(cancellationToken);

            bool modificado = false;
            while (ordenesConInforme.Count > informesRestantes && ordenesConInforme.Count > 0)
            {
                var candidata = ordenesConInforme[0];
                if (string.IsNullOrEmpty(candidata.Informe))
                {
                    candidata.RequiereInforme = false;
                    modificado = true;
                }
                ordenesConInforme.RemoveAt(0);
            }

            return modificado;
        }

        private async Task ValidarRestriccionImagenologiaAsync(
            Guid cuentaId,
            DetalleServicioCuenta detalle,
            CancellationToken cancellationToken)
        {
            if (_context?.OrdenesImagenes == null) return;

            var targetDetalleId = detalle.DetallePadreId ?? detalle.Id;
            var orden = await _context.OrdenesImagenes
                .FirstOrDefaultAsync(o => o.DetalleServicioId == targetDetalleId, cancellationToken);

            if (orden == null && !detalle.DetallePadreId.HasValue)
            {
                orden = await _context.OrdenesImagenes
                    .FirstOrDefaultAsync(
                        o => o.CuentaId == cuentaId
                          && o.Estudio == detalle.Descripcion
                          && o.DetalleServicioId == null,
                        cancellationToken);
            }

            if (orden == null) return;

            bool ordenYaProcesada = orden.Estado == EstadoOrdenImagen.Procesado || !string.IsNullOrEmpty(orden.LinkInforme);
            if (ordenYaProcesada)
            {
                throw new InvalidOperationException("No se puede anular un servicio de imagenología que ya ha sido procesado o cuenta con un informe adjunto.");
            }
        }

        private async Task CancelarCitaMedicaSiAplicaAsync(
            RemoveServicioDeCuentaCommand request,
            DetalleServicioCuenta detalle,
            CancellationToken cancellationToken)
        {
            var effectiveMedicoId = request.MedicoId ?? detalle.MedicoResponsableId;
            bool esConsultaMedica = detalle.TipoServicioId == TipoServicioConstants.Medico;

            if (effectiveMedicoId.HasValue
                && effectiveMedicoId.Value != Guid.Empty
                && (request.HoraCita.HasValue || esConsultaMedica))
            {
                await _repository.CancelarCitaMedicaAsync(request.CuentaId, effectiveMedicoId.Value, request.HoraCita, cancellationToken);
            }
        }

        private static void RemoverDetalleYDependencias(CuentaServicios cuenta, Guid detalleId)
        {
            var detallesHijos = cuenta.Detalles.Where(d => d.DetallePadreId == detalleId).ToList();
            foreach (var hijo in detallesHijos)
            {
                cuenta.RemoverServicioPorDetalleId(hijo.Id);
            }

            cuenta.RemoverServicioPorDetalleId(detalleId);
        }

        private async Task SincronizarCuentaPorCobrarAsync(Guid cuentaId, decimal nuevoTotal, bool cuentaEstaAbierta, CancellationToken cancellationToken)
        {
            if (_context?.CuentasPorCobrar == null) return;

            var arExistente = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

            if (arExistente == null) return;

            if (cuentaEstaAbierta && arExistente.Estado == EstadoConstants.Cobrada)
            {
                arExistente.SincronizarMontos(nuevoTotal, arExistente.MontoPagadoBase);
            }
            else
            {
                arExistente.ActualizarMontoTotalAdministrativo(nuevoTotal);
            }
        }
    }
}
