using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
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

        public RemoveServicioDeCuentaCommandHandler(IBillingRepository repository, IApplicationDbContext? context = null)
        {
            _repository = repository;
            _context = context;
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

            await ValidarRestriccionImagenologiaAsync(request.CuentaId, detalle.Descripcion, cancellationToken);
            await CancelarCitaMedicaSiAplicaAsync(request, detalle, cancellationToken);
            var padreId = detalle.DetallePadreId;
            var eraInforme = detalle.TipoServicioId == TipoServicioConstants.Informe || padreId.HasValue;
            var padreDescripcion = padreId.HasValue
                ? cuenta.Detalles.FirstOrDefault(d => d.Id == padreId.Value)?.Descripcion
                : null;
            RemoverDetalleYDependencias(cuenta, request.DetalleId);
            if (eraInforme)
            {
                await RevertirRequiereInformeSiAplicaAsync(cuenta, padreId, padreDescripcion, cancellationToken);
            }
            await SincronizarCuentaPorCobrarAsync(cuenta.Id, cuenta.CalcularTotal(), cancellationToken);

            await _repository.GuardarCambiosAsync(cancellationToken);
            if (_context != null && eraInforme)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            return true;
        }

        private async Task RevertirRequiereInformeSiAplicaAsync(
            CuentaServicios cuenta,
            Guid? padreId,
            string? padreDescripcion,
            CancellationToken cancellationToken)
        {
            if (_context?.OrdenesImagenes == null) return;

            if (!string.IsNullOrEmpty(padreDescripcion))
            {
                bool sigueConInforme = cuenta.Detalles.Any(d => d.DetallePadreId == padreId);
                if (!sigueConInforme)
                {
                    var ordenVinculada = await _context.OrdenesImagenes
                        .Where(o => o.CuentaId == cuenta.Id && o.Estudio == padreDescripcion && o.Estado == EstadoOrdenImagen.Pendiente)
                        .OrderByDescending(o => o.FechaCreacion)
                        .FirstOrDefaultAsync(cancellationToken);
                    if (ordenVinculada != null && string.IsNullOrEmpty(ordenVinculada.Informe))
                    {
                        ordenVinculada.RequiereInforme = false;
                    }
                }
                return;
            }

            int informesRestantes = cuenta.Detalles.Count(d => d.TipoServicioId == TipoServicioConstants.Informe);
            var ordenesConInforme = await _context.OrdenesImagenes
                .Where(o => o.CuentaId == cuenta.Id && o.Estado == EstadoOrdenImagen.Pendiente && o.RequiereInforme)
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync(cancellationToken);

            while (ordenesConInforme.Count > informesRestantes && ordenesConInforme.Count > 0)
            {
                var candidata = ordenesConInforme[0];
                if (string.IsNullOrEmpty(candidata.Informe))
                {
                    candidata.RequiereInforme = false;
                }
                ordenesConInforme.RemoveAt(0);
            }
        }

        private async Task ValidarRestriccionImagenologiaAsync(Guid cuentaId, string descripcionEstudio, CancellationToken cancellationToken)
        {
            if (_context == null) return;

            var orden = await _context.OrdenesImagenes
                .FirstOrDefaultAsync(o => o.CuentaId == cuentaId && o.Estudio == descripcionEstudio, cancellationToken);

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

        private async Task SincronizarCuentaPorCobrarAsync(Guid cuentaId, decimal nuevoTotal, CancellationToken cancellationToken)
        {
            if (_context?.CuentasPorCobrar == null) return;

            var arExistente = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == cuentaId, cancellationToken);

            arExistente?.ActualizarMontoTotalAdministrativo(nuevoTotal);
        }
    }
}
