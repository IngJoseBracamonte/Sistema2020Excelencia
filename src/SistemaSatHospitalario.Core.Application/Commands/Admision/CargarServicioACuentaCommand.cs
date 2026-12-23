
using MediatR;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CargarServicioACuentaCommand : IRequest<CargarServicioResult>, IAuditablePriceRequest
    {
        public Guid? CuentaId { get; set; }
        // Se estandarizó de int a Guid para identidad nativa (V11.1)
        public Guid PacienteId { get; set; }
        public string TipoIngreso { get; set; } = string.Empty; // Particular, Seguro, Hospitalizacion, Emergencia
        // Se mantiene int? para ConvenioId por ahora (referencia Legacy)
        public int? ConvenioId { get; set; }
        public string ServicioId { get; set; } = string.Empty; // V11.9 Support
        public string Descripcion { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public decimal Honorario { get; set; }
        public decimal Cantidad { get; set; }
        public string TipoServicio { get; set; } = string.Empty; // Medico, RX, Laboratorio, Insumo

        public string? SupervisorKey { get; set; } // V1.0 Security Matrix
        public bool IsPrivilegedUser { get; set; } // V1.0 Security Matrix
        public decimal? PrecioModificado { get; set; }
        public decimal? HonorarioModificado { get; set; }
        public string? OrigenCarga { get; set; } // "Enfermeria", "Hospitalizacion", "UCI", "Emergencia", etc.
        
        // Usuario que realiza la operación (Guid para vinculación con UsuarioHospital)
        public Guid? UsuarioOperadorId { get; set; }

        // Datos para Cita Médica (solo si TipoServicio == "Medico")
        public Guid? MedicoId { get; set; }
        public DateTime? HoraCita { get; set; }
        public string? Comentario { get; set; }
        public Guid? AreaClinicaId { get; set; }
        public Guid? SedeId { get; set; }

        // Datos para Imagenología (RX / Tomografía con Informe opcional 1 a 1)
        public bool RequiereInforme { get; set; }
        public Guid? MedicoInterpreteId { get; set; }
        public bool OmitirAutoInyeccionInforme { get; set; }
        public Guid? DetallePadreId { get; set; }

        // Datos para Cirugía/Procedimiento Complejo con Múltiples Médicos
        public global::System.Collections.Generic.List<MedicoRolInputDto>? MedicosRoles { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    public class MedicoRolInputDto
    {
        public Guid MedicoId { get; set; }
        public string Rol { get; set; } = string.Empty;
        public decimal MontoHonorario { get; set; }
    }

    public record CargarServicioResult(Guid CuentaId, Guid DetalleId);

    public class CargarServicioACuentaCommandHandler : IRequestHandler<CargarServicioACuentaCommand, CargarServicioResult>
    {
        private readonly IBillingRepository _repository;
        private readonly IOrdenExternaService _externaService;
        private readonly IApplicationDbContext _context;
        private readonly IHonorariumMapperService _mapperService;
        private readonly IInventoryService _inventoryService;
        private readonly ILogger<CargarServicioACuentaCommandHandler> _logger;
        private readonly Common.Strategies.IServiceLoadingStrategyFactory _strategyFactory;
        private readonly ICurrentUserService _currentUserService;
        private readonly IAreaClinicaValidationService _areaClinicaValidationService;

        public CargarServicioACuentaCommandHandler(
            IBillingRepository repository,
            IOrdenExternaService externaService,
            IApplicationDbContext context,
            IHonorariumMapperService mapperService,
            IInventoryService inventoryService,
            ILegacyLabRepository legacyRepository,
            ILogger<CargarServicioACuentaCommandHandler> logger,
            ICurrentUserService currentUserService,
            IAreaClinicaValidationService areaClinicaValidationService,
            Common.Strategies.IServiceLoadingStrategyFactory? strategyFactory = null,
            IMediator? mediator = null)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
            _externaService = externaService ?? throw new ArgumentNullException(nameof(externaService));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _mapperService = mapperService ?? throw new ArgumentNullException(nameof(mapperService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _areaClinicaValidationService = areaClinicaValidationService
                ?? throw new ArgumentNullException(nameof(areaClinicaValidationService));

            if (strategyFactory != null)
            {
                _strategyFactory = strategyFactory;
                return;
            }

            var med = mediator ?? new NullMediator();
            var strategies = new global::System.Collections.Generic.List<Common.Strategies.IServiceLoadingStrategy>
            {
                new Common.Strategies.ConsultationLoadingStrategy(repository, context, med),
                new Common.Strategies.LegacyLabLoadingStrategy(
                    legacyRepository,
                    context,
                    new Microsoft.Extensions.Logging.Abstractions.NullLogger<Common.Strategies.LegacyLabLoadingStrategy>(),
                    med),
                new Common.Strategies.ImagingLoadingStrategy(externaService, context, med, _currentUserService),
                new Common.Strategies.InventoryLoadingStrategy(),
                new Common.Strategies.OperatingRoomLoadingStrategy(),
                new Common.Strategies.FallbackLoadingStrategy()
            };
            _strategyFactory = new Common.Strategies.ServiceLoadingStrategyFactory(strategies);
        }

        public async Task<CargarServicioResult> Handle(
            CargarServicioACuentaCommand request,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "Iniciando CargarServicioACuenta para Paciente {PacienteId}, Servicio {ServicioId}",
                request.PacienteId,
                request.ServicioId);

            var paciente = await ObtenerPacienteAsync(request.PacienteId, cancellationToken);
            var baseService = await ObtenerServicioBaseAsync(request.ServicioId, cancellationToken);
            var tipoServicioEfectivo = ResolveTipoServicioEfectivo(baseService, request.TipoServicio);
            var esConsulta = EsConsulta(baseService, tipoServicioEfectivo);

            await ValidarPrecioYClaveSupervisorAsync(request, baseService, esConsulta, cancellationToken);

            var cuenta = await GetOrCreateCuentaAsync(paciente.Id, request, cancellationToken);
            await ValidarAreaSolicitadaAsync(request.AreaClinicaId, cancellationToken);

            var clasificacion = await ObtenerClasificacionServicioAsync(
                request,
                baseService,
                tipoServicioEfectivo,
                esConsulta,
                cancellationToken);

            var precios = await ResolverPreciosServicioAsync(
                request,
                baseService,
                clasificacion,
                cancellationToken);

            var areaClinicaId = await ResolverAreaClinicaEfectivaAsync(
                request.AreaClinicaId,
                cuenta.AreaClinicaId,
                cancellationToken);

            var esInforme = EsInforme(baseService, tipoServicioEfectivo);
            var detalle = CrearDetalleServicio(
                request,
                cuenta,
                baseService,
                clasificacion,
                precios,
                areaClinicaId,
                esInforme);

            if (_context.DetallesServicioCuenta != null)
            {
                _context.DetallesServicioCuenta.Add(detalle);
            }

            await AsignarMedicosYHonorariosAsync(
                request,
                detalle,
                tipoServicioEfectivo,
                esConsulta,
                cancellationToken);

            await NotificarSistemasExternosAsync(request, cancellationToken);

            var strategy = _strategyFactory.GetStrategy(tipoServicioEfectivo, baseService);
            await strategy.ExecuteAsync(
                request,
                cuenta,
                paciente,
                detalle,
                baseService,
                cancellationToken);

            await VincularInformeConEstudioAsync(
                request,
                cuenta,
                paciente,
                detalle,
                esInforme,
                cancellationToken);

            var targetSedeId = await ResolverSedeDestinoAsync(request, cuenta, cancellationToken);
            var deductContext = new DeductServiceContext(
                detalle.Id,
                detalle.ServicioId,
                baseService?.Codigo ?? string.Empty,
                detalle.Descripcion,
                detalle.Cantidad,
                cuenta.Id,
                targetSedeId,
                _currentUserService.UserId);

            await SincronizarCuentaPorCobrarAsync(cuenta, cancellationToken);
            await _inventoryService.DeductInventoryForServiceDetailAsync(deductContext, cancellationToken);
            await _repository.GuardarCambiosAsync(cancellationToken);

            _logger.LogInformation(
                "Servicio cargado exitosamente en cuenta {CuentaId}. Detalle: {DetalleId}",
                cuenta.Id,
                detalle.Id);

            return new CargarServicioResult(cuenta.Id, detalle.Id);
        }

        private async Task<PacienteAdmision> ObtenerPacienteAsync(
            Guid pacienteId,
            CancellationToken cancellationToken)
        {
            var paciente = await _context.PacientesAdmision
                .FirstOrDefaultAsync(p => p.Id == pacienteId, cancellationToken);

            return paciente ?? throw new InvalidOperationException(
                $"No se encontró un paciente con el ID: {pacienteId}. Asegúrese de registrarlo primero.");
        }

        private async Task<ServicioClinico?> ObtenerServicioBaseAsync(
            string servicioId,
            CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(servicioId, out var serviceGuid))
            {
                return null;
            }

            return await _context.ServiciosClinicos
                .FirstOrDefaultAsync(s => s.Id == serviceGuid, cancellationToken);
        }

        private async Task ValidarAreaSolicitadaAsync(
            Guid? areaClinicaId,
            CancellationToken cancellationToken)
        {
            if (!areaClinicaId.HasValue)
            {
                return;
            }

            await _areaClinicaValidationService.ValidateAreaClinicaExistsOrThrowAsync(
                areaClinicaId,
                cancellationToken);
        }

        private static string ResolveTipoServicioEfectivo(
            ServicioClinico? servicio,
            string tipoSolicitado)
        {
            if (servicio != null && (servicio.EsServicioInforme
                || servicio.TipoServicioId == TipoServicioConstants.Informe
                || string.Equals(
                    servicio.TipoServicio,
                    TipoServicioConstants.InformeString,
                    StringComparison.OrdinalIgnoreCase)
                || string.Equals(
                    servicio.Codigo,
                    "S006",
                    StringComparison.OrdinalIgnoreCase)))
            {
                return TipoServicioConstants.InformeString;
            }

            if (servicio == null || servicio.TipoServicioId <= 0)
            {
                return tipoSolicitado;
            }

            return servicio.TipoServicioId switch
            {
                TipoServicioConstants.Medico => EstadoConstants.Medico,
                TipoServicioConstants.Laboratorio => EstadoConstants.Laboratorio,
                TipoServicioConstants.RX => EstadoConstants.RX,
                TipoServicioConstants.Tomo => EstadoConstants.TOMO,
                TipoServicioConstants.Insumo => TipoServicioConstants.TipoInsumoMedicamento,
                TipoServicioConstants.Informe => TipoServicioConstants.InformeString,
                _ => servicio.TipoServicio
            };
        }

        private static bool EsConsulta(ServicioClinico? servicio, string tipoServicioEfectivo)
        {
            return servicio?.TipoServicioId == TipoServicioConstants.Medico
                || servicio?.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Consultation
                || EstadoConstants.EsConsulta(tipoServicioEfectivo);
        }

        private async Task<ClasificacionServicioCarga> ObtenerClasificacionServicioAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            string tipoServicioEfectivo,
            bool esConsulta,
            CancellationToken cancellationToken)
        {
            var esLaboratorio = baseService?.TipoServicioId == TipoServicioConstants.Laboratorio
                || baseService?.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory
                || EstadoConstants.EsLaboratorio(tipoServicioEfectivo);

            var esRadiologia = baseService?.TipoServicioId is TipoServicioConstants.RX or TipoServicioConstants.Tomo
                || baseService?.Category is SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Radiology
                    or SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Tomography
                || tipoServicioEfectivo == EstadoConstants.RX
                || tipoServicioEfectivo == EstadoConstants.TOMO;

            var cantidad = await ResolverCantidadServicioAsync(
                request,
                baseService,
                esConsulta,
                esLaboratorio,
                esRadiologia,
                cancellationToken);

            var legacyMappingId = ResolverLegacyMappingId(request.ServicioId, baseService, esLaboratorio);

            return new ClasificacionServicioCarga(
                esConsulta,
                esLaboratorio,
                esRadiologia,
                cantidad,
                legacyMappingId);
        }

        private async Task<decimal> ResolverCantidadServicioAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            bool esConsulta,
            bool esLaboratorio,
            bool esRadiologia,
            CancellationToken cancellationToken)
        {
            var cantidad = esConsulta || esLaboratorio || esRadiologia
                ? 1m
                : Math.Max(0.01m, request.Cantidad);

            if (!await EsUnidadEnteraAsync(request.ServicioId, baseService, cancellationToken)
                || esConsulta || esLaboratorio || esRadiologia)
            {
                return cantidad;
            }

            if (request.Cantidad % 1m != 0)
            {
                throw new InvalidOperationException(
                    $"El ítem '{request.Descripcion}' se dispensa por unidad entera y no permite cantidades decimales ({request.Cantidad}). Ingrese un número entero.");
            }

            return Math.Max(1m, Math.Round(cantidad));
        }

        private async Task<bool> EsUnidadEnteraAsync(
            string servicioId,
            ServicioClinico? baseService,
            CancellationToken cancellationToken)
        {
            if (baseService != null)
            {
                return !baseService.PermiteFraccionamiento
                    || UnidadMedidaConstants.EsUnidadEntera(baseService.UnidadMedida);
            }

            if (!Guid.TryParse(servicioId, out var serviceGuid))
            {
                return false;
            }

            var insumo = await _context.Insumos
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == serviceGuid, cancellationToken);

            return insumo != null
                && (!insumo.PermiteFraccionamiento
                    || insumo.UnidadMedidaId == UnidadMedidaConstants.UnidadId);
        }

        private static string? ResolverLegacyMappingId(
            string servicioId,
            ServicioClinico? baseService,
            bool esLaboratorio)
        {
            if (esLaboratorio)
            {
                if (string.IsNullOrEmpty(servicioId))
                {
                    throw new InvalidOperationException(
                        "Se requiere un ID de perfil para servicios de Laboratorio.");
                }

                return servicioId;
            }

            return baseService?.LegacyMappingId;
        }

        private async Task<PreciosServicioCarga> ResolverPreciosServicioAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            ClasificacionServicioCarga clasificacion,
            CancellationToken cancellationToken)
        {
            var precioFinal = request.PrecioModificado ?? request.Precio;
            var honorarioFinal = request.HonorarioModificado ?? request.Honorario;

            if (request.PrecioModificado.HasValue || request.HonorarioModificado.HasValue)
            {
                return new PreciosServicioCarga(precioFinal, honorarioFinal);
            }

            var precioBase = await ResolverPrecioBaseAsync(
                request,
                baseService,
                clasificacion.EsLaboratorio,
                cancellationToken);

            var esEstudioImagenBase = EsEstudioImagenBase(baseService, clasificacion.EsRadiologia);
            var honorarioMedico = await ResolverHonorarioMedicoAsync(
                request,
                baseService,
                clasificacion.EsConsulta,
                esEstudioImagenBase,
                cancellationToken);

            if (esEstudioImagenBase && honorarioMedico <= 0 && baseService != null)
            {
                honorarioMedico = baseService.HonorarioBase;
            }

            if (baseService != null || clasificacion.EsLaboratorio)
            {
                if (request.Precio == precioBase
                    && (request.Honorario == 0
                        || (baseService != null && request.Honorario == baseService.HonorarioBase)))
                {
                    precioFinal = precioBase + honorarioMedico;
                }

                honorarioFinal = ResolverHonorarioFinal(request.Honorario, honorarioMedico, precioBase);
            }

            return new PreciosServicioCarga(precioFinal, honorarioFinal);
        }

        private async Task<decimal> ResolverPrecioBaseAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            bool esLaboratorio,
            CancellationToken cancellationToken)
        {
            var precioBase = baseService?.PrecioBase ?? 0m;
            if (!request.ConvenioId.HasValue)
            {
                return precioBase;
            }

            if (esLaboratorio)
            {
                return await ResolverPrecioConvenioLaboratorioAsync(
                    request.ServicioId,
                    request.ConvenioId.Value,
                    precioBase,
                    cancellationToken);
            }

            if (baseService == null)
            {
                return precioBase;
            }

            var precioConvenio = await _context.PreciosServicioConvenio
                .FirstOrDefaultAsync(
                    p => p.SeguroConvenioId == request.ConvenioId.Value
                        && p.ServicioClinicoId == baseService.Id,
                    cancellationToken);

            return precioConvenio?.PrecioDiferencial ?? precioBase;
        }

        private async Task<decimal> ResolverPrecioConvenioLaboratorioAsync(
            string servicioId,
            int convenioId,
            decimal precioBase,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(servicioId, out var perfilId))
            {
                return precioBase;
            }

            var precioConvenio = await _context.ConvenioPerfilPrecios
                .FirstOrDefaultAsync(
                    x => x.SeguroConvenioId == convenioId && x.PerfilId == perfilId,
                    cancellationToken);

            return precioConvenio != null && precioConvenio.PrecioUSD > 0
                ? precioConvenio.PrecioUSD
                : precioBase;
        }

        private async Task<decimal> ResolverHonorarioMedicoAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            bool esConsulta,
            bool esEstudioImagenBase,
            CancellationToken cancellationToken)
        {
            if (baseService == null || esEstudioImagenBase)
            {
                return 0m;
            }

            if (esConsulta)
            {
                if (!request.MedicoId.HasValue)
                {
                    return baseService.HonorarioBase;
                }

                var medico = await _context.Medicos.FirstOrDefaultAsync(
                    m => m.Id == request.MedicoId.Value,
                    cancellationToken);

                return medico?.HonorarioBase ?? 0m;
            }

            if (!request.MedicoId.HasValue)
            {
                return baseService.HonorarioBase;
            }

            var serviceGuid = Guid.TryParse(request.ServicioId, out var parsedGuid)
                ? parsedGuid
                : Guid.Empty;

            var honorarioPersonalizado = await _context.HonorariosMedicosServicios
                .FirstOrDefaultAsync(
                    h => h.ServicioId == serviceGuid && h.MedicoId == request.MedicoId.Value,
                    cancellationToken);

            return honorarioPersonalizado?.MontoHonorario ?? baseService.HonorarioBase;
        }

        private static bool EsEstudioImagenBase(
            ServicioClinico? baseService,
            bool esRadiologia)
        {
            return esRadiologia && !EsInforme(baseService, baseService?.TipoServicio ?? string.Empty);
        }

        private static decimal ResolverHonorarioFinal(
            decimal honorarioSolicitado,
            decimal honorarioMedico,
            decimal precioBase)
        {
            if (honorarioSolicitado == 0 || honorarioSolicitado == honorarioMedico + precioBase)
            {
                return honorarioMedico;
            }

            return honorarioSolicitado;
        }

        private async Task<Guid?> ResolverAreaClinicaEfectivaAsync(
            Guid? areaSolicitadaId,
            Guid? areaCuentaId,
            CancellationToken cancellationToken)
        {
            if (areaSolicitadaId.HasValue && areaSolicitadaId.Value != Guid.Empty)
            {
                if (await ExisteAreaClinicaAsync(areaSolicitadaId.Value, cancellationToken))
                {
                    return areaSolicitadaId.Value;
                }

                var areaDeSede = await _context.AreasClinicas
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.SedeId == areaSolicitadaId.Value, cancellationToken);

                if (areaDeSede != null)
                {
                    return areaDeSede.Id;
                }
            }

            return areaCuentaId.HasValue
                && await ExisteAreaClinicaAsync(areaCuentaId.Value, cancellationToken)
                    ? areaCuentaId
                    : null;
        }

        private Task<bool> ExisteAreaClinicaAsync(
            Guid areaClinicaId,
            CancellationToken cancellationToken)
        {
            return _context.AreasClinicas
                .AsNoTracking()
                .AnyAsync(a => a.Id == areaClinicaId, cancellationToken);
        }

        private DetalleServicioCuenta CrearDetalleServicio(
            CargarServicioACuentaCommand request,
            CuentaServicios cuenta,
            ServicioClinico? baseService,
            ClasificacionServicioCarga clasificacion,
            PreciosServicioCarga precios,
            Guid? areaClinicaId,
            bool esInforme)
        {
            var servicioGuid = !clasificacion.EsLaboratorio
                && Guid.TryParse(request.ServicioId, out var parsedServicioGuid)
                    ? parsedServicioGuid
                    : Guid.Empty;

            var tipoServicioId = esInforme
                ? TipoServicioConstants.Informe
                : (baseService?.TipoServicioId > 0 ? baseService.TipoServicioId : null);

            return cuenta.AgregarServicio(
                servicioGuid,
                request.Descripcion,
                new ServicioItemPrecios(precios.Precio, precios.Honorario, clasificacion.Cantidad),
                new DetalleServicioConfig(
                    TipoServicioId: tipoServicioId,
                    AreaClinicaId: areaClinicaId,
                    DetallePadreId: request.DetallePadreId,
                    UsuarioCargaId: _currentUserService.UserId,
                    LegacyMappingId: clasificacion.LegacyMappingId,
                    TipoServicioTexto: esInforme
                        ? TipoServicioConstants.InformeString
                        : ResolveTipoServicioEfectivo(baseService, request.TipoServicio),
                    MostrarEnCompromiso: baseService?.MostrarEnCompromiso ?? false));
        }

        private static bool EsInforme(
            ServicioClinico? baseService,
            string tipoServicioEfectivo)
        {
            return string.Equals(
                    tipoServicioEfectivo,
                    TipoServicioConstants.InformeString,
                    StringComparison.OrdinalIgnoreCase)
                || (baseService != null
                    && (baseService.EsServicioInforme
                        || baseService.TipoServicioId == TipoServicioConstants.Informe
                        || string.Equals(
                            baseService.TipoServicio,
                            TipoServicioConstants.InformeString,
                            StringComparison.OrdinalIgnoreCase)
                        || string.Equals(
                            baseService.Codigo,
                            "S006",
                            StringComparison.OrdinalIgnoreCase)));
        }

        private async Task VincularInformeConEstudioAsync(
            CargarServicioACuentaCommand request,
            CuentaServicios cuenta,
            PacienteAdmision paciente,
            DetalleServicioCuenta detalle,
            bool esInforme,
            CancellationToken cancellationToken)
        {
            if (!esInforme)
            {
                return;
            }

            var estudioVinculado = ResolverEstudioVinculado(cuenta, detalle);
            if (estudioVinculado == null)
            {
                return;
            }

            var medicoInterprete = detalle.MedicoResponsableId
                ?? request.MedicoInterpreteId
                ?? request.MedicoId;
            var nombrePaciente = paciente.NombreCompleto ?? paciente.NombreCorto ?? "Paciente Desconocido";

            await EnviarOrdenImagenEstudioAsync(
                cuenta,
                paciente,
                estudioVinculado,
                nombrePaciente,
                medicoInterprete,
                cancellationToken);

            await ActualizarOrdenImagenAsync(
                cuenta,
                estudioVinculado,
                medicoInterprete,
                cancellationToken);
        }

        private static DetalleServicioCuenta? ResolverEstudioVinculado(
            CuentaServicios cuenta,
            DetalleServicioCuenta detalle)
        {
            if (detalle.DetallePadreId.HasValue)
            {
                return cuenta.Detalles.FirstOrDefault(d => d.Id == detalle.DetallePadreId.Value);
            }

            var estudio = cuenta.Detalles.LastOrDefault(d =>
                d.Id != detalle.Id
                && (d.TipoServicioId == TipoServicioConstants.RX
                    || d.TipoServicioId == TipoServicioConstants.Tomo)
                && !cuenta.Detalles.Any(h =>
                    h.Id != detalle.Id && h.DetallePadreId == d.Id));

            if (estudio != null)
            {
                detalle.AsignarDetallePadre(estudio.Id);
            }

            return estudio;
        }

        private async Task EnviarOrdenImagenEstudioAsync(
            CuentaServicios cuenta,
            PacienteAdmision paciente,
            DetalleServicioCuenta estudio,
            string nombrePaciente,
            Guid? medicoInterprete,
            CancellationToken cancellationToken)
        {
            if (estudio.TipoServicioId == TipoServicioConstants.RX)
            {
                await _externaService.EnviarOrdenRXAsync(
                    cuenta.Id,
                    paciente.Id,
                    estudio.Descripcion,
                    nombrePaciente,
                    cancellationToken,
                    true,
                    medicoInterprete,
                    estudio.Id);
                return;
            }

            await _externaService.EnviarOrdenTomoAsync(
                cuenta.Id,
                paciente.Id,
                estudio.Descripcion,
                nombrePaciente,
                cancellationToken,
                true,
                medicoInterprete,
                estudio.Id);
        }

        private async Task ActualizarOrdenImagenAsync(
            CuentaServicios cuenta,
            DetalleServicioCuenta estudio,
            Guid? medicoInterprete,
            CancellationToken cancellationToken)
        {
            if (_context.OrdenesImagenes == null)
            {
                return;
            }

            var ordenPendiente = await _context.OrdenesImagenes
                .Where(o => o.DetalleServicioId == estudio.Id)
                .OrderByDescending(o => o.FechaCreacion)
                .FirstOrDefaultAsync(cancellationToken);

            ordenPendiente ??= await _context.OrdenesImagenes
                .Where(o => o.CuentaId == cuenta.Id
                    && o.Estudio == estudio.Descripcion
                    && o.DetalleServicioId == null)
                .OrderByDescending(o => o.FechaCreacion)
                .FirstOrDefaultAsync(cancellationToken);

            if (ordenPendiente == null)
            {
                return;
            }

            ordenPendiente.DetalleServicioId ??= estudio.Id;
            ordenPendiente.RequiereInforme = true;
            if (medicoInterprete.HasValue)
            {
                ordenPendiente.MedicoInterpreteId = medicoInterprete;
            }
        }

        private async Task<Guid?> ResolverSedeDestinoAsync(
            CargarServicioACuentaCommand request,
            CuentaServicios cuenta,
            CancellationToken cancellationToken)
        {
            var targetSedeId = request.SedeId;
            if (!targetSedeId.HasValue && !string.IsNullOrEmpty(request.OrigenCarga))
            {
                targetSedeId = await ResolverSedePorOrigenAsync(request.OrigenCarga, cancellationToken);
            }

            if (targetSedeId.HasValue)
            {
                return targetSedeId;
            }

            var areaEfectivaId = request.AreaClinicaId ?? cuenta.AreaClinicaId;
            if (areaEfectivaId.HasValue)
            {
                return (await _context.AreasClinicas.FirstOrDefaultAsync(
                    a => a.Id == areaEfectivaId.Value,
                    cancellationToken))?.SedeId;
            }

            return SeedConstants.ResolveSedeInventario(
                cuenta.TipoIngresoNav?.Nombre ?? request.TipoIngreso,
                cuenta.SubAreaClinica);
        }

        private async Task<Guid?> ResolverSedePorOrigenAsync(
            string origenCarga,
            CancellationToken cancellationToken)
        {
            var zona = origenCarga;
            const string prefijoEnfermeria = "Enfermeria_";
            if (zona.StartsWith(prefijoEnfermeria, StringComparison.OrdinalIgnoreCase))
            {
                zona = zona.Substring(prefijoEnfermeria.Length);
            }

            var sede = zona.ToUpperInvariant() switch
            {
                "EMERGENCIA" => SeedConstants.SedeId_Emergencia,
                "HOSPITALIZACION" or "HOSPITALIZACIÓN" => SeedConstants.SedeId_Hospitalizacion,
                "UCI" => SeedConstants.SedeId_UCI,
                "CIRUGIA" or "CIRUGÍA" or "QUIROFANO" or "QUIRÓFANO" => SeedConstants.SedeId_Cirugia,
                _ => (Guid?)null
            };

            if (sede.HasValue || !EsOrigenEnfermeria(zona))
            {
                return sede;
            }

            var sedeEnfermeria = await _context.Sedes.FirstOrDefaultAsync(
                s => s.Codigo == "ENFERMERIA" || s.Nombre.Contains("Enfermer"),
                cancellationToken);

            return sedeEnfermeria?.Id ?? SeedConstants.SedeId_Hospitalizacion;
        }

        private static bool EsOrigenEnfermeria(string zona)
        {
            return zona.Equals("ENFERMERIA", StringComparison.OrdinalIgnoreCase)
                || zona.Equals("ENFERMERÍA", StringComparison.OrdinalIgnoreCase);
        }

        private async Task SincronizarCuentaPorCobrarAsync(
            CuentaServicios cuenta,
            CancellationToken cancellationToken)
        {
            if (_context.CuentasPorCobrar == null)
            {
                return;
            }

            var totalActual = cuenta.CalcularTotal();
            var cuentaPorCobrar = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == cuenta.Id, cancellationToken);

            if (cuentaPorCobrar != null)
            {
                ActualizarCuentaPorCobrarExistente(cuenta, cuentaPorCobrar, totalActual);
                return;
            }

            if (totalActual <= 0.005m)
            {
                return;
            }

            var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                _context,
                cuenta.ConvenioId,
                cancellationToken);
            _context.CuentasPorCobrar.Add(new CuentaPorCobrar(
                cuenta.Id,
                cuenta.PacienteId,
                totalActual,
                0m,
                convenioTasaFijaId));
        }

        private static void ActualizarCuentaPorCobrarExistente(
            CuentaServicios cuenta,
            CuentaPorCobrar cuentaPorCobrar,
            decimal totalActual)
        {
            if (cuenta.EstaAbierta && cuentaPorCobrar.Estado == EstadoConstants.Cobrada)
            {
                cuentaPorCobrar.SincronizarMontos(totalActual, cuentaPorCobrar.MontoPagadoBase);
                return;
            }

            cuentaPorCobrar.ActualizarMontoTotalAdministrativo(totalActual);
        }

        private async Task ValidarPrecioYClaveSupervisorAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            bool esConsulta,
            CancellationToken cancellationToken)
        {
            if (request.IsPrivilegedUser || baseService == null)
            {
                return;
            }

            var esLaboratorio = EstadoConstants.EsLaboratorio(request.TipoServicio)
                || baseService.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory;
            var precioBase = await ResolverPrecioBaseAsync(
                request,
                baseService,
                esLaboratorio,
                cancellationToken);
            var honorarioMedico = await ResolverHonorarioParaValidacionAsync(
                request,
                baseService,
                esConsulta,
                cancellationToken);
            var precioEsperado = precioBase + honorarioMedico;
            var precioEnviado = request.PrecioModificado ?? request.Precio;

            if (precioEnviado != precioEsperado && precioEnviado != precioBase)
            {
                _logger.LogInformation(
                    "[AUDIT] Precio modificado por {Usuario}. Esperado: {Orig}, Enviado: {New}",
                    _currentUserService.UserId,
                    precioEsperado,
                    request.Precio);
            }
        }

        private async Task<decimal> ResolverHonorarioParaValidacionAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico baseService,
            bool esConsulta,
            CancellationToken cancellationToken)
        {
            if (!request.MedicoId.HasValue)
            {
                return baseService.HonorarioBase;
            }

            if (esConsulta)
            {
                var medico = await _context.Medicos.AsNoTracking()
                    .FirstOrDefaultAsync(
                        m => m.Id == request.MedicoId.Value,
                        cancellationToken);
                return medico?.HonorarioBase ?? 0m;
            }

            var serviceGuid = Guid.TryParse(request.ServicioId, out var parsedGuid)
                ? parsedGuid
                : Guid.Empty;
            var honorarioPersonalizado = await _context.HonorariosMedicosServicios
                .FirstOrDefaultAsync(
                    h => h.ServicioId == serviceGuid && h.MedicoId == request.MedicoId.Value,
                    cancellationToken);

            return honorarioPersonalizado?.MontoHonorario ?? baseService.HonorarioBase;
        }

        private async Task AsignarMedicosYHonorariosAsync(
            CargarServicioACuentaCommand request,
            DetalleServicioCuenta detalle,
            string tipoServicioEfectivo,
            bool esConsulta,
            CancellationToken cancellationToken)
        {
            if (request.MedicosRoles != null && request.MedicosRoles.Any())
            {
                await AsignarMultiplesMedicosAsync(request, detalle, cancellationToken);
                return;
            }

            if (esConsulta && request.MedicoId.HasValue && request.MedicoId.Value != Guid.Empty)
            {
                detalle.AsignarMedicoResponsable(request.MedicoId.Value, detalle.Honorario);
                return;
            }

            if (detalle.Honorario > 0 && !esConsulta)
            {
                await AsignarMedicoIndividualAsync(
                    request,
                    detalle,
                    tipoServicioEfectivo,
                    cancellationToken);
            }
        }

        private async Task AsignarMultiplesMedicosAsync(
            CargarServicioACuentaCommand request,
            DetalleServicioCuenta detalle,
            CancellationToken cancellationToken)
        {
            decimal totalHonorarios = 0m;

            foreach (var medicoRol in request.MedicosRoles!)
            {
                detalle.AgregarMedicoResponsable(
                    medicoRol.MedicoId,
                    medicoRol.Rol,
                    medicoRol.MontoHonorario);
                totalHonorarios += medicoRol.MontoHonorario;

                var medicoNombre = (await _context.Medicos.FindAsync(
                    new object[] { medicoRol.MedicoId },
                    cancellationToken))?.Nombre;

                _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                    detalle.Id,
                    request.Descripcion,
                    HonorarioConstants.AccionAsignacionManual,
                    new MedicoCambioAuditInfo(null, null, medicoRol.MedicoId, medicoNombre),
                    _currentUserService.UserId,
                    $"Asignado rol {medicoRol.Rol} en cirugía compleja"));
            }

            detalle.ModificarPreciosAdministrativos(detalle.Precio, totalHonorarios);
            _logger.LogInformation(
                "Asignados múltiples médicos para cirugía compleja en detalle {DetalleId}. Total Honorarios: {Total}",
                detalle.Id,
                totalHonorarios);
        }

        private async Task AsignarMedicoIndividualAsync(
            CargarServicioACuentaCommand request,
            DetalleServicioCuenta detalle,
            string tipoServicioEfectivo,
            CancellationToken cancellationToken)
        {
            var serviceId = Guid.TryParse(request.ServicioId, out var parsedServiceId)
                ? parsedServiceId
                : (Guid?)null;
            var categoria = await _mapperService.MapToCategoryAsync(tipoServicioEfectivo, serviceId);
            var medicoId = await ResolverMedicoAsignadoAsync(
                request.MedicoId,
                categoria,
                cancellationToken);

            if (!medicoId.HasValue || medicoId.Value == Guid.Empty || !serviceId.HasValue)
            {
                return;
            }

            var honorario = await ResolverHonorarioAsignadoAsync(
                serviceId.Value,
                medicoId.Value,
                detalle.Honorario,
                cancellationToken);

            detalle.AsignarMedicoResponsable(medicoId.Value, honorario);
            detalle.AgregarMedicoResponsable(
                medicoId.Value,
                HonorarioConstants.RolMedicoResponsable,
                honorario);

            var medicoNombre = (await _context.Medicos.FindAsync(
                new object[] { medicoId.Value },
                cancellationToken))?.Nombre;
            var accion = ResolverAccionAsignacion(request.MedicoId, categoria);
            var comentario = accion == HonorarioConstants.AccionAsignacionDefault
                ? "Auto-asignado por configuración"
                : "Asignado durante carga directa";

            _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                detalle.Id,
                request.Descripcion,
                accion,
                new MedicoCambioAuditInfo(null, null, medicoId.Value, medicoNombre),
                request.UsuarioOperadorId,
                comentario));

            _logger.LogInformation(
                "Asignado médico responsable {MedicoId} ({Accion}) para detalle {DetalleId}. Honorario: {Honorario}",
                medicoId.Value,
                accion,
                detalle.Id,
                honorario);
        }

        private async Task<Guid?> ResolverMedicoAsignadoAsync(
            Guid? medicoSolicitadoId,
            string? categoria,
            CancellationToken cancellationToken)
        {
            if (medicoSolicitadoId.HasValue && medicoSolicitadoId.Value != Guid.Empty)
            {
                return medicoSolicitadoId;
            }

            if (categoria == HonorarioConstants.CategoriaOtros)
            {
                return null;
            }

            var configuracion = await _context.HonorariosConfig
                .FirstOrDefaultAsync(
                    h => h.CategoriaServicio == categoria,
                    cancellationToken);

            return configuracion?.MedicoDefaultId;
        }

        private async Task<decimal> ResolverHonorarioAsignadoAsync(
            Guid servicioId,
            Guid medicoId,
            decimal honorarioPredeterminado,
            CancellationToken cancellationToken)
        {
            var honorarioPersonalizado = await _context.HonorariosMedicosServicios
                .FirstOrDefaultAsync(
                    h => h.ServicioId == servicioId && h.MedicoId == medicoId,
                    cancellationToken);

            return honorarioPersonalizado?.MontoHonorario ?? honorarioPredeterminado;
        }

        private static string ResolverAccionAsignacion(
            Guid? medicoSolicitadoId,
            string? categoria)
        {
            return (!medicoSolicitadoId.HasValue || medicoSolicitadoId.Value == Guid.Empty)
                && categoria != HonorarioConstants.CategoriaOtros
                    ? HonorarioConstants.AccionAsignacionDefault
                    : HonorarioConstants.AccionAsignacionManual;
        }

        private async Task<CuentaServicios> GetOrCreateCuentaAsync(
            Guid pacienteId,
            CargarServicioACuentaCommand request,
            CancellationToken cancellationToken)
        {
            CuentaServicios? cuenta = null;
            if (request.CuentaId.HasValue && request.CuentaId.Value != Guid.Empty)
            {
                cuenta = await _repository.ObtenerCuentaPorIdAsync(
                    request.CuentaId.Value,
                    cancellationToken);
            }

            cuenta ??= await _repository.ObtenerCuentaAbiertaPorPacienteAsync(
                pacienteId,
                cancellationToken);

            if (cuenta != null)
            {
                return cuenta;
            }

            cuenta = new CuentaServicios(
                pacienteId,
                request.TipoIngreso,
                request.ConvenioId,
                request.AreaClinicaId,
                null,
                request.MedicoId,
                _currentUserService.UserId);
            await _repository.AgregarCuentaAsync(cuenta, cancellationToken);
            return cuenta;
        }

        private async Task ProcesarCitaMedicaAsync(
            CargarServicioACuentaCommand request,
            Guid pacienteId,
            Guid cuentaId,
            CancellationToken cancellationToken)
        {
            if (!request.MedicoId.HasValue || !request.HoraCita.HasValue)
            {
                throw new InvalidOperationException(
                    "Los servicios de consulta requieren Médico y Hora de Cita.");
            }

            var horaNormalizada = new DateTime(
                request.HoraCita.Value.Year,
                request.HoraCita.Value.Month,
                request.HoraCita.Value.Day,
                request.HoraCita.Value.Hour,
                request.HoraCita.Value.Minute,
                0,
                DateTimeKind.Unspecified);

            while (await _repository.ExisteCitaSimultaneaAsync(
                request.MedicoId.Value,
                horaNormalizada,
                cancellationToken))
            {
                horaNormalizada = horaNormalizada.AddMinutes(1);
            }

            var safeAreaId = await ResolverAreaCitaAsync(
                request.AreaClinicaId,
                cancellationToken);
            var cita = new CitaMedica(
                request.MedicoId.Value,
                pacienteId,
                cuentaId,
                horaNormalizada,
                null,
                safeAreaId);
            await _repository.AgregarCitaMedicaAsync(cita, cancellationToken);
        }

        private async Task<Guid?> ResolverAreaCitaAsync(
            Guid? areaClinicaId,
            CancellationToken cancellationToken)
        {
            if (!areaClinicaId.HasValue || areaClinicaId.Value == Guid.Empty)
            {
                return null;
            }

            if (await _context.AreasClinicas.AnyAsync(
                a => a.Id == areaClinicaId.Value,
                cancellationToken))
            {
                return areaClinicaId.Value;
            }

            var areaSede = await _context.AreasClinicas.FirstOrDefaultAsync(
                a => a.SedeId == areaClinicaId.Value,
                cancellationToken);
            return areaSede?.Id;
        }

        private async Task NotificarSistemasExternosAsync(
            CargarServicioACuentaCommand request,
            CancellationToken cancellationToken)
        {
            // Las órdenes de imágenes se disparan al cerrar la cuenta para evitar órdenes huérfanas.
            // Se mantiene la notificación legacy para trazabilidad financiera.
            await _externaService.EnviarOrdenLegacyAsync(
                request.Precio * request.Cantidad,
                0,
                cancellationToken);
        }

        private sealed record ClasificacionServicioCarga(
            bool EsConsulta,
            bool EsLaboratorio,
            bool EsRadiologia,
            decimal Cantidad,
            string? LegacyMappingId);

        private sealed record PreciosServicioCarga(decimal Precio, decimal Honorario);
    }
    
    internal class NullMediator : IMediator
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => Task.FromResult<TResponse>(default!);
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => Task.FromResult<object?>(null);
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => Task.CompletedTask;
        public async global::System.Collections.Generic.IAsyncEnumerable<TResponse> CreateStream<TResponse>(
          IStreamRequest<TResponse> request,
          [global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await global::System.Threading.Tasks.Task.CompletedTask;
            yield break;
        }

        public async global::System.Collections.Generic.IAsyncEnumerable<object?> CreateStream(
            object request,
            [global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await global::System.Threading.Tasks.Task.CompletedTask;
            yield break;
        }
    }
}
