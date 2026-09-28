using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CargarServiciosMasivoCommand : IRequest<List<CargarServicioResult>>
    {
        public Guid? CuentaId { get; set; }
        public Guid PacienteId { get; set; }
        public string TipoIngreso { get; set; } = string.Empty;
        public int? ConvenioId { get; set; }
        public string? OrigenCarga { get; set; } // "Enfermeria", "Hospitalizacion", "UCI", "Emergencia", etc.
        public Guid? SedeId { get; set; }
        public List<ServicioMasivoItemDto> Items { get; set; } = new List<ServicioMasivoItemDto>();
    }

    public class ServicioMasivoItemDto
    {
        public string ServicioId { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public decimal Honorario { get; set; }
        public decimal Cantidad { get; set; }
        public string TipoServicio { get; set; } = string.Empty;
        public Guid? MedicoId { get; set; }
        public DateTime? HoraCita { get; set; }
        public Guid? AreaClinicaId { get; set; }
        public Guid? SedeId { get; set; }
        public decimal? PrecioModificado { get; set; }
        public decimal? HonorarioModificado { get; set; }
        public string? SupervisorKey { get; set; }
    }

    public class CargarServiciosMasivoCommandHandler : IRequestHandler<CargarServiciosMasivoCommand, List<CargarServicioResult>>
    {
        private readonly IRequestHandler<CargarServicioACuentaCommand, CargarServicioResult> _singleHandler;
        private readonly ILogger<CargarServiciosMasivoCommandHandler> _logger;
        private readonly ICurrentUserService _currentUserService;

        public CargarServiciosMasivoCommandHandler(
            IRequestHandler<CargarServicioACuentaCommand, CargarServicioResult> singleHandler,
            ILogger<CargarServiciosMasivoCommandHandler> logger,
            ICurrentUserService currentUserService)
        {
            _singleHandler = singleHandler;
            _logger = logger;
            _currentUserService = currentUserService;
        }

        public CargarServiciosMasivoCommandHandler(
            IRequestHandler<CargarServicioACuentaCommand, CargarServicioResult> singleHandler,
            IApplicationDbContext context,
            ILogger<CargarServiciosMasivoCommandHandler> logger,
            ICurrentUserService currentUserService)
            : this(singleHandler, logger, currentUserService)
        {
        }

        public async Task<List<CargarServicioResult>> Handle(CargarServiciosMasivoCommand request, CancellationToken cancellationToken)
        {
            var items = request.Items ?? throw new InvalidOperationException("Debe indicar al menos un servicio para la carga masiva.");
            _logger.LogInformation("Iniciando CargarServiciosMasivo para Paciente {PacienteId}, cuenta {CuentaId} con {Count} items.", request.PacienteId, request.CuentaId, items.Count);
            
            var results = new List<CargarServicioResult>();
            
            try
            {
                for (var itemIndex = 0; itemIndex < items.Count; itemIndex++)
                {
                    var item = items[itemIndex];
                    _logger.LogDebug("Procesando item {ItemIndex} de carga masiva. Servicio {ServicioId}.", itemIndex + 1, item.ServicioId);
                    var singleCommand = new CargarServicioACuentaCommand
                    {
                        CuentaId = request.CuentaId,
                        PacienteId = request.PacienteId,
                        TipoIngreso = request.TipoIngreso,
                        ConvenioId = request.ConvenioId,
                        ServicioId = item.ServicioId,
                        Descripcion = item.Descripcion,
                        Precio = item.Precio,
                        Honorario = item.Honorario,
                        Cantidad = item.Cantidad,
                        TipoServicio = item.TipoServicio,
                        UsuarioOperadorId = _currentUserService.UserId,
                        MedicoId = item.MedicoId,
                        HoraCita = item.HoraCita,
                        AreaClinicaId = item.AreaClinicaId,
                        SedeId = item.SedeId ?? request.SedeId,
                        PrecioModificado = item.PrecioModificado,
                        HonorarioModificado = item.HonorarioModificado,
                        SupervisorKey = item.SupervisorKey,
                        IsPrivilegedUser = false,
                        OrigenCarga = request.OrigenCarga // Propagar origen de carga
                    };

                    var res = await _singleHandler.Handle(singleCommand, cancellationToken);
                    results.Add(res);
                }

                _logger.LogInformation("Carga masiva completada exitosamente. Total cargados: {Count}", results.Count);
                return results;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error durante la carga masiva para paciente {PacienteId}, cuenta {CuentaId}, tras procesar {ProcessedCount} items.",
                    request.PacienteId,
                    request.CuentaId,
                    results.Count);
                throw;
            }
        }
    }
}
