
using MediatR;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Policies;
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
        private readonly IServerTimeProvider? _serverTimeProvider;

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
     IMediator? mediator = null,
     IServerTimeProvider? serverTimeProvider = null)
        {
            _repository = repository;
            _externaService = externaService;
            _context = context;
            _mapperService = mapperService;
            _inventoryService = inventoryService;
            _logger = logger;
            _currentUserService = currentUserService;
            _areaClinicaValidationService = areaClinicaValidationService ?? throw new ArgumentNullException(nameof(areaClinicaValidationService));
            _serverTimeProvider = serverTimeProvider;

            if (strategyFactory != null)
            {
                _strategyFactory = strategyFactory;
            }
            else
            {
                var med = mediator ?? new NullMediator();
                var list = new global::System.Collections.Generic.List<Common.Strategies.IServiceLoadingStrategy>
        {
            new Common.Strategies.ConsultationLoadingStrategy(repository, context, med, _serverTimeProvider),
            new Common.Strategies.LegacyLabLoadingStrategy(legacyRepository, context, new Microsoft.Extensions.Logging.Abstractions.NullLogger<Common.Strategies.LegacyLabLoadingStrategy>(), med),
            new Common.Strategies.ImagingLoadingStrategy(externaService, context, med, _currentUserService),
            new Common.Strategies.InventoryLoadingStrategy(),   
            new Common.Strategies.OperatingRoomLoadingStrategy(),
            new Common.Strategies.FallbackLoadingStrategy()
        };
                _strategyFactory = new Common.Strategies.ServiceLoadingStrategyFactory(list);
            }
        }

        public async Task<CargarServicioResult> Handle(CargarServicioACuentaCommand request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("Iniciando CargarServicioACuenta para Paciente {PacienteId}, Servicio {ServicioId}", request.PacienteId, request.ServicioId);

            // 1. Obtención Directa del Paciente (V11.1 Identity Alignment)
            var paciente = await _context.PacientesAdmision.FirstOrDefaultAsync(
                p => p.Id == request.PacienteId, cancellationToken);

            if (paciente == null)
            {
                throw new InvalidOperationException($"No se encontró un paciente con el ID: {request.PacienteId}. Asegúrese de registrarlo primero.");
            }

            // 2. Validación de Seguridad de Precios (Fase 1 - Matrix)
            ServicioClinico? baseService = null;
            if (Guid.TryParse(request.ServicioId, out var svcId))
            {
                baseService = await _context.ServiciosClinicos.FirstOrDefaultAsync(s => s.Id == svcId, cancellationToken);
            }

            var tipoServicioEfectivo = ResolveTipoServicioEfectivo(baseService, request.TipoServicio);
            // Algunos tests legacy usan un DbContext parcial; en producción el DbSet siempre está registrado.
            var recetasBom = _context.ServiciosInsumoRecetas;
            var cantidadRecetasBom = baseService == null || recetasBom == null
                ? 0
                : await recetasBom.CountAsync(
                    receta => receta.ServicioClinicoId == baseService.Id,
                    cancellationToken);

            // Reparar también la marca histórica: cualquier BOM implica consumo de inventario.
            if (cantidadRecetasBom > 0)
            {
                baseService!.RequiereInventario = true;
                tipoServicioEfectivo = ResolveTipoServicioEfectivo(baseService, request.TipoServicio);
            }

            bool esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                baseService?.Category ?? ServiceCategoryConstants.Other,
                baseService?.TipoServicio ?? tipoServicioEfectivo,
                baseService?.TipoServicioId ?? 0,
                ServiceClassificationPolicy.EsComboBom(cantidadRecetasBom),
                baseService?.RequiereInventario ?? false);

            await ValidarPrecioYClaveSupervisorAsync(request, baseService, esConsulta, cancellationToken);

            // 3. Asegurar cuenta activa usando el GUID local
            var cuenta = await GetOrCreateCuentaAsync(paciente.Id, request, cancellationToken);

            // 3.1. Validar que el AreaClinicaId existe en la base de datos si se proporciona
            if (request.AreaClinicaId.HasValue)
            {
                await _areaClinicaValidationService.ValidateAreaClinicaExistsOrThrowAsync(request.AreaClinicaId, cancellationToken);
            }

            // Senior Enrichment: Capturar LegacyMappingId del catálogo (V12.2)
            string? legacyId = null;
            bool esLab = baseService?.TipoServicioId == TipoServicioConstants.Laboratorio
                         || baseService?.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory
                         || EstadoConstants.EsLaboratorio(tipoServicioEfectivo);
            bool esRx = baseService?.TipoServicioId is TipoServicioConstants.RX or TipoServicioConstants.Tomo
                        || baseService?.Category is SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Radiology or SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Tomography
                        || tipoServicioEfectivo == EstadoConstants.RX
                        || tipoServicioEfectivo == EstadoConstants.TOMO;

            // Regla Polimórfica de Cantidad: Consulta, Laboratorio y RX son unidades unitarias estrictas (1)
            decimal finalCantidad = (esConsulta || esLab || esRx) ? 1m : Math.Max(0.01m, request.Cantidad);

            bool esUnidadEntera = false;
            if (baseService != null)
            {
                esUnidadEntera = !baseService.PermiteFraccionamiento || UnidadMedidaConstants.EsUnidadEntera(baseService.UnidadMedida);
            }
            else if (Guid.TryParse(request.ServicioId, out var parsedGuid))
            {
                var insumoDirecto = await _context.Insumos.AsNoTracking().FirstOrDefaultAsync(i => i.Id == parsedGuid, cancellationToken);
                if (insumoDirecto != null)
                {
                    esUnidadEntera = !insumoDirecto.PermiteFraccionamiento || insumoDirecto.UnidadMedidaId == UnidadMedidaConstants.UnidadId;
                }
            }

            if (esUnidadEntera && !esConsulta && !esLab && !esRx)
            {
                if (request.Cantidad % 1m != 0)
                {
                    throw new InvalidOperationException($"El ítem '{request.Descripcion}' se dispensa por unidad entera y no permite cantidades decimales ({request.Cantidad}). Ingrese un número entero.");
                }
                finalCantidad = Math.Max(1m, Math.Round(finalCantidad));
            }

            if (esLab)
            {
                // Para Laboratorio, el ServicioId ES el ID de Perfil (Mapeo Legado)
                legacyId = request.ServicioId;
                if (string.IsNullOrEmpty(legacyId)) throw new InvalidOperationException("Se requiere un ID de perfil para servicios de Laboratorio.");
            }
            else if (baseService != null)
            {
                // Para servicios nativos, buscamos en el catálogo el mapeo si existe
                legacyId = baseService.LegacyMappingId;
            }

            decimal finalPrecio = request.PrecioModificado ?? request.Precio;
            decimal finalHonorario = request.HonorarioModificado ?? request.Honorario;

            if (!request.PrecioModificado.HasValue && !request.HonorarioModificado.HasValue)
            {
                decimal basePrice = baseService?.PrecioBase ?? 0;
                if (request.ConvenioId.HasValue)
                {
                    if (esLab)
                    {
                        if (int.TryParse(request.ServicioId, out int perfilId))
                        {
                            var exc = await _context.ConvenioPerfilPrecios
                                .FirstOrDefaultAsync(x => x.SeguroConvenioId == request.ConvenioId.Value && x.PerfilId == perfilId, cancellationToken);
                            if (exc != null && exc.PrecioUSD > 0)
                            {
                                basePrice = exc.PrecioUSD;
                            }
                        }
                    }
                    else if (baseService != null)
                    {
                        var priceConv = await _context.PreciosServicioConvenio
                             .FirstOrDefaultAsync(p => p.SeguroConvenioId == request.ConvenioId.Value && p.ServicioClinicoId == baseService.Id, cancellationToken);
                        if (priceConv != null)
                        {
                            basePrice = priceConv.PrecioDiferencial;
                        }
                    }
                }

                bool esEstudioImagenBase = esRx && !(baseService != null && (baseService.EsServicioInforme
                    || baseService.TipoServicioId == TipoServicioConstants.Informe
                    || string.Equals(baseService.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(baseService.Codigo, "S006", StringComparison.OrdinalIgnoreCase)));

                decimal doctorHonorary = 0;
                if (baseService != null && !esEstudioImagenBase)
                {
                    if (esConsulta)
                    {
                        if (request.MedicoId.HasValue)
                        {
                            var medico = await _context.Medicos.FirstOrDefaultAsync(m => m.Id == request.MedicoId.Value, cancellationToken);
                            if (medico != null)
                            {
                                doctorHonorary = medico.HonorarioBase;
                            }
                        }
                        else
                        {
                            doctorHonorary = baseService.HonorarioBase;
                        }
                    }
                    else
                    {
                        if (request.MedicoId.HasValue)
                        {
                            var serviceGuid = Guid.TryParse(request.ServicioId, out var parsedGuid) ? parsedGuid : Guid.Empty;
                            var customHonorarium = await _context.HonorariosMedicosServicios
                                 .FirstOrDefaultAsync(h => h.ServicioId == serviceGuid && h.MedicoId == request.MedicoId.Value, cancellationToken);
                            doctorHonorary = customHonorarium?.MontoHonorario ?? baseService.HonorarioBase;
                        }
                        else
                        {
                            doctorHonorary = baseService.HonorarioBase;
                        }
                    }
                }

                if (baseService != null || esLab)
                {
                    if (esEstudioImagenBase && doctorHonorary <= 0 && baseService != null)
                    {
                        doctorHonorary = baseService.HonorarioBase;
                    }

                    if (request.Precio == basePrice && (request.Honorario == 0 || (baseService != null && request.Honorario == baseService.HonorarioBase)))
                    {
                        finalPrecio = basePrice + doctorHonorary;
                    }

                    if (request.Honorario == 0)
                    {
                        finalHonorario = doctorHonorary;
                    }
                    else if (request.Honorario == doctorHonorary + basePrice)
                    {
                        finalHonorario = doctorHonorary;
                    }
                    else
                    {
                        finalHonorario = request.Honorario;
                    }
                }
            }

            Guid? effectiveAreaClinicaId = null;
            if (request.AreaClinicaId.HasValue && request.AreaClinicaId.Value != Guid.Empty)
            {
                var existsInAreas = await _context.AreasClinicas.AsNoTracking().AnyAsync(a => a.Id == request.AreaClinicaId.Value, cancellationToken);
                if (existsInAreas)
                {
                    effectiveAreaClinicaId = request.AreaClinicaId.Value;
                }
                else
                {
                    var areaDeSede = await _context.AreasClinicas.AsNoTracking().FirstOrDefaultAsync(a => a.SedeId == request.AreaClinicaId.Value, cancellationToken);
                    if (areaDeSede != null)
                    {
                        effectiveAreaClinicaId = areaDeSede.Id;
                    }
                    else if (cuenta.AreaClinicaId.HasValue && await _context.AreasClinicas.AsNoTracking().AnyAsync(a => a.Id == cuenta.AreaClinicaId.Value, cancellationToken))
                    {
                        effectiveAreaClinicaId = cuenta.AreaClinicaId;
                    }
                    else
                    {
                        effectiveAreaClinicaId = null;
                    }
                }
            }
            else if (cuenta.AreaClinicaId.HasValue && await _context.AreasClinicas.AsNoTracking().AnyAsync(a => a.Id == cuenta.AreaClinicaId.Value, cancellationToken))
            {
                effectiveAreaClinicaId = cuenta.AreaClinicaId;
            }

            Guid servicioGuid = Guid.Empty;
            if (!esLab && Guid.TryParse(request.ServicioId, out var parsedServicioGuid))
            {
                servicioGuid = parsedServicioGuid;
            }

            bool esInforme = string.Equals(tipoServicioEfectivo, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                             || (baseService != null && (baseService.EsServicioInforme
                                 || baseService.TipoServicioId == TipoServicioConstants.Informe
                                 || string.Equals(baseService.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(baseService.Codigo, "S006", StringComparison.OrdinalIgnoreCase)));

            int? resolvedTipoServicioId = esInforme
                ? TipoServicioConstants.Informe
                : (baseService?.TipoServicioId > 0
                    && (baseService.TipoServicioId != TipoServicioConstants.Medico || esConsulta)
                    ? baseService.TipoServicioId
                    : null);

            var detalle = cuenta.AgregarServicio(
                servicioGuid, 
                request.Descripcion, 
                new ServicioItemPrecios(finalPrecio, finalHonorario, finalCantidad),
                new DetalleServicioConfig(
                    TipoServicioId: resolvedTipoServicioId,
                    AreaClinicaId: effectiveAreaClinicaId,
                    DetallePadreId: request.DetallePadreId,
                    UsuarioCargaId: _currentUserService.UserId,
                    LegacyMappingId: legacyId,
                    TipoServicioTexto: esInforme ? TipoServicioConstants.InformeString : tipoServicioEfectivo,
                    MostrarEnCompromiso: baseService?.MostrarEnCompromiso ?? false
                ));

            if (_context.DetallesServicioCuenta != null)
            {
                _context.DetallesServicioCuenta.Add(detalle);
            }

            // Auto-asignación de Médico Responsable y honorarios
            await AsignarMedicosYHonorariosAsync(request, detalle, tipoServicioEfectivo, esConsulta, cancellationToken);

            // 5. Notificaciones e Integraciones Externas
            await NotificarSistemasExternosAsync(request, cancellationToken);

            // Invocar la estrategia correspondiente mediante la Factory (GoF Pattern)
            var strategy = _strategyFactory.GetStrategy(tipoServicioEfectivo, baseService);
            await strategy.ExecuteAsync(request, cuenta, paciente, detalle, baseService, cancellationToken);

            // Si se acaba de cargar el Informe Médico Especializado (con DetallePadreId explícito o al último estudio RX/TOMO sin informe),
            // enlazar 1-a-1 y actualizar exactamente esa OrdenImagen en la estación de RX / Tomografía.
            if (esInforme)
            {
                DetalleServicioCuenta? estudioVinculado = null;
                if (detalle.DetallePadreId.HasValue)
                {
                    estudioVinculado = cuenta.Detalles.FirstOrDefault(d => d.Id == detalle.DetallePadreId.Value);
                }
                else
                {
                    estudioVinculado = cuenta.Detalles.LastOrDefault(d =>
                        d.Id != detalle.Id
                        && (d.TipoServicioId == TipoServicioConstants.RX || d.TipoServicioId == TipoServicioConstants.Tomo)
                        && !cuenta.Detalles.Any(h => h.Id != detalle.Id && h.DetallePadreId == d.Id));

                    if (estudioVinculado != null)
                    {
                        detalle.AsignarDetallePadre(estudioVinculado.Id);
                    }
                }

                if (estudioVinculado != null)
                {
                    var medicoInterprete = detalle.MedicoResponsableId ?? request.MedicoInterpreteId ?? request.MedicoId;
                    string nombrePaciente = paciente.NombreCompleto ?? paciente.NombreCorto ?? "Paciente Desconocido";

                    if (estudioVinculado.TipoServicioId == TipoServicioConstants.RX)
                    {
                        await _externaService.EnviarOrdenRXAsync(
                            cuenta.Id,
                            paciente.Id,
                            estudioVinculado.Descripcion,
                            nombrePaciente,
                            cancellationToken,
                            true,
                            medicoInterprete,
                            estudioVinculado.Id);
                    }
                    else
                    {
                        await _externaService.EnviarOrdenTomoAsync(
                            cuenta.Id,
                            paciente.Id,
                            estudioVinculado.Descripcion,
                            nombrePaciente,
                            cancellationToken,
                            true,
                            medicoInterprete,
                            estudioVinculado.Id);
                    }

                    if (_context.OrdenesImagenes != null)
                    {
                        var ordenPendiente = await _context.OrdenesImagenes
                            .Where(o => o.DetalleServicioId == estudioVinculado.Id)
                            .OrderByDescending(o => o.FechaCreacion)
                            .FirstOrDefaultAsync(cancellationToken);

                        ordenPendiente ??= await _context.OrdenesImagenes
                            .Where(o => o.CuentaId == cuenta.Id
                                     && o.Estudio == estudioVinculado.Descripcion
                                     && o.DetalleServicioId == null)
                            .OrderByDescending(o => o.FechaCreacion)
                            .FirstOrDefaultAsync(cancellationToken);

                        if (ordenPendiente != null)
                        {
                            ordenPendiente.DetalleServicioId ??= estudioVinculado.Id;
                            ordenPendiente.RequiereInforme = true;
                            if (medicoInterprete.HasValue)
                            {
                                ordenPendiente.MedicoInterpreteId = medicoInterprete;
                            }
                        }
                    }
                }
            }

            // Deducir stock del almacén de la zona de origen para cualquier servicio cargado (BOM/Receta)
            Guid? targetSedeId = request.SedeId;
            if (!targetSedeId.HasValue && !string.IsNullOrEmpty(request.OrigenCarga))
            {
                string zonaLimpia = request.OrigenCarga;
                if (zonaLimpia.StartsWith("Enfermeria_", StringComparison.OrdinalIgnoreCase))
                {
                    zonaLimpia = zonaLimpia.Substring("Enfermeria_".Length);
                }

                targetSedeId = zonaLimpia.ToUpperInvariant() switch
                {
                    "EMERGENCIA" => SeedConstants.SedeId_Emergencia,
                    "HOSPITALIZACION" or "HOSPITALIZACIÓN" => SeedConstants.SedeId_Hospitalizacion,
                    "UCI" => SeedConstants.SedeId_UCI,
                    "CIRUGIA" or "CIRUGÍA" or "QUIROFANO" or "QUIRÓFANO" => SeedConstants.SedeId_Cirugia,
                    _ => null
                };

                if (targetSedeId == null && (zonaLimpia.Equals("ENFERMERIA", StringComparison.OrdinalIgnoreCase) || zonaLimpia.Equals("ENFERMERÍA", StringComparison.OrdinalIgnoreCase)))
                {
                    var sedeEnf = await _context.Sedes.FirstOrDefaultAsync(s => s.Codigo == "ENFERMERIA" || s.Nombre.Contains("Enfermer"), cancellationToken);
                    targetSedeId = sedeEnf?.Id ?? SeedConstants.SedeId_Hospitalizacion;
                }
            }

            if (targetSedeId == null)
            {
                var effectiveAreaId = request.AreaClinicaId ?? cuenta.AreaClinicaId;
                targetSedeId = effectiveAreaId.HasValue
                    ? (await _context.AreasClinicas.FirstOrDefaultAsync(a => a.Id == effectiveAreaId.Value, cancellationToken))?.SedeId
                    : SeedConstants.ResolveSedeInventario(cuenta.TipoIngresoNav?.Nombre ?? request.TipoIngreso, cuenta.SubAreaClinica);
            }

            var deductContext = new DeductServiceContext(
                detalle.Id,
                detalle.ServicioId,
                baseService?.Codigo ?? string.Empty,
                detalle.Descripcion,
                detalle.Cantidad,
                cuenta.Id,
                targetSedeId,
                _currentUserService.UserId
            );

            // Sincronización reactiva con CuentasPorCobrar (Upsert idempotente si total > 0.005 USD)
            if (_context?.CuentasPorCobrar != null)
            {
                var totalActual = cuenta.CalcularTotal();
                var arExistente = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuenta.Id, cancellationToken);
                if (arExistente != null)
                {
                    if (cuenta.EstaAbierta && arExistente.Estado == EstadoConstants.Cobrada)
                    {
                        arExistente.SincronizarMontos(totalActual, arExistente.MontoPagadoBase);
                    }
                    else
                    {
                        arExistente.ActualizarMontoTotalAdministrativo(totalActual);
                    }
                }
                else if (totalActual > 0.005m)
                {
                    var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(_context, cuenta.ConvenioId, cancellationToken);
                    var nuevaAr = new CuentaPorCobrar(cuenta.Id, cuenta.PacienteId, totalActual, 0m, convenioTasaFijaId);
                    _context.CuentasPorCobrar.Add(nuevaAr);
                }
            }

            await _inventoryService.DeductInventoryForServiceDetailAsync(deductContext, cancellationToken);

            await _repository.GuardarCambiosAsync(cancellationToken);

            _logger.LogInformation("Servicio cargado exitosamente en cuenta {CuentaId}. Detalle: {DetalleId}", cuenta.Id, detalle.Id);

            return new CargarServicioResult(cuenta.Id, detalle.Id);
        }

        private static string ResolveTipoServicioEfectivo(ServicioClinico? servicio, string tipoSolicitado)
        {
            if (servicio != null && (servicio.EsServicioInforme
                || servicio.TipoServicioId == TipoServicioConstants.Informe
                || string.Equals(servicio.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                || string.Equals(servicio.Codigo, "S006", StringComparison.OrdinalIgnoreCase)))
            {
                return TipoServicioConstants.InformeString;
            }

            if (servicio == null || servicio.TipoServicioId <= 0)
            {
                return tipoSolicitado;
            }

            return servicio.TipoServicioId switch
            {
                TipoServicioConstants.Medico => ServiceClassificationPolicy.EsConsultaMedica(
                    servicio.Category,
                    servicio.TipoServicio,
                    servicio.TipoServicioId,
                    tieneRecetaBom: false,
                    requiereInventario: servicio.RequiereInventario)
                        ? EstadoConstants.Medico
                        : servicio.TipoServicio,
                TipoServicioConstants.Laboratorio => EstadoConstants.Laboratorio,
                TipoServicioConstants.RX => EstadoConstants.RX,
                TipoServicioConstants.Tomo => EstadoConstants.TOMO,
                TipoServicioConstants.Insumo => TipoServicioConstants.TipoInsumoMedicamento,
                TipoServicioConstants.Informe => TipoServicioConstants.InformeString,
                _ => servicio.TipoServicio
            };
        }

        private async Task ValidarPrecioYClaveSupervisorAsync(
            CargarServicioACuentaCommand request,
            ServicioClinico? baseService,
            bool esConsulta,
            CancellationToken cancellationToken)
        {
            if (request.IsPrivilegedUser || baseService == null) return;

            bool esLab = EstadoConstants.EsLaboratorio(request.TipoServicio) || (baseService != null && baseService.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory);

            decimal basePrice = baseService.PrecioBase;
            if (request.ConvenioId.HasValue)
            {
                if (esLab)
                {
                    if (int.TryParse(request.ServicioId, out int perfilId))
                    {
                        var exc = await _context.ConvenioPerfilPrecios
                            .FirstOrDefaultAsync(x => x.SeguroConvenioId == request.ConvenioId.Value && x.PerfilId == perfilId, cancellationToken);
                        if (exc != null && exc.PrecioUSD > 0)
                        {
                            basePrice = exc.PrecioUSD;
                        }
                    }
                }
                else
                {
                    var priceConv = await _context.PreciosServicioConvenio
                        .FirstOrDefaultAsync(p => p.SeguroConvenioId == request.ConvenioId.Value && p.ServicioClinicoId == baseService.Id, cancellationToken);
                    if (priceConv != null)
                    {
                        basePrice = priceConv.PrecioDiferencial;
                    }
                }
            }

            decimal expectedPrecio;
            decimal doctorHonorary = 0;
            if (esConsulta)
            {
                if (request.MedicoId.HasValue)
                {
                    var medico = await _context.Medicos.AsNoTracking().FirstOrDefaultAsync(m => m.Id == request.MedicoId.Value, cancellationToken);
                    if (medico != null)
                    {
                        doctorHonorary = medico.HonorarioBase;
                    }
                }
                else
                {
                    doctorHonorary = baseService.HonorarioBase;
                }
                expectedPrecio = basePrice + doctorHonorary;
            }
            else
            {
                if (request.MedicoId.HasValue)
                {
                    var serviceGuid = Guid.TryParse(request.ServicioId, out var parsedGuid) ? parsedGuid : Guid.Empty;
                    var customHonorarium = await _context.HonorariosMedicosServicios
                        .FirstOrDefaultAsync(h => h.ServicioId == serviceGuid && h.MedicoId == request.MedicoId.Value, cancellationToken);
                    doctorHonorary = customHonorarium?.MontoHonorario ?? baseService.HonorarioBase;
                }
                else
                {
                    doctorHonorary = baseService.HonorarioBase;
                }
                expectedPrecio = basePrice + doctorHonorary;
            }

            decimal checkPrecio = request.PrecioModificado ?? request.Precio;
            if (checkPrecio != expectedPrecio && checkPrecio != basePrice)
            {
                _logger.LogInformation("[AUDIT] Precio modificado por {Usuario}. Esperado: {Orig}, Enviado: {New}", 
                    _currentUserService.UserId, expectedPrecio, request.Precio);
            }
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
                decimal totalHonorarios = 0;
                foreach (var mr in request.MedicosRoles)
                {
                    detalle.AgregarMedicoResponsable(mr.MedicoId, mr.Rol, mr.MontoHonorario);
                    totalHonorarios += mr.MontoHonorario;

                    var medicoNombre = (await _context.Medicos.FindAsync(new object[] { mr.MedicoId }, cancellationToken))?.Nombre;
                    _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                        detalle.Id, request.Descripcion, HonorarioConstants.AccionAsignacionManual,
                        new MedicoCambioAuditInfo(null, null, mr.MedicoId, medicoNombre),
                        _currentUserService.UserId, $"Asignado rol {mr.Rol} en cirugía compleja"));
                }
                
                // Actualizar el honorario acumulado del detalle del servicio
                detalle.ModificarPreciosAdministrativos(detalle.Precio, totalHonorarios);
                _logger.LogInformation("Asignados múltiples médicos para cirugía compleja en detalle {DetalleId}. Total Honorarios: {Total}", detalle.Id, totalHonorarios);
            }
            else if (esConsulta && request.MedicoId.HasValue && request.MedicoId.Value != Guid.Empty)
            {
                detalle.AsignarMedicoResponsable(request.MedicoId.Value, detalle.Honorario);
            }
            else if (detalle.Honorario > 0 && !esConsulta)
            {
                Guid? serviceId = Guid.TryParse(request.ServicioId, out var sid) ? sid : null;
                string? categoriaMapeada = await _mapperService.MapToCategoryAsync(tipoServicioEfectivo, serviceId);
                Guid? finalMedicoId = request.MedicoId;
                string sourceAccion = HonorarioConstants.AccionAsignacionManual;

                if ((!finalMedicoId.HasValue || finalMedicoId.Value == Guid.Empty) && categoriaMapeada != HonorarioConstants.CategoriaOtros)
                {
                    var config = await _context.HonorariosConfig
                        .FirstOrDefaultAsync(h => h.CategoriaServicio == categoriaMapeada, cancellationToken);
                    if (config?.MedicoDefaultId != null)
                    {
                        finalMedicoId = config.MedicoDefaultId;
                        sourceAccion = HonorarioConstants.AccionAsignacionDefault;
                    }
                }

                if (finalMedicoId.HasValue && finalMedicoId.Value != Guid.Empty && serviceId.HasValue)
                {
                    // Buscar si este médico tiene un honorario específico para este servicio
                    var customHonorarium = await _context.HonorariosMedicosServicios
                        .FirstOrDefaultAsync(h => h.ServicioId == serviceId.Value && h.MedicoId == finalMedicoId.Value, cancellationToken);

                    decimal honorarioAsignado = customHonorarium?.MontoHonorario ?? detalle.Honorario;

                    detalle.AsignarMedicoResponsable(finalMedicoId.Value, honorarioAsignado);
                    
                    // También agregarlo a la lista de múltiples médicos con rol default para consistencia
                    detalle.AgregarMedicoResponsable(finalMedicoId.Value, HonorarioConstants.RolMedicoResponsable, honorarioAsignado);

                    var medicoNombre = (await _context.Medicos.FindAsync(new object[] { finalMedicoId.Value }, cancellationToken))?.Nombre;
                    _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                        detalle.Id, request.Descripcion, sourceAccion,
                        new MedicoCambioAuditInfo(null, null, finalMedicoId.Value, medicoNombre),
                        request.UsuarioOperadorId, sourceAccion == HonorarioConstants.AccionAsignacionDefault ? "Auto-asignado por configuración" : "Asignado durante carga directa"));
                    
                    _logger.LogInformation("Asignado médico responsable {MedicoId} ({Accion}) para detalle {DetalleId}. Honorario: {Honorario}",
                        finalMedicoId.Value, sourceAccion, detalle.Id, honorarioAsignado);
                }
            }
        }

        private async Task<CuentaServicios> GetOrCreateCuentaAsync(Guid pacienteId, CargarServicioACuentaCommand request, CancellationToken ct)
        {
            CuentaServicios? cuenta = null;
            if (request.CuentaId.HasValue && request.CuentaId.Value != Guid.Empty)
            {
                cuenta = await _repository.ObtenerCuentaPorIdAsync(request.CuentaId.Value, ct);
            }

            if (cuenta == null)
            {
                cuenta = await _repository.ObtenerCuentaAbiertaPorPacienteAsync(pacienteId, ct);
            }

            if (cuenta == null)
            {
                cuenta = new CuentaServicios(pacienteId, request.TipoIngreso, request.ConvenioId, request.AreaClinicaId, null, request.MedicoId, _currentUserService.UserId);
                await _repository.AgregarCuentaAsync(cuenta, ct);
            }
            return cuenta;
        }

        private async Task ProcesarCitaMedicaAsync(CargarServicioACuentaCommand request, Guid pacienteId, Guid cuentaId, CancellationToken ct)
        {
            if (!request.MedicoId.HasValue || !request.HoraCita.HasValue)
                throw new InvalidOperationException("Los servicios de consulta requieren Médico y Hora de Cita.");

            var horaNormalizada = new DateTime(
                request.HoraCita.Value.Year, request.HoraCita.Value.Month, request.HoraCita.Value.Day,
                request.HoraCita.Value.Hour, request.HoraCita.Value.Minute, 0, 
                DateTimeKind.Unspecified);

            while (await _repository.ExisteCitaSimultaneaAsync(request.MedicoId.Value, horaNormalizada, ct))
            {
                horaNormalizada = horaNormalizada.AddMinutes(1);
            }

            Guid? safeAreaId = null;
            if (request.AreaClinicaId.HasValue && request.AreaClinicaId.Value != Guid.Empty)
            {
                var isArea = await _context.AreasClinicas.AnyAsync(a => a.Id == request.AreaClinicaId.Value, ct);
                if (isArea)
                {
                    safeAreaId = request.AreaClinicaId.Value;
                }
                else
                {
                    var areaSede = await _context.AreasClinicas.FirstOrDefaultAsync(a => a.SedeId == request.AreaClinicaId.Value, ct);
                    safeAreaId = areaSede?.Id;
                }
            }

            var cita = new CitaMedica(request.MedicoId.Value, pacienteId, cuentaId, horaNormalizada, null, safeAreaId);
            await _repository.AgregarCitaMedicaAsync(cita, ct);
        }

        private async Task NotificarSistemasExternosAsync(CargarServicioACuentaCommand request, CancellationToken ct)
        {
            // Senior Logic (V16.2): Las órdenes de imágenes ahora se disparan al CERRAR la cuenta
            // para evitar órdenes huérfanas de servicios no pagados.
            // Se mantiene la notificación de legado para trazabilidad financiera.
            await _externaService.EnviarOrdenLegacyAsync(request.Precio * request.Cantidad, 0, ct);
        }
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
