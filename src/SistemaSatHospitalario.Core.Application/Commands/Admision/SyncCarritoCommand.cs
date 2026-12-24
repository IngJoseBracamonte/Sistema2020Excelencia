using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class SyncCarritoCommand : IRequest<SyncCarritoResult>
    {
        public Guid PacienteId { get; set; }
        public Guid? CuentaId { get; set; }
        public int? IdPacienteLegacy { get; set; } // V11.6: Soporte para Onboarding dinámico
        public string UsuarioCarga { get; set; } = string.Empty;
        public string TipoIngreso { get; set; } = "Particular";
        public int? ConvenioId { get; set; }
        public string? SupervisorKey { get; set; } // V1.0 Security Matrix
        public bool IsPrivilegedUser { get; set; } // V1.0 Security Matrix
        public List<ServicioCarritoDto> Items { get; set; } = new();
        public string? IdempotencyKey { get; set; }
        public ResponsableIngresoDto? Responsable { get; set; }
    }

    public class ServicioCarritoDto
    {
        public string? ClientItemId { get; set; }
        public string? ParentClientItemId { get; set; }
        public Guid? DetallePadreId { get; set; }
        public string ServicioId { get; set; } = string.Empty; // V11.9: Soporte String para IDs Legacy (Lab)
        public string Descripcion { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public decimal Honorario { get; set; }
        public int Cantidad { get; set; } = 1;
        public string TipoServicio { get; set; } = string.Empty;
        
        // Datos para Citas e Informes
        public Guid? MedicoId { get; set; }
        public DateTime? HoraCita { get; set; }
        public string? Comentario { get; set; }
        public bool RequiereInforme { get; set; }
        public Guid? MedicoInterpreteId { get; set; }
    }

    public record SyncCarritoResult(Guid CuentaId, List<DetalleSyncDto> Detalles);
    public record DetalleSyncDto(Guid ServicioId, Guid DetalleId, string? ClientItemId = null, Guid? DetallePadreId = null);

    public class SyncCarritoCommandHandler : IRequestHandler<SyncCarritoCommand, SyncCarritoResult>
    {
        private readonly IBillingRepository _repository;
        private readonly IApplicationDbContext _context;
        private readonly ILegacyLabRepository _legacyRepository;
        private readonly IHonorariumMapperService _mapperService;
        private readonly IInventoryService _inventoryService;
        private readonly ILogger<SyncCarritoCommandHandler> _logger;
        private readonly ICurrentUserService? _currentUserService;
        private readonly Common.Strategies.IServiceLoadingStrategyFactory? _strategyFactory;
        private readonly IServerTimeProvider? _serverTimeProvider;

        public SyncCarritoCommandHandler(
            IBillingRepository repository, 
            IApplicationDbContext context, 
            ILegacyLabRepository legacyRepository,
            IHonorariumMapperService mapperService,
            IInventoryService inventoryService,
            ILogger<SyncCarritoCommandHandler> logger,
            Common.Strategies.IServiceLoadingStrategyFactory? strategyFactory = null,
            IServerTimeProvider? serverTimeProvider = null)
        {
            _repository = repository;
            _context = context;
            _legacyRepository = legacyRepository;
            _mapperService = mapperService;
            _inventoryService = inventoryService;
            _logger = logger;
            _strategyFactory = strategyFactory;
            _serverTimeProvider = serverTimeProvider;
        }

        public SyncCarritoCommandHandler(
            IBillingRepository repository, 
            IApplicationDbContext context, 
            ILegacyLabRepository legacyRepository,
            IHonorariumMapperService mapperService,
            IInventoryService inventoryService,
            ILogger<SyncCarritoCommandHandler> logger,
            ICurrentUserService currentUserService,
            Common.Strategies.IServiceLoadingStrategyFactory? strategyFactory = null,
            IServerTimeProvider? serverTimeProvider = null)
        {
            _repository = repository;
            _context = context;
            _legacyRepository = legacyRepository;
            _mapperService = mapperService;
            _inventoryService = inventoryService;
            _logger = logger;
            _currentUserService = currentUserService;
            _strategyFactory = strategyFactory;
            _serverTimeProvider = serverTimeProvider;
        }

        public async Task<SyncCarritoResult> Handle(SyncCarritoCommand request, CancellationToken cancellationToken)
        {
            var ct = cancellationToken;
            using var activity = DiagnosticsConfig.ActivitySource.StartActivity("SyncCarrito.Handle");
            activity?.SetTag("paciente.id", request.PacienteId);
            activity?.SetTag("paciente.id_legacy", request.IdPacienteLegacy);
            activity?.SetTag("items.count", request.Items.Count);

            _logger.LogInformation("[SYNC] Iniciando sincronización de carrito (Nuevo Ingreso) - Paciente: {PacienteId}, Legacy: {LegacyId}", request.PacienteId, request.IdPacienteLegacy);
            
            try 
            {
                PacienteAdmision? paciente = null;

                // 1. Resolución de Identidad (V11.6 Onboarding)
                if (request.PacienteId != Guid.Empty)
                {
                    paciente = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                        _context.PacientesAdmision, p => p.Id == request.PacienteId, ct);
                }
                
                // Si no se encontró por GUID, intentar Onboarding por Legacy ID (Concatenación V11.6)
                if (paciente == null && request.IdPacienteLegacy.HasValue)
                {
                    _logger.LogInformation("[SYNC/ONBOARD] Paciente nativo no encontrado. Consultando Legacy ID: {LegacyId}", request.IdPacienteLegacy);
                    var legacyPatient = await _legacyRepository.GetPatientByIdAsync(request.IdPacienteLegacy.Value.ToString(), ct);
                    
                    if (legacyPatient != null)
                    {
                        _logger.LogInformation("[SYNC/ONBOARD] Migrando paciente {Nombre} {Apellidos} desde Legacy...", legacyPatient.Nombre, legacyPatient.Apellidos);
                        var fullName = $"{legacyPatient.Nombre} {legacyPatient.Apellidos}".Trim();
                        var mainPhone = !string.IsNullOrEmpty(legacyPatient.Celular) ? legacyPatient.Celular : legacyPatient.Telefono;
                        
                        DateTime? dob = null;
                        if (DateTime.TryParse(legacyPatient.Fecha, CultureInfo.InvariantCulture, out var parsedDob)) dob = parsedDob;

                        paciente = new PacienteAdmision(legacyPatient.Cedula, fullName, mainPhone ?? "", legacyPatient.IdPersona, dob, legacyPatient.Direccion);
                        try 
                        {
                            await _context.PacientesAdmision.AddAsync(paciente, ct);
                            await _context.SaveChangesAsync(ct);
                            _logger.LogInformation("[SYNC/ONBOARD] Identidad Nativa Creada: {NewId}", paciente.Id);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "[SYNC/ONBOARD] Colisión detectada durante creación de paciente. Re-consultando identidad... Detalle: {Msg}", ex.Message);
                            // Limpiar el estado de seguimiento para evitar conflictos de tracking
                            _context.ChangeTracker.Clear();
                            paciente = await _context.PacientesAdmision.FirstOrDefaultAsync(p => p.CedulaPasaporte == legacyPatient.Cedula, ct);
                            
                            if (paciente == null) throw; // Si aún es null, el error es otro
                            _logger.LogInformation("[SYNC/ONBOARD] Paciente recuperado de colisión exitosamente: {Id}", paciente.Id);
                        }
                    }
                }

                if (paciente == null)
                {
                    _logger.LogWarning("[SYNC] Fallo de Identidad: No se encontró registro nativo ni legacy para la solicitud.");
                    throw new InvalidOperationException($"No se pudo resolver la identidad del paciente. Verifique que exista en el sistema Legacy o registro nativo.");
                }

                // 2. OBTENCIÓN O CREACIÓN DE CUENTA (Soporte Acumulativo V12.0)
                CuentaServicios? cuenta = null;
                if (request.CuentaId.HasValue && request.CuentaId.Value != Guid.Empty)
                {
                    cuenta = await _repository.ObtenerCuentaPorIdAsync(request.CuentaId.Value, ct);
                }

                if (cuenta == null && (request.TipoIngreso == EstadoConstants.Hospitalizacion || request.TipoIngreso == EstadoConstants.Emergencia || request.TipoIngreso == EstadoConstants.UCI))
                {
                    cuenta = await _repository.ObtenerCuentaAbiertaPorPacienteAsync(paciente.Id, ct);
                }

                if (cuenta == null)
                {
                    _logger.LogInformation("[SYNC] Creando NUEVO INGRESO para el paciente {PacienteId}", paciente.Id);
                    cuenta = new CuentaServicios(paciente.Id, request.TipoIngreso, request.ConvenioId,null,null,null,_currentUserService.UserId);
                    await _repository.AgregarCuentaAsync(cuenta, ct);
                }
                else
                {
                    _logger.LogInformation("[SYNC] Reutilizando cuenta abierta {CuentaId} para el paciente {PacienteId}", cuenta.Id, paciente.Id);
                }

                // 2a-bis. Registrar o actualizar Trabajador / Responsable Financiero si viene informado (Flujo Seguro / Carga Familiar)
                if (request.Responsable != null && !string.IsNullOrWhiteSpace(request.Responsable.NombresApellidos))
                {
                    var respDto = request.Responsable;
                    var respCedula = !string.IsNullOrWhiteSpace(respDto.CedulaPasaporte) ? respDto.CedulaPasaporte.Trim().ToUpperInvariant() : "S/C";
                    var respParentesco = !string.IsNullOrWhiteSpace(respDto.Parentesco) ? respDto.Parentesco.Trim() : "Titular";
                    var respTelefono = !string.IsNullOrWhiteSpace(respDto.TelefonoPrincipal) ? respDto.TelefonoPrincipal.Trim() : "No especificado";

                    var responsableExistente = cuenta.ResponsableIngreso
                        ?? (_context.ResponsablesIngreso != null
                            ? await _context.ResponsablesIngreso.FirstOrDefaultAsync(r => r.CuentaServicioId == cuenta.Id, ct)
                            : null);

                    if (responsableExistente == null)
                    {
                        var nuevoResp = cuenta.RegistrarResponsableIngreso(
                            respDto.NombresApellidos,
                            respCedula,
                            respParentesco,
                            respTelefono,
                            respDto.TelefonoSecundario,
                            respDto.DireccionHabitacion,
                            respDto.EsGaranteFinanciero,
                            respDto.EsContactoEmergencia);
                        if (_context.ResponsablesIngreso != null)
                        {
                            _context.ResponsablesIngreso.Add(nuevoResp);
                        }
                    }
                    else
                    {
                        responsableExistente.ActualizarDatos(
                            respDto.NombresApellidos,
                            respCedula,
                            respParentesco,
                            respTelefono,
                            respDto.TelefonoSecundario,
                            respDto.DireccionHabitacion,
                            respDto.EsGaranteFinanciero,
                            respDto.EsContactoEmergencia);
                    }
                }

                // 2b. Validación de Seguridad de Precios en Lote (Fase 1 - Matrix)
                if (!request.IsPrivilegedUser)
                {
                    bool hasPriceModification = false;
                    foreach (var item in request.Items)
                    {
                        if (Guid.TryParse(item.ServicioId, out var svcId))
                        {
                            var baseService = await _context.ServiciosClinicos.AsNoTracking().FirstOrDefaultAsync(s => s.Id == svcId, ct);
                            if (baseService != null)
                            {
                                bool itemEsConsulta = EstadoConstants.EsConsulta(item.TipoServicio) || baseService.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Consultation;
                                bool itemEsLab = EstadoConstants.EsLaboratorio(item.TipoServicio) || baseService.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory;

                                decimal basePrice = baseService.PrecioBase;
                                if (request.ConvenioId.HasValue)
                                {
                                    if (itemEsLab)
                                    {
                                        if (int.TryParse(item.ServicioId, out int perfilId))
                                        {
                                            var exc = await _context.ConvenioPerfilPrecios
                                                .FirstOrDefaultAsync(x => x.SeguroConvenioId == request.ConvenioId.Value && x.PerfilId == perfilId, ct);
                                            if (exc != null && exc.PrecioUSD > 0)
                                            {
                                                basePrice = exc.PrecioUSD;
                                            }
                                        }
                                    }
                                    else
                                    {
                                        var priceConv = await _context.PreciosServicioConvenio
                                            .FirstOrDefaultAsync(p => p.SeguroConvenioId == request.ConvenioId.Value && p.ServicioClinicoId == baseService.Id, ct);
                                        if (priceConv != null)
                                        {
                                            basePrice = priceConv.PrecioDiferencial;
                                        }
                                    }
                                }

                                decimal expectedPrecio;
                                decimal doctorHonorary = 0;
                                if (itemEsConsulta)
                                {
                                    if (item.MedicoId.HasValue)
                                    {
                                        var medico = await _context.Medicos.AsNoTracking().FirstOrDefaultAsync(m => m.Id == item.MedicoId.Value, ct);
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
                                    if (item.MedicoId.HasValue)
                                    {
                                        var customHonorarium = await _context.HonorariosMedicosServicios
                                            .FirstOrDefaultAsync(h => h.ServicioId == baseService.Id && h.MedicoId == item.MedicoId.Value, ct);
                                        doctorHonorary = customHonorarium?.MontoHonorario ?? baseService.HonorarioBase;
                                    }
                                    else
                                    {
                                        doctorHonorary = baseService.HonorarioBase;
                                    }
                                    expectedPrecio = basePrice + doctorHonorary;
                                }

                                if (item.Precio != expectedPrecio && item.Precio != basePrice)
                                {
                                    hasPriceModification = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (hasPriceModification)
                    {
                        var config = await _context.ConfiguracionGeneral.AsNoTracking().FirstOrDefaultAsync(ct);
                        if (config == null || config.ClaveSupervisor != request.SupervisorKey)
                        {
                            throw new InvalidOperationException("La sincronización contiene ediciones de precios y requiere una Clave de Supervisor válida.");
                        }
                        _logger.LogInformation("[SEC] Sincronización con precios modificados autorizada por Clave de Supervisor para {Usuario}", request.UsuarioCarga);
                    }
                }

                _logger.LogDebug("[SYNC] Cuenta de Ingreso establecida: {CuentaId}. Procesando {Count} items.", cuenta.Id, request.Items.Count);

                var detallesRes = new List<DetalleSyncDto>();
                var clientToDetalleId = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in request.Items)
                {
                    ServicioClinico? baseService = null;
                    Guid serviceGuid = Guid.Empty;
                    if (Guid.TryParse(item.ServicioId, out Guid sGuid))
                    {
                        serviceGuid = sGuid;
                        baseService = await _context.ServiciosClinicos.FirstOrDefaultAsync(s => s.Id == serviceGuid, ct);
                    }

                    bool esLab = EstadoConstants.EsLaboratorio(item.TipoServicio);
                    bool esConsulta = EstadoConstants.EsConsulta(item.TipoServicio) || (baseService != null && baseService.Category == SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Consultation);
                    var strategy = _strategyFactory?.GetStrategy(item.TipoServicio, baseService);

                    if (esConsulta)
                    {
                        bool requiresDoctor = request.TipoIngreso == EstadoConstants.Particular || request.TipoIngreso == EstadoConstants.Seguro;

                        if (requiresDoctor && !item.MedicoId.HasValue)
                        {
                            _logger.LogWarning("[SYNC] Fallo de Validación: El servicio '{Descripcion}' ({ServicioId}) es de consulta pero no tiene Médico asignado.", item.Descripcion, item.ServicioId);
                            throw new InvalidOperationException($"El servicio '{item.Descripcion}' requiere la asignación de un médico para ser facturado.");
                        }

                        if (item.MedicoId.HasValue)
                        {
                            // [BUG-FIX] Strict Specialty Validation (V15.0)
                            if (baseService != null)
                            {
                                var medico = await _context.Medicos.FindAsync(new object[] { item.MedicoId.Value }, ct);

                                if (medico != null && baseService.EspecialidadId.HasValue && baseService.EspecialidadId.Value != medico.EspecialidadId)
                                {
                                    _logger.LogError("[SYNC] Mismatch de Especialidad: Servicio '{Serv}' ({SpecS}) vs Médico '{Med}' ({SpecM})", 
                                        baseService.Descripcion, baseService.EspecialidadId, medico.Nombre, medico.EspecialidadId);
                                    throw new InvalidOperationException($"No se puede asignar el médico '{medico.Nombre}' a la consulta de '{baseService.Descripcion}' porque las especialidades no coinciden.");
                                }
                            }

                            // Evitar doble creación de cita cuando ConsultationLoadingStrategy ejecutará el alta en el flujo de estrategias.
                            if (strategy is not Common.Strategies.ConsultationLoadingStrategy)
                            {
                                _logger.LogInformation("[SYNC] Registrando cita médica - Medico: {MedicoId}, Hora: {Hora}", item.MedicoId, item.HoraCita);
                                await ProcesarCitaMedicaAsync(item, paciente.Id, cuenta.Id, ct);
                            }
                        }
                    }

                    // Senior Enrichment V12.2: Capturar LegacyMappingId del catálogo
                    string? legacyId = null;

                    if (esLab)
                    {
                        // Para Laboratorio, el ServicioId ES el ID de Perfil Legacy (ej: "158")
                        legacyId = item.ServicioId;
                        _logger.LogInformation("[SYNC] Lab Item: '{Desc}' → LegacyMappingId='{Id}'", item.Descripcion, legacyId);
                    }
                    else if (baseService != null)
                    {
                        legacyId = baseService.LegacyMappingId;
                    }

                    // Obtener precio base dependiente de convenio
                    decimal basePrice = baseService?.PrecioBase ?? 0;
                    if (request.ConvenioId.HasValue)
                    {
                        if (esLab)
                        {
                            if (int.TryParse(item.ServicioId, out int perfilId))
                            {
                                var exc = await _context.ConvenioPerfilPrecios
                                    .FirstOrDefaultAsync(x => x.SeguroConvenioId == request.ConvenioId.Value && x.PerfilId == perfilId, ct);
                                if (exc != null && exc.PrecioUSD > 0)
                                {
                                    basePrice = exc.PrecioUSD;
                                }
                            }
                        }
                        else if (baseService != null)
                        {
                            var priceConv = await _context.PreciosServicioConvenio
                                .FirstOrDefaultAsync(p => p.SeguroConvenioId == request.ConvenioId.Value && p.ServicioClinicoId == baseService.Id, ct);
                            if (priceConv != null)
                            {
                                basePrice = priceConv.PrecioDiferencial;
                            }
                        }
                    }

                    bool esInformeItem = (baseService != null && (baseService.EsServicioInforme
                                            || baseService.TipoServicioId == TipoServicioConstants.Informe
                                            || string.Equals(baseService.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                                            || string.Equals(baseService.Codigo, "S006", StringComparison.OrdinalIgnoreCase)))
                                         || string.Equals(item.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase);

                    bool esEstudioImagenBase = !esInformeItem && (
                        string.Equals(item.TipoServicio, EstadoConstants.RX, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(item.TipoServicio, EstadoConstants.TOMO, StringComparison.OrdinalIgnoreCase)
                        || (baseService != null && (baseService.TipoServicioId == TipoServicioConstants.RX || baseService.TipoServicioId == TipoServicioConstants.Tomo)));

                    decimal doctorHonorary = 0;
                    if (baseService != null && !esEstudioImagenBase)
                    {
                        if (esConsulta)
                        {
                            if (item.MedicoId.HasValue)
                            {
                                var medico = await _context.Medicos.FirstOrDefaultAsync(m => m.Id == item.MedicoId.Value, ct);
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
                            if (item.MedicoId.HasValue)
                            {
                                var customHonorarium = await _context.HonorariosMedicosServicios
                                    .FirstOrDefaultAsync(h => h.ServicioId == serviceGuid && h.MedicoId == item.MedicoId.Value, ct);
                                doctorHonorary = customHonorarium?.MontoHonorario ?? baseService.HonorarioBase;
                            }
                            else
                            {
                                doctorHonorary = baseService.HonorarioBase;
                            }
                        }
                    }

                    decimal finalPrecio = item.Precio;
                    decimal finalHonorario = esEstudioImagenBase ? 0m : item.Honorario;
                    if (!esEstudioImagenBase && (baseService != null || esLab))
                    {
                        if (item.Precio == basePrice && (item.Honorario == 0 || (baseService != null && item.Honorario == baseService.HonorarioBase)))
                        {
                            finalPrecio = basePrice + doctorHonorary;
                        }

                        if (item.Honorario == 0)
                        {
                            finalHonorario = doctorHonorary;
                        }
                        else if (item.Honorario == doctorHonorary + basePrice)
                        {
                            finalHonorario = doctorHonorary;
                        }
                        else
                        {
                            finalHonorario = item.Honorario;
                        }
                    }

                    bool loteIncluyeInformeExplicito = request.Items.Any(x =>
                        string.Equals(x.TipoServicio, TipoServicioConstants.InformeString, StringComparison.OrdinalIgnoreCase)
                        || (x.Descripcion != null && x.Descripcion.Contains("INFORME", StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(x.TipoServicio, EstadoConstants.RX, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(x.TipoServicio, EstadoConstants.TOMO, StringComparison.OrdinalIgnoreCase)));

                    int? resolvedTipoServicioId = esInformeItem
                        ? TipoServicioConstants.Informe
                        : (baseService?.TipoServicioId > 0 ? baseService.TipoServicioId : null);
                    string resolvedTipoServicioTexto = esInformeItem
                        ? TipoServicioConstants.InformeString
                        : item.TipoServicio;

                    Guid? resolvedPadreId = item.DetallePadreId;
                    if (!resolvedPadreId.HasValue
                        && !string.IsNullOrWhiteSpace(item.ParentClientItemId)
                        && clientToDetalleId.TryGetValue(item.ParentClientItemId, out var mappedPadreId))
                    {
                        resolvedPadreId = mappedPadreId;
                    }

                    var detalle = cuenta.AgregarServicio(
                        serviceGuid, 
                        item.Descripcion, 
                        new ServicioItemPrecios(finalPrecio, finalHonorario, esEstudioImagenBase ? 1 : item.Cantidad), 
                        new DetalleServicioConfig(
                            TipoServicioId: resolvedTipoServicioId,
                            DetallePadreId: resolvedPadreId,
                            UsuarioCargaId: _currentUserService.UserId,
                            LegacyMappingId: legacyId,
                            TipoServicioTexto: resolvedTipoServicioTexto,
                            MostrarEnCompromiso: baseService?.MostrarEnCompromiso ?? false
                        ));

                    if (!string.IsNullOrWhiteSpace(item.ClientItemId))
                    {
                        clientToDetalleId[item.ClientItemId] = detalle.Id;
                    }

                    if (_context.DetallesServicioCuenta != null)
                    {
                        _context.DetallesServicioCuenta.Add(detalle);
                    }

                    // Ejecución de Estrategias Específicas de Carga (ej: ConsultationLoadingStrategy, ImagingLoadingStrategy para Informes de RX/Tomo)
                    if (strategy != null)
                    {
                        var itemRequest = new CargarServicioACuentaCommand
                        {
                            PacienteId = paciente.Id,
                            TipoIngreso = request.TipoIngreso,
                            ConvenioId = request.ConvenioId,
                            ServicioId = item.ServicioId,
                            Descripcion = item.Descripcion,
                            Precio = item.Precio,
                            Honorario = item.Honorario,
                            Cantidad = item.Cantidad,
                            TipoServicio = resolvedTipoServicioTexto,
                            UsuarioOperadorId = _currentUserService.UserId,
                            MedicoId = item.MedicoId,
                            HoraCita = item.HoraCita,
                            Comentario = item.Comentario,
                            RequiereInforme = item.RequiereInforme,
                            MedicoInterpreteId = item.MedicoInterpreteId,
                            OmitirAutoInyeccionInforme = loteIncluyeInformeExplicito
                        };
                        await strategy.ExecuteAsync(itemRequest, cuenta, paciente, detalle, baseService, ct);
                    }

                    if (esInformeItem)
                    {
                        DetalleServicioCuenta? estudioVinculado = detalle.DetallePadreId.HasValue
                            ? cuenta.Detalles.FirstOrDefault(d => d.Id == detalle.DetallePadreId.Value)
                            : cuenta.Detalles.LastOrDefault(d =>
                                d.Id != detalle.Id
                                && (d.TipoServicioId == TipoServicioConstants.RX || d.TipoServicioId == TipoServicioConstants.Tomo)
                                && !cuenta.Detalles.Any(h => h.Id != detalle.Id && h.DetallePadreId == d.Id));

                        if (estudioVinculado != null)
                        {
                            if (!detalle.DetallePadreId.HasValue)
                            {
                                detalle.AsignarDetallePadre(estudioVinculado.Id);
                            }

                            if (_context.OrdenesImagenes != null)
                            {
                                var ordenPendiente = await _context.OrdenesImagenes
                                    .Where(o => o.DetalleServicioId == estudioVinculado.Id)
                                    .OrderByDescending(o => o.FechaCreacion)
                                    .FirstOrDefaultAsync(ct);

                                ordenPendiente ??= await _context.OrdenesImagenes
                                    .Where(o => o.CuentaId == cuenta.Id
                                             && o.Estudio == estudioVinculado.Descripcion
                                             && o.DetalleServicioId == null)
                                    .OrderByDescending(o => o.FechaCreacion)
                                    .FirstOrDefaultAsync(ct);

                                if (ordenPendiente != null)
                                {
                                    ordenPendiente.DetalleServicioId ??= estudioVinculado.Id;
                                    ordenPendiente.RequiereInforme = true;
                                    if (item.MedicoId.HasValue || item.MedicoInterpreteId.HasValue)
                                    {
                                        ordenPendiente.MedicoInterpreteId = item.MedicoInterpreteId ?? item.MedicoId;
                                    }
                                }
                            }
                        }
                    }

                    // Deduct stock for inventory items associated with this synced service
                    var deductContext = new DeductServiceContext(
                        detalle.Id,
                        detalle.ServicioId,
                        baseService?.Codigo ?? string.Empty,
                        detalle.Descripcion,
                        detalle.Cantidad,
                        cuenta.Id,
                        null,
                        _currentUserService.UserId
                    );
                    await _inventoryService.DeductInventoryForServiceDetailAsync(deductContext, ct);

                    // Auto-asignación de Médico Responsable desde HonorarioConfig (V18.5)
                    if (esConsulta && item.MedicoId.HasValue && item.MedicoId.Value != Guid.Empty)
                    {
                        detalle.AsignarMedicoResponsable(item.MedicoId.Value, detalle.Honorario);
                    }
                    else if (detalle.Honorario > 0 && !esConsulta)
                    {
                        string? categoriaMapeada = await _mapperService.MapToCategoryAsync(item.TipoServicio, serviceGuid);
                        Guid? finalMedicoId = item.MedicoId;
                        string sourceAccion = HonorarioConstants.AccionAsignacionManual;

                        if ((!finalMedicoId.HasValue || finalMedicoId.Value == Guid.Empty) && categoriaMapeada != HonorarioConstants.CategoriaOtros)
                        {
                            var config = await _context.HonorariosConfig
                                .FirstOrDefaultAsync(h => h.CategoriaServicio == categoriaMapeada, ct);
                            if (config?.MedicoDefaultId != null)
                            {
                                finalMedicoId = config.MedicoDefaultId;
                                sourceAccion = HonorarioConstants.AccionAsignacionDefault;
                            }
                        }

                        if (finalMedicoId.HasValue && finalMedicoId.Value != Guid.Empty)
                        {
                            // Buscar si este médico tiene un honorario específico para este servicio
                            var customHonorarium = await _context.HonorariosMedicosServicios
                                .FirstOrDefaultAsync(h => h.ServicioId == serviceGuid && h.MedicoId == finalMedicoId.Value, ct);

                            decimal honorarioAsignado = customHonorarium?.MontoHonorario ?? detalle.Honorario;

                            detalle.AsignarMedicoResponsable(finalMedicoId.Value, honorarioAsignado);
                            
                            var medicoNombre = (await _context.Medicos.FindAsync(new object[] { finalMedicoId.Value }, ct))?.Nombre;
                            _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                                detalle.Id, item.Descripcion, sourceAccion,
                                new MedicoCambioAuditInfo(null, null, finalMedicoId.Value, medicoNombre),
                                _currentUserService.UserId, sourceAccion == HonorarioConstants.AccionAsignacionDefault ? "Auto-asignado por configuración" : "Asignado durante sincronización"));
                        }
                    }
                    
                    // AUDIT LOG (Phase 9): Detect modification in price OR honorary and log it
                    if (baseService != null)
                    {
                        decimal expectedDefaultPrecio = esConsulta ? (baseService.PrecioBase + doctorHonorary) : baseService.PrecioBase;
                        decimal expectedDefaultHonorario = esConsulta ? doctorHonorary : baseService.HonorarioBase;

                        if (expectedDefaultPrecio != finalPrecio || expectedDefaultHonorario != finalHonorario)
                        {
                            var auditLog = new LogAuditoriaPrecio(
                                detalle.Id,
                                item.Descripcion,
                                new AuditoriaPreciosValores(expectedDefaultPrecio, finalPrecio, expectedDefaultHonorario, finalHonorario),
                                _currentUserService.UserId
                            );
                            await _context.AuditLogsPrecios.AddAsync(auditLog, ct);
                            _logger.LogInformation("[AUDIT] Cambio de precio/honorario detectado y registrado para '{Servicio}': P({OldP}->{NewP}), H({OldH}->{NewH})", 
                                item.Descripcion, expectedDefaultPrecio, finalPrecio, expectedDefaultHonorario, finalHonorario);
                        }
                    }

                    detallesRes.Add(new DetalleSyncDto(serviceGuid, detalle.Id, item.ClientItemId, detalle.DetallePadreId));
                }

                // Sincronizar CuentaPorCobrar activa si existe
                if (_context.CuentasPorCobrar != null)
                {
                    var arExistente = await _context.CuentasPorCobrar
                        .FirstOrDefaultAsync(c => c.CuentaServicioId == cuenta.Id && c.Estado != EstadoConstants.Anulada, ct);
                    if (arExistente != null)
                    {
                        var totalActual = cuenta.CalcularTotal();
                        if (cuenta.EstaAbierta && arExistente.Estado == EstadoConstants.Cobrada)
                        {
                            arExistente.SincronizarMontos(totalActual, arExistente.MontoPagadoBase);
                        }
                        else
                        {
                            arExistente.ActualizarMontoTotalAdministrativo(totalActual);
                        }
                    }
                }

                _logger.LogInformation("[SYNC] Persistiendo cambios en base de datos para Cuenta: {CuentaId}", cuenta.Id);
                await _repository.GuardarCambiosAsync(ct);

                _logger.LogInformation("[SYNC] Sincronización exitosa. Total Items: {Count}", detallesRes.Count);
                return new SyncCarritoResult(cuenta.Id, detallesRes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[SYNC] ERROR CRÍTICO sincronizando carrito para Paciente {PacienteId}. Tipo: {ExceptionType}", request.PacienteId, ex.GetType().Name);
                activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
                throw new InvalidOperationException($"Error crítico sincronizando carrito para paciente {request.PacienteId}: {ex.Message}", ex);
            }
        }

        private async Task ProcesarCitaMedicaAsync(ServicioCarritoDto item, Guid pacienteId, Guid cuentaId, CancellationToken ct)
        {
            if (!item.MedicoId.HasValue || item.MedicoId.Value == Guid.Empty)
            {
                return;
            }

            // 1. Si la cita activa ya existe en BD o en memoria (ChangeTracker) para esta cuenta y médico, evitar duplicados y omitir
            if (await Common.Strategies.ConsultationLoadingStrategy.ExisteCitaActivaEnCuentaAsync(_context, cuentaId, item.MedicoId.Value, ct))
            {
                _logger.LogInformation("[SYNC] Cita médica ya registrada para la cuenta {CuentaId} y médico {MedicoId}. Omitiendo duplicado.", cuentaId, item.MedicoId.Value);
                return;
            }

            DateTime horaRegistro;
            if (item.HoraCita.HasValue)
            {
                // Normalización de Horario explícito (V3.1)
                horaRegistro = new DateTime(
                    item.HoraCita.Value.Year, item.HoraCita.Value.Month, item.HoraCita.Value.Day,
                    item.HoraCita.Value.Hour, item.HoraCita.Value.Minute, 0, DateTimeKind.Unspecified);

                while (await Common.Strategies.ConsultationLoadingStrategy.ExisteCitaEnHorarioAsync(_context, _repository, item.MedicoId.Value, horaRegistro, ct))
                {
                    horaRegistro = horaRegistro.AddMinutes(1);
                }
            }
            else
            {
                var ahora = _serverTimeProvider == null
                    ? VenezuelaTimeHelper.Now()
                    : await _serverTimeProvider.GetNowAsync(ct);
                horaRegistro = new DateTime(
                    ahora.Year, ahora.Month, ahora.Day,
                    ahora.Hour, ahora.Minute, ahora.Second, DateTimeKind.Unspecified);

                while (await Common.Strategies.ConsultationLoadingStrategy.ExisteCitaEnHorarioAsync(_context, _repository, item.MedicoId.Value, horaRegistro, ct))
                {
                    horaRegistro = horaRegistro.AddSeconds(1);
                }
            }

            var comentario = !string.IsNullOrWhiteSpace(item.Comentario) ? item.Comentario.Trim() : "Orden de llegada";
            var cita = new CitaMedica(item.MedicoId.Value, pacienteId, cuentaId, horaRegistro, comentario);
            await _repository.AgregarCitaMedicaAsync(cita, ct);
        }
    }
}
