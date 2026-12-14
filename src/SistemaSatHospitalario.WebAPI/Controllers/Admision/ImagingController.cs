using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Infrastructure.Hubs;
using System.Security.Claims;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class ImagingController : ControllerBase
    {
        private readonly IApplicationDbContext _context;
        private readonly IHubContext<DashboardHub> _hubContext;
        private readonly IHonorariumMapperService _mapperService;
        private readonly INotificationService _notificationService;
        private readonly ICurrentUserService _currentUserService;
        private readonly IAreaClinicaValidationService _areaClinicaValidationService;
        private const string EventReceiveTicketUpdate = "ReceiveTicketUpdate";
        private const string MsgOrdenNoEncontrada = "Orden no encontrada.";

        public ImagingController(
            IApplicationDbContext context, 
            IHubContext<DashboardHub> hubContext, 
            IHonorariumMapperService mapperService,
            INotificationService notificationService,
            ICurrentUserService currentUserService,
            IAreaClinicaValidationService areaClinicaValidationService)
        {
            _context = context;
            _hubContext = hubContext;
            _mapperService = mapperService;
            _notificationService = notificationService;
            _currentUserService = currentUserService;
            _areaClinicaValidationService = areaClinicaValidationService;
        }

        private IQueryable<ImagingOrderSummaryDto> ProyectarOrdenes(IQueryable<OrdenImagen> query)
        {
            return from o in query
                   join p in _context.PacientesAdmision on o.PacienteId equals p.Id into op
                   from p in op.DefaultIfEmpty()
                   select new ImagingOrderSummaryDto
                   {
                       Id = o.Id,
                       OrderId = o.Id,
                       CuentaId = o.CuentaId,
                       DetalleServicioId = o.DetalleServicioId,
                       PacienteId = o.PacienteId,
                       PacienteNombre = p != null ? p.NombreCorto : "N/A",
                       PacienteCedula = p != null ? p.CedulaPasaporte : "N/A",
                       Estudio = o.Estudio,
                       TipoServicio = o.TipoServicio,
                       Estado = o.Estado.ToString(),
                       FechaCreacion = o.FechaCreacion,
                       ProcesadoPor = o.ProcesadoPor,
                       FechaProcesado = o.FechaProcesado,
                       EsDirecta = o.EsDirecta,
                       RequiereValidacion = o.RequiereValidacion,
                       Validada = o.Validada,
                       ValidadorPor = o.ValidadorPor,
                       FechaValidacion = o.FechaValidacion,
                       MedicoSolicitanteId = o.MedicoSolicitanteId,
                       Informe = o.Informe,
                       LinkInforme = o.LinkInforme,
                       ObservacionesMedico = o.ObservacionesMedico,
                       MedicoInterpreteId = o.MedicoInterpreteId,
                       RequiereInforme = o.RequiereInforme
                   };
        }

        [HttpGet("pending")]
        public async Task<IActionResult> GetPendingOrders([FromQuery] string type)
        {
            // type debe ser RX o TOMO
            var query = _context.OrdenesImagenes
                .Where(o => o.TipoServicio == type && o.Estado == EstadoOrdenImagen.Pendiente);

            var orders = await ProyectarOrdenes(query)
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync();

            return Ok(orders);
        }

        [HttpGet("history")]
        public async Task<IActionResult> GetHistory(
            [FromQuery] string? type,
            [FromQuery] string? status,
            [FromQuery] DateTime? startDate,
            [FromQuery] DateTime? endDate,
            [FromQuery] string? search)
        {
            var query = _context.OrdenesImagenes.AsNoTracking().AsQueryable();

            if (!string.IsNullOrEmpty(type) && !type.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(o => o.TipoServicio == type);
            }

            if (!string.IsNullOrEmpty(status) && !status.Equals("ALL", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<EstadoOrdenImagen>(status, true, out var parsedStatus))
            {
                query = query.Where(o => o.Estado == parsedStatus);
            }

            if (startDate.HasValue || endDate.HasValue)
            {
                var start = startDate?.Date ?? DateTime.MinValue;
                var end = endDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.MaxValue;
                query = query.Where(o => o.FechaCreacion >= start && o.FechaCreacion <= end);
            }

            if (!string.IsNullOrEmpty(search))
            {
                var searchLower = search.ToLower();
                var pacIds = await _context.PacientesAdmision
                    .Where(p => p.CedulaPasaporte.ToLower().Contains(searchLower) || p.NombreCorto.ToLower().Contains(searchLower))
                    .Select(p => p.Id)
                    .ToListAsync();

                query = query.Where(o => o.Estudio.ToLower().Contains(searchLower) || 
                                         pacIds.Contains(o.PacienteId));
            }

            var orders = await ProyectarOrdenes(query)
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync();

            return Ok(orders);
        }

        [HttpGet("unprocessed-reports")]
        [Authorize(Roles = AuthorizationConstants.AdminRoles)]
        public async Task<IActionResult> GetUnprocessedReports()
        {
            var query = _context.OrdenesImagenes.AsNoTracking()
                .Where(o => o.RequiereInforme && (string.IsNullOrEmpty(o.LinkInforme) || o.Estado == EstadoOrdenImagen.Pendiente));

            var orders = await ProyectarOrdenes(query)
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync();

            return Ok(orders);
        }

        public class CompleteImagingOrderDto
        {
            public Guid? MedicoId { get; set; }
            public string? LinkInforme { get; set; }
            public string? ObservacionesMedico { get; set; }
            public string? Informe { get; set; }
        }

        [HttpPost("{id}/complete")]
        public async Task<IActionResult> CompleteOrder(int id, [FromBody] CompleteImagingOrderDto? dto = null, [FromQuery] Guid? medicoId = null)
        {
            var order = await _context.OrdenesImagenes.FindAsync(id);
            if (order == null) return NotFound(new { Message = MsgOrdenNoEncontrada });

            var usuario = User.Identity?.Name ?? "Sistema";
            order.MarcarComoProcesado(usuario);

            var selectedMedicoId = dto?.MedicoId ?? medicoId;
            if (dto != null)
            {
                if (!string.IsNullOrEmpty(dto.LinkInforme)) order.LinkInforme = dto.LinkInforme;
                if (!string.IsNullOrEmpty(dto.ObservacionesMedico)) order.ObservacionesMedico = dto.ObservacionesMedico;
                if (!string.IsNullOrEmpty(dto.Informe)) order.Informe = dto.Informe;
            }
            if (selectedMedicoId.HasValue) order.MedicoInterpreteId = selectedMedicoId.Value;

            // ═══ Cerrar ciclo de Honorarios: Marcar DetalleServicioCuenta como Realizado ═══
            // Priorizar vínculo 1-a-1 exacto por DetalleServicioId (con fallback legacy por CuentaId + Estudio).
            if (order.CuentaId != Guid.Empty)
            {
                DetalleServicioCuenta? detalle = null;
                if (order.DetalleServicioId.HasValue && order.DetalleServicioId.Value != Guid.Empty)
                {
                    detalle = await _context.DetallesServicioCuenta
                        .FirstOrDefaultAsync(d => d.Id == order.DetalleServicioId.Value && !d.Realizado);
                }

                detalle ??= await _context.DetallesServicioCuenta
                    .FirstOrDefaultAsync(d => d.CuentaServicioId == order.CuentaId
                                           && d.Descripcion == order.Estudio
                                           && !d.Realizado);

                if (detalle != null)
                {
                    // 1. Marcar el estudio técnico como realizado (el honorario del estudio base es siempre $0)
                    if (_currentUserService.UserId.HasValue)
                    {
                        detalle.MarcarRealizado(_currentUserService.UserId.Value);
                    }

                    // 2. Solo si la orden fue facturada CON INFORME, ubicar su detalle hijo Informe (1-a-1 por DetallePadreId)
                    // y asignar el médico imagenólogo únicamente al detalle del Informe donde vive el honorario contable.
                    if (order.RequiereInforme)
                    {
                        var informeDetalle = await _context.DetallesServicioCuenta
                            .FirstOrDefaultAsync(d => d.CuentaServicioId == order.CuentaId
                                                   && !d.Realizado
                                                   && d.DetallePadreId == detalle.Id);

                        if (informeDetalle == null && !order.DetalleServicioId.HasValue)
                        {
                            informeDetalle = await _context.DetallesServicioCuenta
                                .FirstOrDefaultAsync(d => d.CuentaServicioId == order.CuentaId
                                                       && !d.Realizado
                                                       && d.DetallePadreId == null
                                                       && d.TipoServicioId == TipoServicioConstants.Informe);
                        }

                        if (informeDetalle != null && _currentUserService.UserId.HasValue)
                        {
                            informeDetalle.MarcarRealizado(_currentUserService.UserId.Value);
                        }

                        var targetHonorarioDetalle = (informeDetalle != null && detalle.Honorario == 0)
                            ? informeDetalle
                            : (detalle.Honorario > 0 ? detalle : informeDetalle);

                        if (targetHonorarioDetalle != null)
                        {
                            var categoria = await _mapperService.MapToCategoryAsync(order.TipoServicio);

                            if (selectedMedicoId.HasValue)
                            {
                                targetHonorarioDetalle.AsignarMedicoResponsable(selectedMedicoId.Value, null);

                                var medicoNombre = (await _context.Medicos.FindAsync(selectedMedicoId.Value))?.Nombre;
                                _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                                    targetHonorarioDetalle.Id, targetHonorarioDetalle.Descripcion, HonorarioConstants.AccionAsignacionManual,
                                    new MedicoCambioAuditInfo(null, null, selectedMedicoId.Value, medicoNombre),
                                    _currentUserService.UserId, "Asignado manualmente al procesar orden de imagen"));
                            }
                            else if (targetHonorarioDetalle.MedicoResponsableId == null && targetHonorarioDetalle.Honorario > 0 && categoria != HonorarioConstants.CategoriaOtros)
                            {
                                var config = await _context.HonorariosConfig
                                    .FirstOrDefaultAsync(h => h.CategoriaServicio == categoria);
                                if (config?.MedicoDefaultId != null)
                                {
                                    targetHonorarioDetalle.AsignarMedicoResponsable(config.MedicoDefaultId.Value);

                                    var medicoNombre = (await _context.Medicos.FindAsync(config.MedicoDefaultId.Value))?.Nombre;
                                    _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                                        targetHonorarioDetalle.Id, targetHonorarioDetalle.Descripcion, HonorarioConstants.AccionAsignacionDefault,
                                        new MedicoCambioAuditInfo(null, null, config.MedicoDefaultId.Value, medicoNombre),
                                        _currentUserService.UserId, "Auto-asignado al procesar orden de imagen"));
                                }
                            }
                        }
                    }
                }
            }

            await _context.SaveChangesAsync(default);

            // Broadcast real vía SignalR
            var patientData = await _context.PacientesAdmision.AsNoTracking()
                .Where(p => p.Id == order.PacienteId)
                .Select(p => new { p.CedulaPasaporte, NombreCompleto = p.NombreCorto })
                .FirstOrDefaultAsync();

            await _hubContext.Clients.All.SendAsync(EventReceiveTicketUpdate, new
            {
                orderId = order.Id,
                status = order.Estado.ToString(),
                patientName = patientData?.NombreCompleto ?? "N/A",
                patientCedula = patientData?.CedulaPasaporte ?? "N/A",
                servicioNombre = order.Estudio,
                tipoServicio = order.TipoServicio,
                fechaCreacion = order.FechaCreacion,
                informe = order.Informe,
                requiereInforme = order.RequiereInforme,
                medicoInterpreteId = order.MedicoInterpreteId
            });

            return Ok(new { Message = "Orden marcada como procesada." });
        }

        [HttpPost("{id}/cancel")]
        public async Task<IActionResult> CancelOrder(int id)
        {
            var order = await _context.OrdenesImagenes.FindAsync(id);
            if (order == null) return NotFound(new { Message = MsgOrdenNoEncontrada });

            var usuario = User.Identity?.Name ?? "Sistema";
            order.Estado = EstadoOrdenImagen.Anulado;
            order.ProcesadoPor = usuario;
            order.FechaProcesado = DateTime.UtcNow;

            await _context.SaveChangesAsync(default);

            // Broadcast real vía SignalR
            var patientData = await _context.PacientesAdmision.AsNoTracking()
                .Where(p => p.Id == order.PacienteId)
                .Select(p => new { p.CedulaPasaporte, NombreCompleto = p.NombreCorto })
                .FirstOrDefaultAsync();

            await _hubContext.Clients.All.SendAsync(EventReceiveTicketUpdate, new {
                orderId = order.Id,
                status = order.Estado.ToString(),
                patientName = patientData?.NombreCompleto ?? "N/A",
                patientCedula = patientData?.CedulaPasaporte ?? "N/A",
                servicioNombre = order.Estudio,
                tipoServicio = order.TipoServicio,
                fechaCreacion = order.FechaCreacion,
                informe = order.Informe,
                requiereInforme = order.RequiereInforme
            });

            return Ok(new { Message = "Orden marcada como anulada." });
        }

        [HttpPost("direct")]
        public async Task<IActionResult> CreateDirectOrder([FromBody] CreateDirectOrderRequest request)
        {
            if (request == null) return BadRequest(new { Message = "Datos inválidos." });
            if (string.IsNullOrEmpty(request.PacienteNombre) || request.Estudios == null || request.Estudios.Count == 0 || string.IsNullOrEmpty(request.TipoServicio))
            {
                return BadRequest(new { Message = "El nombre del paciente, al menos un estudio y el tipo de servicio son obligatorios." });
            }

            var category = await _mapperService.MapToCategoryAsync(request.TipoServicio);
            Guid? defaultMedicoId = null;

            if (category != HonorarioConstants.CategoriaOtros)
            {
                var config = await _context.HonorariosConfig
                    .FirstOrDefaultAsync(h => h.CategoriaServicio == category);
                if (config?.MedicoDefaultId != null)
                {
                    defaultMedicoId = config.MedicoDefaultId;
                }
            }

            var createdOrders = new List<OrdenImagen>();

            foreach (var estudio in request.Estudios)
            {
                var estTrim = estudio.Trim();
                bool reqInf = request.RequiereInforme;
                if (!reqInf)
                {
                    var catItem = await _context.ServiciosClinicos
                        .AsNoTracking()
                        .FirstOrDefaultAsync(s => s.Descripcion == estTrim && (s.ServicioInformeId != null || s.EsServicioInforme));
                    if (catItem != null) reqInf = true;
                }

                var order = new OrdenImagen
                {
                    CuentaId = Guid.Empty, // Se asociará al validar
                    PacienteId = request.PacienteId,
                    Estudio = estTrim,
                    TipoServicio = request.TipoServicio.ToUpper(),
                    Estado = EstadoOrdenImagen.Pendiente, // Comienza como Pendiente para ser procesado tras la aprobación
                    FechaCreacion = DateTime.UtcNow,
                    EsDirecta = true,
                    RequiereValidacion = true,
                    Validada = false,
                    MedicoSolicitanteId = defaultMedicoId,
                    RequiereInforme = reqInf
                };

                _context.OrdenesImagenes.Add(order);
                createdOrders.Add(order);
            }

            await _context.SaveChangesAsync(default);

            var patientCedula = (await _context.PacientesAdmision.AsNoTracking()
                .Where(p => p.Id == request.PacienteId)
                .Select(p => p.CedulaPasaporte)
                .FirstOrDefaultAsync()) ?? "N/A";

            foreach (var order in createdOrders)
            {
                // 1. Crear Notificación Persistente para Administradores, Supervisores y Asistente de Seguros
                await _notificationService.CreatePersistentNotificationAsync(
                    $"Nueva Orden Directa de RX: {request.PacienteNombre}",
                    $"Se requiere validación del estudio de RX '{order.Estudio}' registrado por la estación.",
                    "Warning",
                    targetUserGuidId: null,
                    targetRole: null,
                    actionUrl: "/admin/audit/cuentas?tab=ordenes-directas",
                    ct: default
                );

                // 2. Alertar al grupo en tiempo real
                await _notificationService.SendValidationAlertAsync(
                    $"Nueva Orden Directa de RX ({request.PacienteNombre})",
                    $"Se requiere validación administrativa para el estudio de RX '{order.Estudio}' del paciente {request.PacienteNombre}.",
                    "RX",
                    new { orderId = order.Id },
                    default
                );

                // Broadcast SignalR update para actualizar la Estación de RX
                await _hubContext.Clients.All.SendAsync(EventReceiveTicketUpdate, new {
                    orderId = order.Id,
                    status = order.Estado.ToString(),
                    patientName = request.PacienteNombre,
                    patientCedula = patientCedula,
                    servicioNombre = order.Estudio,
                    tipoServicio = order.TipoServicio,
                    fechaCreacion = order.FechaCreacion,
                    esDirecta = true,
                    requiereValidacion = true,
                    informe = order.Informe,
                    requiereInforme = order.RequiereInforme
                });
            }

            return Ok(new { Message = "Orden directa registrada con éxito, pendiente de validación administrativa." });
        }

        [HttpGet("pending-validation")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Seguro,Asistente de Seguros")]
        public async Task<IActionResult> GetPendingValidation([FromQuery] string? type)
        {
            var query = _context.OrdenesImagenes.AsNoTracking()
                .Where(o => o.EsDirecta && o.RequiereValidacion && !o.Validada);

            if (!string.IsNullOrEmpty(type) && !type.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(o => o.TipoServicio == type);
            }

            var orders = await (from o in query
                                join p in _context.PacientesAdmision on o.PacienteId equals p.Id into op
                                from p in op.DefaultIfEmpty()
                                select new
                                {
                                    Id = o.Id,
                                    OrderId = o.Id,
                                    CuentaId = o.CuentaId,
                                    PacienteId = o.PacienteId,
                                    PacienteNombre = p != null ? p.NombreCorto : "N/A",
                                    PacienteCedula = p != null ? p.CedulaPasaporte : "N/A",
                                    Estudio = o.Estudio,
                                    TipoServicio = o.TipoServicio,
                                    Estado = o.Estado.ToString(),
                                    FechaCreacion = o.FechaCreacion,
                                    ProcesadoPor = o.ProcesadoPor,
                                    FechaProcesado = o.FechaProcesado,
                                    EsDirecta = o.EsDirecta,
                                    RequiereValidacion = o.RequiereValidacion,
                                    Validada = o.Validada,
                                    ValidadorPor = o.ValidadorPor,
                                    FechaValidacion = o.FechaValidacion,
                                    MedicoSolicitanteId = o.MedicoSolicitanteId,
                                    RequiereInforme = o.RequiereInforme,
                                    Informe = o.Informe
                                })
                .OrderByDescending(o => o.FechaCreacion)
                .ToListAsync();

            return Ok(orders);
        }

        [HttpGet("services")]
        public async Task<IActionResult> GetImagingServices([FromQuery] string type)
        {
            if (string.IsNullOrEmpty(type)) return BadRequest(new { Message = "El tipo de servicio es obligatorio." });
            var normalizedType = type.ToUpper();
            
            var services = await _context.ServiciosClinicos.AsNoTracking()
                .Where(s => s.Activo && s.TipoServicio == normalizedType)
                .OrderBy(s => s.Descripcion)
                .Select(s => new {
                    s.Id,
                    s.Codigo,
                    s.Descripcion,
                    s.PrecioBase,
                    s.HonorarioBase,
                    s.TipoServicio
                })
                .ToListAsync();

            return Ok(services);
        }

        [HttpPost("{id}/validate-direct")]
        [Authorize(Roles = "Admin,Administrador,Supervisor,Asistente Seguro,Asistente de Seguros")]
        public async Task<IActionResult> ValidateDirectOrder(int id, [FromBody] ValidateDirectOrderRequest request)
        {
            if (request == null) return BadRequest(new { Message = "Datos de validación inválidos." });

            var order = await _context.OrdenesImagenes.FindAsync(id);
            if (order == null) return NotFound(new { Message = MsgOrdenNoEncontrada });
            if (!order.EsDirecta || !order.RequiereValidacion) return BadRequest(new { Message = "La orden especificada no es una orden directa que requiera validación." });
            if (order.Validada) return BadRequest(new { Message = "Esta orden directa ya fue validada anteriormente." });

            var servicio = await _context.ServiciosClinicos.FindAsync(request.ServicioId);
            if (servicio == null) return BadRequest(new { Message = "El servicio clínico especificado no existe en el catálogo." });

            var usuario = _currentUserService.UserName ?? "Sistema";
            Guid? usuarioCargaGuid = null;
            if (Guid.TryParse(usuario, out var parsedGuid))
            {
                usuarioCargaGuid = parsedGuid;
            }

            // Validar que el AreaClinicaId existe en la base de datos si se proporciona
            if (request.AreaClinicaId.HasValue)
            {
                await _areaClinicaValidationService.ValidateAreaClinicaExistsOrThrowAsync(request.AreaClinicaId);
            }

            CuentaServicios? cuenta = null;
            if (request.CuentaId.HasValue && request.CuentaId.Value != Guid.Empty)
            {
                cuenta = await _context.CuentasServicios.Include(c => c.Detalles).Include(c => c.EstadoNav).Include(c => c.TipoIngresoNav)
                    .FirstOrDefaultAsync(c => c.Id == request.CuentaId.Value);
                if (cuenta == null) return NotFound(new { Message = "La cuenta especificada no existe." });
                if (cuenta.EstadoNav?.Nombre != EstadoConstants.Abierta) return BadRequest(new { Message = "La cuenta seleccionada no está abierta." });
            }
            else
            {
                // Solo reutilizar cuenta si es de tipo acumulativo (Hospitalizacion/Emergencia) y coincide con el Tipo de Ingreso solicitado
                var targetTipo = request.TipoIngreso ?? EstadoConstants.Particular;
                if (targetTipo == EstadoConstants.Hospitalizacion || targetTipo == EstadoConstants.Emergencia || targetTipo == EstadoConstants.UCI)
                {
                    cuenta = await _context.CuentasServicios.Include(c => c.Detalles).Include(c => c.EstadoNav).Include(c => c.TipoIngresoNav)
                        .FirstOrDefaultAsync(c => c.PacienteId == order.PacienteId 
                                               && c.EstadoNav.Nombre == EstadoConstants.Abierta 
                                               && c.TipoIngresoNav.Nombre == targetTipo);
                }

                if (cuenta == null)
                {
                    // Crear nueva cuenta si no hay una reutilizable
                    cuenta = new CuentaServicios(order.PacienteId, targetTipo, request.ConvenioId, null, null, null, usuarioCargaGuid);
                    _context.CuentasServicios.Add(cuenta);
                }
            }

            // Registrar el servicio en la cuenta
            var precio = request.Precio ?? servicio.PrecioBase;
            var honorario = request.Honorario ?? servicio.HonorarioBase;

            var detalle = cuenta.AgregarServicio(
                servicio.Id,
                servicio.Descripcion,
                new ServicioItemPrecios(precio, honorario, 1),
                new DetalleServicioConfig(
                    UsuarioCargaId: usuarioCargaGuid,
                    LegacyMappingId: servicio.LegacyMappingId,
                    AreaClinicaId: request.AreaClinicaId, // Usar el AreaClinicaId del request
                    TipoServicioTexto: order.TipoServicio
                )
            );

            // Sincronizar el nombre del estudio de la orden con la descripción del catálogo oficial
            order.Estudio = servicio.Descripcion;

            // Asignar el médico solicitante al detalle para cálculo de honorarios
            var medicoId = request.MedicoSolicitanteId ?? order.MedicoSolicitanteId;
            var medicoNombre = request.MedicoSolicitanteNombre;

            if (medicoId.HasValue)
            {
                decimal? honorarioConfigurado = null;
                detalle.AsignarMedicoResponsable(medicoId.Value, honorarioConfigurado);

                if (string.IsNullOrEmpty(medicoNombre))
                {
                    var mObj = await _context.Medicos.FindAsync(medicoId.Value);
                    medicoNombre = mObj?.Nombre;
                }

                // Registrar en log de asignación de honorario
                _context.LogsAsignacionHonorario.Add(new LogAsignacionHonorario(
                    detalle.Id,
                    servicio.Descripcion,
                    HonorarioConstants.AccionAsignacionManual,
                    new MedicoCambioAuditInfo(null, null, medicoId.Value, medicoNombre),
                    _currentUserService.UserId,
                    "Asignado en validación de orden directa por el administrador"
                ));
            }

            // Actualizar estado de la orden
            order.Validada = true;
            order.ValidadorPor = usuario;
            order.FechaValidacion = DateTime.UtcNow;
            order.CuentaId = cuenta.Id; // Vincular la orden a la cuenta procesada
            order.DetalleServicioId = detalle.Id;

            await _context.SaveChangesAsync(default);

            return Ok(new { 
                Message = "Orden directa validada y cargada a cuenta con éxito.",
                CuentaId = cuenta.Id,
                DetalleId = detalle.Id
            });
        }

        [HttpPost("{id}/informe")]
        public async Task<IActionResult> GuardarInforme(int id, [FromBody] UpdateInformeRequest request)
        {
            if (request == null) return BadRequest(new { Message = "Datos inválidos." });

            var order = await _context.OrdenesImagenes.FindAsync(id);
            if (order == null) return NotFound(new { Message = MsgOrdenNoEncontrada });

            if (!order.RequiereInforme && string.IsNullOrWhiteSpace(order.Informe))
            {
                return BadRequest(new
                {
                    Message = "Este estudio fue facturado SIN INFORME. Debe cargarse el servicio de Informe Médico en Facturación o en la cuenta del paciente antes de redactar el informe."
                });
            }

            order.Informe = request.Informe;

            await _context.SaveChangesAsync(default);

            // Broadcast real vía SignalR
            var patientData = await _context.PacientesAdmision.AsNoTracking()
                .Where(p => p.Id == order.PacienteId)
                .Select(p => new { p.CedulaPasaporte, NombreCompleto = p.NombreCorto })
                .FirstOrDefaultAsync();

            await _hubContext.Clients.All.SendAsync(EventReceiveTicketUpdate, new {
                orderId = order.Id,
                status = order.Estado.ToString(),
                patientName = patientData?.NombreCompleto ?? "N/A",
                patientCedula = patientData?.CedulaPasaporte ?? "N/A",
                servicioNombre = order.Estudio,
                tipoServicio = order.TipoServicio,
                fechaCreacion = order.FechaCreacion,
                informe = order.Informe,
                requiereInforme = order.RequiereInforme
            });

            return Ok(new { Message = "Informe guardado con éxito." });
        }
    }

    public class CreateDirectOrderRequest
    {
        public Guid PacienteId { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public List<string> Estudios { get; set; } = new List<string>();
        public string TipoServicio { get; set; } = string.Empty; // RX o TOMO
        public bool RequiereInforme { get; set; }
    }

    public class ValidateDirectOrderRequest
    {
        public Guid? CuentaId { get; set; }
        public Guid ServicioId { get; set; }
        public decimal? Precio { get; set; }
        public decimal? Honorario { get; set; }
        public string? TipoIngreso { get; set; } // Particular, Seguro, etc.
        public int? ConvenioId { get; set; }
        public Guid? MedicoSolicitanteId { get; set; }
        public string? MedicoSolicitanteNombre { get; set; }
        public Guid? AreaClinicaId { get; set; } // ID del área clínica (cama) donde se realiza el servicio
    }

    public class UpdateInformeRequest
    {
        public string? Informe { get; set; }
    }

    public class ImagingOrderSummaryDto
    {
        public int Id { get; set; }
        public int OrderId { get; set; }
        public Guid CuentaId { get; set; }
        public Guid? DetalleServicioId { get; set; }
        public Guid PacienteId { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string Estudio { get; set; } = string.Empty;
        public string TipoServicio { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public DateTime FechaCreacion { get; set; }
        public string? ProcesadoPor { get; set; }
        public DateTime? FechaProcesado { get; set; }
        public bool EsDirecta { get; set; }
        public bool RequiereValidacion { get; set; }
        public bool Validada { get; set; }
        public string? ValidadorPor { get; set; }
        public DateTime? FechaValidacion { get; set; }
        public Guid? MedicoSolicitanteId { get; set; }
        public string? Informe { get; set; }
        public string? LinkInforme { get; set; }
        public string? ObservacionesMedico { get; set; }
        public Guid? MedicoInterpreteId { get; set; }
        public bool RequiereInforme { get; set; }
    }
}
