using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Notifications;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Common.Strategies
{
    public class ImagingLoadingStrategy : IServiceLoadingStrategy
    {
        private readonly IOrdenExternaService _externaService;
        private readonly IApplicationDbContext _context;
        private readonly IMediator _mediator;

        public ImagingLoadingStrategy(
            IOrdenExternaService externaService,
            IApplicationDbContext context,
            IMediator mediator,
            ICurrentUserService currentUserService)
        {
            _externaService = externaService;
            _context = context;
            _mediator = mediator;
        }

        public bool CanHandle(string tipoServicio, ServicioClinico? baseService)
        {
            return (baseService != null && (baseService.Category == ServiceCategoryConstants.Radiology ||
                                            baseService.Category == ServiceCategoryConstants.Tomography ||
                                            baseService.TipoServicioId == TipoServicioConstants.RayosX ||
                                            baseService.TipoServicioId == TipoServicioConstants.Tomografia)) ||
                   tipoServicio == TipoServicioConstants.RayosXString ||
                   tipoServicio == TipoServicioConstants.TomografiaString;
        }

        public async Task ExecuteAsync(
            CargarServicioACuentaCommand request,
            CuentaServicios cuenta,
            PacienteAdmision paciente,
            DetalleServicioCuenta detalle,
            ServicioClinico? baseService,
            CancellationToken cancellationToken)
        {
            // REGLA CONTABLE 1: El estudio técnico base (RX o Tomografía) SIEMPRE tiene Honorario = $0.00 y sin médico responsable.
            // El 100% del honorario del médico imagenólogo reside únicamente en el ítem hijo de Informe Médico vinculado por DetallePadreId.
            detalle.LimpiarMedicoResponsable();

            // REGLA CONTABLE 2: Nunca se auto-inyecta un Informe Médico oculto (ni en Seguros ni en Particulares).
            // Un estudio requiere informe única y exclusivamente si el operador lo indicó explícitamente o ya tiene un ítem Informe vinculado.
            var informeVinculado = cuenta.Detalles.FirstOrDefault(d =>
                d.Id != detalle.Id
                && d.DetallePadreId == detalle.Id
                && (d.TipoServicioId == TipoServicioConstants.Informe
                    || (d.TipoServicioNav != null && d.TipoServicioNav.Nombre == TipoServicioConstants.InformeString)));

            bool requiereInforme = request.RequiereInforme || informeVinculado != null;

            bool esRx = request.TipoServicio == TipoServicioConstants.RayosXString ||
                        (baseService != null && baseService.TipoServicioId == TipoServicioConstants.RayosX);

            string nombrePaciente = paciente.NombreCompleto ?? paciente.NombreCorto ?? "Paciente Desconocido";
            var medicoInterpreteId = informeVinculado?.MedicoResponsableId ?? request.MedicoInterpreteId;

            if (esRx)
            {
                await _externaService.EnviarOrdenRXAsync(
                    cuenta.Id,
                    paciente.Id,
                    detalle.Descripcion,
                    nombrePaciente,
                    cancellationToken,
                    requiereInforme,
                    medicoInterpreteId,
                    detalle.Id);
            }
            else
            {
                await _externaService.EnviarOrdenTomoAsync(
                    cuenta.Id,
                    paciente.Id,
                    detalle.Descripcion,
                    nombrePaciente,
                    cancellationToken,
                    requiereInforme,
                    medicoInterpreteId,
                    detalle.Id);
            }

            if (_context.OrdenesImagenes != null)
            {
                var orden = await _context.OrdenesImagenes
                    .Where(o => o.DetalleServicioId == detalle.Id)
                    .OrderByDescending(o => o.FechaCreacion)
                    .FirstOrDefaultAsync(cancellationToken);

                orden ??= await _context.OrdenesImagenes
                    .Where(o => o.CuentaId == cuenta.Id
                             && o.PacienteId == paciente.Id
                             && o.Estudio == detalle.Descripcion
                             && o.DetalleServicioId == null)
                    .OrderByDescending(o => o.FechaCreacion)
                    .FirstOrDefaultAsync(cancellationToken);

                if (orden != null)
                {
                    orden.DetalleServicioId ??= detalle.Id;
                    orden.RequiereInforme = requiereInforme;
                    if (medicoInterpreteId.HasValue)
                    {
                        orden.MedicoInterpreteId = medicoInterpreteId;
                    }
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }

            // Emitir evento desacoplado vía MediatR para SignalR bandejas
            string areaOrigen = request.OrigenCarga
                ?? cuenta.TipoIngresoNav?.Nombre
                ?? TipoIngresoConstants.ToLegacyString(cuenta.TipoIngresoId);

            var notification = new ServicioCargadoNotification(new ServicioCargadoParams(
                esRx ? TipoServicioConstants.RayosXString : TipoServicioConstants.TomografiaString,
                request.OrigenCarga ?? request.TipoIngreso,
                paciente.Id,
                nombrePaciente,
                areaOrigen,
                detalle.Descripcion,
                null,
                request.HoraCita
            ));

            await _mediator.Publish(notification, cancellationToken);
        }
    }
}
