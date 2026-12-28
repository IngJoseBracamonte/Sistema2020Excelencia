using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CloseAccountCommandHandler : IRequestHandler<CloseAccountCommand, CloseAccountResult>
    {
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(500);

        private readonly IApplicationDbContext _context;
        private readonly ILegacyLabRepository _legacyRepository;
        private readonly ICajaAdministrativaRepository _cajaRepository;
        private readonly IBillingRepository _billingRepository;
        private readonly ILegacyErrorReportingService _logger;
        public ILegacyErrorReportingService Logger => _logger;
        private readonly IOrdenExternaService _ordenExternaService;
        private readonly ICurrentUserService _currentUserService;
        private readonly INotificationService? _notificationService;
        private readonly ICajaTurnoResolverService? _turnoResolver;

        public CloseAccountCommandHandler(
            IApplicationDbContext context,
            ILegacyLabRepository legacyRepository,
            ICajaAdministrativaRepository cajaRepository,
            IBillingRepository billingRepository,
            ILegacyErrorReportingService logger,
            IOrdenExternaService ordenExternaService,
            ICurrentUserService currentUserService,
            INotificationService? notificationService = null,
            ICajaTurnoResolverService? turnoResolver = null)
        {
            _context = context;
            _legacyRepository = legacyRepository;
            _cajaRepository = cajaRepository;
            _billingRepository = billingRepository;
            _currentUserService = currentUserService;
            _logger = logger;
            _ordenExternaService = ordenExternaService;
            _notificationService = notificationService;
            _turnoResolver = turnoResolver;
        }

        public async Task<CloseAccountResult> Handle(CloseAccountCommand request, CancellationToken cancellationToken)
        {
            _logger.LogTrace($"[CLOSE-ACCOUNT] Iniciando proceso para Cuenta: {request.CuentaId}");

            // ✅ Incluimos TipoServicioNav para evitar NullReferenceException
            var cuenta = await _context.CuentasServicios
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.TipoServicioNav)
                .FirstOrDefaultAsync(c => c.Id == request.CuentaId, cancellationToken);

            if (cuenta == null) throw new KeyNotFoundException("Cuenta no encontrada.");
            if (cuenta.EstadoId != EstadoCuentaConstants.AbiertaId) throw new InvalidOperationException("La cuenta ya ha sido procesada.");

            List<CuentaServicios> accountsToBill;
            if (request.Consolidar)
            {
                var rootId = cuenta.CuentaPrincipalId ?? cuenta.Id;
                var allChainAccounts = await _context.CuentasServicios
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.TipoServicioNav)
                    .Where(c => c.Id == rootId || c.CuentaPrincipalId == rootId)
                    .ToListAsync(cancellationToken);

                var billedAccountIds = await _context.RecibosFactura
                    .Where(rf => rf.CuentaServicioId != request.CuentaId)
                    .Select(rf => rf.CuentaServicioId)
                    .ToListAsync(cancellationToken);

                var arAccountIds = await _context.CuentasPorCobrar
                    .Where(ar => ar.CuentaServicioId != request.CuentaId)
                    .Select(ar => ar.CuentaServicioId)
                    .ToListAsync(cancellationToken);

                accountsToBill = allChainAccounts
                    .Where(c => !billedAccountIds.Contains(c.Id) && !arAccountIds.Contains(c.Id))
                    .ToList();
            }
            else
            {
                accountsToBill = new List<CuentaServicios> { cuenta };
            }

            CajaDiaria caja;
            if (_turnoResolver != null)
            {
                if (!_currentUserService.UserId.HasValue || _currentUserService.UserId.Value == Guid.Empty)
                    throw new UnauthorizedAccessException("Se requiere un usuario autenticado para facturar y cobrar en su turno.");

                caja = await _turnoResolver.ObtenerOCrearTurnoVigenteAsync(
                    _currentUserService.UserId.Value,
                    _currentUserService.UserName ?? request.UsuarioCajero,
                    null,
                    cancellationToken);
            }
            else
            {
                var usuarioCajaId = _currentUserService.UserId?.ToString() ?? request.UsuarioId;
                var cajaExistente = await _cajaRepository.ObtenerCajaAbiertaPorUsuarioAsync(usuarioCajaId, cancellationToken);
                if (cajaExistente != null)
                {
                    caja = cajaExistente;
                }
                else
                {
                    caja = new CajaDiaria(0m, 0m, usuarioCajaId, _currentUserService.UserName ?? request.UsuarioCajero);
                    await _cajaRepository.AgregarCajaAsync(caja, cancellationToken);
                }
            }

            var metodosPagoCatalog = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            decimal totalCuenta = accountsToBill.Sum(c => c.CalcularTotal());
            decimal totalPagado = 0;

            var listaPagosValidados = new List<(DetallePagoDto Pago, CatalogoMetodoPago MetodoPago, decimal Equivalente, decimal Tasa)>();

            foreach (var p in request.Pagos)
            {
                var metodoPagoEntidad = metodosPagoCatalog.FirstOrDefault(m => m.Valor == p.MetodoPago || m.Nombre == p.MetodoPago);
                if (metodoPagoEntidad == null)
                {
                    throw new InvalidOperationException($"El método de pago '{p.MetodoPago}' no está activo o no existe.");
                }

                decimal equivalenteBase = p.EquivalenteAbonadoBase;
                decimal tasaAplicada = 1m;

                if (metodoPagoEntidad.GrupoMoneda == 1)
                {
                    tasaAplicada = 1m;
                    equivalenteBase = p.MontoAbonadoMoneda;
                }
                else if (metodoPagoEntidad.GrupoMoneda == 2)
                {
                    tasaAplicada = request.TasaCambio;
                    if (tasaAplicada <= 0) throw new InvalidOperationException("La tasa de cambio del día debe ser mayor a cero para pagos en Bolívares.");
                    equivalenteBase = Math.Round(p.MontoAbonadoMoneda / tasaAplicada, 2);
                }

                totalPagado += equivalenteBase;
                listaPagosValidados.Add((p, metodoPagoEntidad, equivalenteBase, tasaAplicada));
            }

            bool esCuentaClinicaEstancia = cuenta.TipoIngresoId == TipoIngresoConstants.EmergenciaId ||
                                           cuenta.TipoIngresoId == TipoIngresoConstants.HospitalizacionId ||
                                           cuenta.TipoIngresoId == TipoIngresoConstants.UciId ||
                                           cuenta.AreaClinicaId.HasValue;

            var ultimoReciboPrevio = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.CuentaServicioId == cuenta.Id && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .OrderByDescending(r => r.FechaEmision)
                .Select(r => new { r.Id, r.TotalFacturadoUSD })
                .FirstOrDefaultAsync(cancellationToken);

            ReciboFactura? recibo = null;
            if (listaPagosValidados.Count > 0 || ultimoReciboPrevio == null)
            {
                decimal montoVueltoUSD = Math.Max(0, totalPagado - totalCuenta);
                var numeroComprobante = await GenerarSiguienteNumeroComprobanteAsync(cancellationToken);
                var montosRecibo = new ReciboFacturaMontos(request.TasaCambio, totalCuenta, montoVueltoUSD);
                recibo = new ReciboFactura(cuenta.Id, cuenta.PacienteId, caja.Id, montosRecibo, EstadoConstants.Borrador, numeroComprobante);

                foreach (var item in listaPagosValidados)
                {
                    recibo.AgregarDetallePago(item.MetodoPago.Valor, item.MetodoPago.Id, item.Pago.ReferenciaBancaria, item.Pago.MontoAbonadoMoneda, item.Equivalente, item.Tasa, _currentUserService.UserId);
                }
            }

            CuentaPorCobrar? ar = null;
            var existe = await _context.CuentasServicios
                .AsNoTracking()
                .AnyAsync(c => c.Id == request.CuentaId && c.EstadoId == EstadoCuentaConstants.AbiertaId, cancellationToken);

            if (!existe)
            {
                throw new InvalidOperationException("La cuenta no existe o ya fue procesada.");
            }

            Guid reciboIdActual = recibo?.Id ?? Guid.Empty;
            var totalPagadoPrevio = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.CuentaServicioId == cuenta.Id && r.Id != reciboIdActual && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .SelectMany(r => r.DetallesPago)
                .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

            decimal totalPagadoAcumulado = totalPagadoPrevio + totalPagado;

            var arExistente = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(c => c.CuentaServicioId == cuenta.Id, cancellationToken);

            if (arExistente != null)
            {
                arExistente.SincronizarMontos(totalCuenta, totalPagadoAcumulado);
                if (!arExistente.ConvenioTasaFijaId.HasValue)
                {
                    var tasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                        _context,
                        cuenta.ConvenioId,
                        cancellationToken,
                        tasaCambioDiaOverride: request.TasaCambio,
                        autoCongelarPdvsa: false);
                    if (tasaFijaId.HasValue)
                    {
                        arExistente.AsignarConvenioTasaFija(tasaFijaId);
                    }
                }
                arExistente.ActualizarMetadataDocumentos(
                    request.QuienAutorizo,
                    request.DoctorProcedimiento,
                    request.InformacionAdicional,
                    request.DiasLiquidar,
                    request.Cuotas,
                    request.FechaCompromiso,
                    request.FechaVencimiento);
                if (cuenta.ConvenioId == null)
                {
                    arExistente.MarcarComoAuditada(_currentUserService.UserId);
                }
                ar = arExistente;
            }
            else if (totalPagadoAcumulado < (totalCuenta - 0.005m))
            {
                var tasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                    _context,
                    cuenta.ConvenioId,
                    cancellationToken,
                    tasaCambioDiaOverride: request.TasaCambio,
                    autoCongelarPdvsa: true);
                ar = new CuentaPorCobrar(cuenta.Id, cuenta.PacienteId, totalCuenta, totalPagadoAcumulado, tasaFijaId);
                ar.ActualizarMetadataDocumentos(
                    request.QuienAutorizo,
                    request.DoctorProcedimiento,
                    request.InformacionAdicional,
                    request.DiasLiquidar,
                    request.Cuotas,
                    request.FechaCompromiso,
                    request.FechaVencimiento);
                if (cuenta.ConvenioId == null)
                {
                    ar.MarcarComoAuditada(_currentUserService.UserId);
                }
                _context.CuentasPorCobrar.Add(ar);
            }

            // 3FN: filtrar por TipoServicioId (FK al catálogo) con fallback a la navegación
            // para no depender de que TipoServicioNav esté cargada en memoria.
            var itemsLab = accountsToBill
                .SelectMany(c => c.Detalles)
                .Where(d => d.TipoServicioId == TipoServicioConstants.Laboratorio
                         || (d.TipoServicioNav != null && EstadoConstants.EsLaboratorio(d.TipoServicioNav.Nombre)))
                .ToList();

            bool debeCerrarCuenta;
            if (request.MantenerCuentaAbierta)
            {
                debeCerrarCuenta = false;
            }
            else if (esCuentaClinicaEstancia)
            {
                debeCerrarCuenta = (request.ConfirmarEgresoDefinitivo || request.CerrarConSaldoPendiente)
                                   && (totalPagadoAcumulado >= (totalCuenta - 0.005m) || request.CerrarConSaldoPendiente);
            }
            else
            {
                debeCerrarCuenta = totalPagadoAcumulado >= (totalCuenta - 0.005m) || request.CerrarConSaldoPendiente;
            }

            if (debeCerrarCuenta)
            {
                foreach (var acc in accountsToBill)
                {
                    acc.Facturar();
                    if (acc.Id == request.CuentaId)
                    {
                        acc.RegistrarDestinoEgreso(request.DestinoPaciente, request.PersonalRelevo);
                    }
                    string? dest = acc.Id == request.CuentaId ? request.DestinoPaciente : null;
                    string? relevo = acc.Id == request.CuentaId ? request.PersonalRelevo : null;
                    await _billingRepository.ForzarCierreCuentaAsync(acc.Id, DateTime.UtcNow, dest, relevo, cancellationToken);
                }
            }
            else
            {
                _logger.LogTrace($"[CLOSE-ACCOUNT] Abono registrado exitosamente. La cuenta {request.CuentaId} permanece ABIERTA.");
            }

            // ✅ CORREGIDO: Llamada al constructor con los parámetros y tipos correctos
            bool esTrasladoClinico = request.DestinoPaciente == "Hospitalización (Piso)" ||
                                     request.DestinoPaciente == "Quirófano" ||
                                     request.DestinoPaciente == "UCI";

            if (debeCerrarCuenta && esTrasladoClinico)
            {
                Guid parentCuentaId = cuenta.CuentaPrincipalId ?? cuenta.Id;
                var nuevaCuenta = new CuentaServicios(
                    pacienteId: cuenta.PacienteId,
                    tipoIngreso: EstadoConstants.Hospitalizacion,
                    convenioId: cuenta.ConvenioId,
                    areaClinicaId: null,
                    subAreaClinica: request.DestinoPaciente,
                    medicoId: cuenta.MedicoId,
                    usuarioCargaId: _currentUserService.UserId
                );

                nuevaCuenta.VincularCuentaPrincipal(parentCuentaId);
                await _context.CuentasServicios.AddAsync(nuevaCuenta, cancellationToken);
            }
            else if (debeCerrarCuenta && !esTrasladoClinico && _context.AreasClinicas != null)
            {
                var areaIdsALiberar = accountsToBill
                    .SelectMany(a => new[] { a.AreaClinicaId, a.CamaRetenidaId })
                    .Where(id => id.HasValue)
                    .Select(id => id!.Value)
                    .Distinct()
                    .ToList();

                if (areaIdsALiberar.Count > 0)
                {
                    var areas = await _context.AreasClinicas
                        .Where(a => areaIdsALiberar.Contains(a.Id))
                        .ToListAsync(cancellationToken);

                    foreach (var area in areas)
                    {
                        area.Liberar();
                    }
                }
            }

            if (recibo != null)
            {
                _context.RecibosFactura.Add(recibo);
            }
            await _context.SaveChangesAsync(cancellationToken);

            if (_notificationService != null && ar != null)
            {
                try
                {
                    await _notificationService.BroadcastARBalanceUpdateAsync(
                        new ARBalanceUpdateNotificationDto(
                            ar.Id,
                            ar.CuentaServicioId,
                            ar.MontoTotalBase,
                            ar.MontoPagadoBase,
                            ar.SaldoPendienteBase,
                            ar.Estado,
                            _currentUserService.UserId
                        ),
                        cancellationToken
                    );
                }
                catch
                {
                    // Notificación en tiempo real protegida para no interrumpir la transacción de cierre
                }
            }

            if (itemsLab.Any())
            {
                _logger.LogTrace($"[CLOSE-ACCOUNT] Procesando {itemsLab.Count} ítems de Laboratorio para Legado.");
                var legacyOrderId = await ProcessLegacyOrder(cuenta, itemsLab, cancellationToken);
                if (legacyOrderId > 0)
                {
                    cuenta.AsignarLegacyOrder(legacyOrderId);
                    await _billingRepository.ActualizarCuentaAsync(cuenta, cancellationToken);
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }

            var itemsImaging = accountsToBill.SelectMany(c => c.Detalles).ToList();
            await ProcessImagingOrders(cuenta.PacienteId, itemsImaging, cancellationToken);

            _logger.LogTrace($"[CLOSE-ACCOUNT] Cuenta cerrada exitosamente: {cuenta.Id}");

            return new CloseAccountResult
            {
                ReciboId = recibo?.Id ?? ultimoReciboPrevio?.Id ?? Guid.Empty,
                CuentaId = cuenta.Id,
                CuentaPorCobrarId = ar?.Id,
                TotalUsd = recibo?.TotalFacturadoUSD ?? totalCuenta,
                SincronizacionLegacyExitosa = true,
                Mensaje = debeCerrarCuenta
                    ? "Cuenta cerrada y sincronizada exitosamente."
                    : "Abono registrado exitosamente. La cuenta permanece ABIERTA."
            };
        }

        private async Task<int> ProcessLegacyOrder(CuentaServicios cuenta, List<DetalleServicioCuenta> labItems, CancellationToken ct)
        {
            _logger.LogTrace($"[LEGACY-SYNC] === INICIO ProcessLegacyOrder para CuentaId: {cuenta.Id} ===");

            var paciente = await _context.PacientesAdmision
                .FirstOrDefaultAsync(p => p.Id == cuenta.PacienteId, ct);

            if (paciente == null)
            {
                _logger.LogTrace($"[LEGACY-SYNC] ABORTADO: No se encontró el paciente nativo {cuenta.PacienteId}");
                return 0;
            }

            _logger.LogTrace($"[LEGACY-SYNC] Paciente encontrado: {paciente.CedulaPasaporte} | NombreCorto: {paciente.NombreCorto} | IdLegacy: {paciente.IdPacienteLegacy}");

            if (!paciente.IdPacienteLegacy.HasValue || paciente.IdPacienteLegacy.Value == 0)
            {
                _logger.LogTrace($"[LEGACY-SYNC] JIT: El paciente {paciente.CedulaPasaporte} {paciente.NombreCorto} no tiene ID Legacy. Intentando Onboarding...");

                var existinLegacy = await _legacyRepository.GetPatientByCedulaAsync(paciente.CedulaPasaporte, ct);
                if (existinLegacy != null)
                {
                    paciente.VincularLegacy(existinLegacy.IdPersona);
                    _logger.LogTrace($"[LEGACY-SYNC] JIT: Paciente encontrado en Legacy (ID: {existinLegacy.IdPersona}). Vinculando...");
                }
                else
                {
                    _logger.LogTrace($"[LEGACY-SYNC] JIT: No existe en Legacy. Creando nuevo registro...");
                    var legacyPatient = new DatosPersonalesLegacy
                    {
                        Cedula = paciente.CedulaPasaporte,
                        Nombre = paciente.NombreCorto,
                        Apellidos = "",
                        Sexo = "M",
                        Fecha = DateTime.Now.AddYears(-20).ToString("yyyy-MM-dd"),
                        Celular = paciente.TelefonoContact ?? "",
                        Telefono = "",
                        Correo = "",
                        TipoCorreo = "@gmail.com",
                        CodigoCelular = "0414",
                        CodigoTelefono = "0212"
                    };
                    int newId = await _legacyRepository.CreatePatientLegacyAsync(legacyPatient, ct);
                    if (newId > 0)
                    {
                        paciente.VincularLegacy(newId);
                        _logger.LogTrace($"[LEGACY-SYNC] JIT: Paciente creado exitosamente en Legacy (ID: {newId})");
                    }
                    else
                    {
                        _logger.LogTrace($"[LEGACY-SYNC] ERROR: Falló la creación del paciente en Legacy.");
                        return 0;
                    }
                }

                await _context.SaveChangesAsync(ct);
            }

            int legacyId = paciente.IdPacienteLegacy!.Value;
            _logger.LogTrace($"[LEGACY-SYNC] LegacyId resuelto: {legacyId}");

            _logger.LogTrace($"[LEGACY-SYNC] Total detalles en cuenta: {labItems.Count}");
            foreach (var d in labItems)
            {
                var tipoNombre = d.TipoServicioNav?.Nombre ?? string.Empty;
                _logger.LogTrace($"[LEGACY-SYNC]   -> Detalle: '{d.Descripcion}' | TipoServicio: '{tipoNombre}' | EsLab: {EstadoConstants.EsLaboratorio(tipoNombre)} | LegacyMappingId: '{d.LegacyMappingId}'");
            }

            if (!labItems.Any())
            {
                _logger.LogTrace($"[LEGACY-SYNC] ABORTADO: No hay ítems de laboratorio después del filtro EsLaboratorio");
                return 0;
            }

            var perfilesFacturados = new List<PerfilesFacturadosLegacy>();
            foreach (var item in labItems)
            {
                string? mappingId = item.LegacyMappingId;
                _logger.LogTrace($"[LEGACY-SYNC] Item Lab: '{item.Descripcion}' | MappingId raw: '{mappingId}'");

                if (string.IsNullOrEmpty(mappingId) && item.Descripcion.Contains(EstadoConstants.PrefixLab))
                {
                    var match = Regex.Match(item.Descripcion, $@"{Regex.Escape(EstadoConstants.PrefixLab)}(\d+)", RegexOptions.None, RegexTimeout);
                    if (match.Success)
                    {
                        mappingId = match.Groups[1].Value;
                        _logger.LogTrace($"[LEGACY-SYNC] Self-Healing: extraído mappingId='{mappingId}' vía Regex desde descripción");
                    }
                }

                if (!string.IsNullOrEmpty(mappingId) && int.TryParse(mappingId, out int idPerfil))
                {
                    perfilesFacturados.Add(new PerfilesFacturadosLegacy
                    {
                        IdOrden = 0,
                        IdPersona = legacyId,
                        IdPerfil = idPerfil,
                        PrecioPerfil = item.Precio * item.Cantidad
                    });
                    _logger.LogTrace($"[LEGACY-SYNC] Perfil agregado: IdPerfil={idPerfil}, Precio={item.Precio * item.Cantidad}");
                }
                else
                {
                    _logger.LogTrace($"[LEGACY-SYNC] DESCARTADO: mappingId='{mappingId}' no es un int válido");
                }
            }

            if (!perfilesFacturados.Any())
            {
                _logger.LogTrace($"[LEGACY-SYNC] ABORTADO: No se generaron perfiles facturados válidos. La orden NO se creará.");
                return 0;
            }

            _logger.LogTrace($"[LEGACY-SYNC] Generando orden con {perfilesFacturados.Count} perfiles para paciente legacy {legacyId}...");

            var orden = new OrdenLegacy
            {
                IdPersona = legacyId,
                IDConvenio = cuenta.ConvenioId ?? 1,
                Fecha = DateTime.Now,
                HoraIngreso = DateTime.Now.ToString("HH:mm:ss"),
                PrecioF = perfilesFacturados.Sum(p => p.PrecioPerfil)
            };

            var idOrden = await _legacyRepository.GenerarOrdenLaboratorioAsync(orden, perfilesFacturados, new List<ResultadosPacienteLegacy>(), ct);
            _logger.LogTrace($"[LEGACY-SYNC] === FIN ProcessLegacyOrder - Orden generada exitosamente (ID: {idOrden}) ===");
            return idOrden;
        }

        private async Task ProcessImagingOrders(Guid patientId, List<DetalleServicioCuenta> detalles, CancellationToken ct)
        {
            var items = detalles
                .Where(d => d.TipoServicioId == TipoServicioConstants.RX 
                         || d.TipoServicioId == TipoServicioConstants.Tomo
                         || (d.TipoServicioNav != null && (d.TipoServicioNav.Nombre == EstadoConstants.RX || d.TipoServicioNav.Nombre == EstadoConstants.TOMO)))
                .ToList();

            if (!items.Any()) return;

            var paciente = await _context.PacientesAdmision.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId, ct);
            string nombrePaciente = paciente?.NombreCompleto ?? "Paciente Desconocido";

            var informeServiceIds = new HashSet<Guid>();
            if (_context.ServiciosClinicos != null)
            {
                var allServiceIds = detalles
                    .Where(d => d.ServicioId != Guid.Empty)
                    .Select(d => d.ServicioId)
                    .Distinct()
                    .ToList();

                if (allServiceIds.Any())
                {
                    var infIds = await _context.ServiciosClinicos.AsNoTracking()
                        .Where(s => allServiceIds.Contains(s.Id)
                                 && (s.EsServicioInforme
                                     || s.TipoServicioId == TipoServicioConstants.Informe
                                     || s.TipoServicio == TipoServicioConstants.InformeString
                                     || s.Codigo == "S006"))
                        .Select(s => s.Id)
                        .ToListAsync(ct);

                    foreach (var id in infIds) informeServiceIds.Add(id);
                }
            }

            bool EsDetalleInforme(DetalleServicioCuenta d) =>
                d.TipoServicioId == TipoServicioConstants.Informe
                || (d.TipoServicioNav != null && d.TipoServicioNav.Nombre == TipoServicioConstants.InformeString)
                || (d.ServicioId != Guid.Empty && informeServiceIds.Contains(d.ServicioId));

            var consumedInformeIds = new HashSet<Guid>();
            // Reservar primero los informes que ya tienen vínculo explícito DetallePadreId con algún estudio de la cuenta
            var explicitlyLinkedParentIds = detalles
                .Where(d => d.DetallePadreId.HasValue)
                .Select(d => d.Id)
                .ToHashSet();

            foreach (var item in items)
            {
                // Vinculación Inteligente de Informe (DB-Driven, 1 a 1):
                // 1. Consultar el catálogo para verificar si el estudio tiene ServicioInformeId
                Guid? servicioInformeId = null;
                if (item.ServicioId != Guid.Empty && _context.ServiciosClinicos != null)
                {
                    var catalogoSvc = await _context.ServiciosClinicos.AsNoTracking()
                        .FirstOrDefaultAsync(s => s.Id == item.ServicioId, ct);
                    if (catalogoSvc != null)
                    {
                        servicioInformeId = catalogoSvc.ServicioInformeId;
                    }
                }

                // 2. Priorizar el detalle de Informe vinculado explícitamente por DetallePadreId
                var informeDetail = detalles.FirstOrDefault(d =>
                    !consumedInformeIds.Contains(d.Id)
                    && d.DetallePadreId == item.Id);

                // 3. Si no hay vínculo explícito, tomar un informe disponible en la misma cuenta que no esté reservado para otro estudio
                if (informeDetail == null)
                {
                    informeDetail = detalles.FirstOrDefault(d =>
                        d.Id != item.Id
                        && d.CuentaServicioId == item.CuentaServicioId
                        && !consumedInformeIds.Contains(d.Id)
                        && !explicitlyLinkedParentIds.Contains(d.Id)
                        && ((servicioInformeId.HasValue && d.ServicioId == servicioInformeId.Value) || EsDetalleInforme(d)));
                }

                if (informeDetail != null)
                {
                    consumedInformeIds.Add(informeDetail.Id);
                }

                bool tieneInformeVinculado = informeDetail != null;
                bool requiereInforme = item.MedicoResponsableId.HasValue || tieneInformeVinculado;

                // El médico intérprete se toma del detalle del estudio o del informe asociado
                var medicoInterpreteId = item.MedicoResponsableId ?? informeDetail?.MedicoResponsableId;

                bool esRx = item.TipoServicioId == TipoServicioConstants.RX 
                         || (item.TipoServicioNav != null && item.TipoServicioNav.Nombre == EstadoConstants.RX);

                if (esRx)
                {
                    await _ordenExternaService.EnviarOrdenRXAsync(item.CuentaServicioId, patientId, item.Descripcion, nombrePaciente, ct, requiereInforme, medicoInterpreteId, item.Id);
                }
                else
                {
                    await _ordenExternaService.EnviarOrdenTomoAsync(item.CuentaServicioId, patientId, item.Descripcion, nombrePaciente, ct, requiereInforme, medicoInterpreteId, item.Id);
                }
            }
        }

        private async Task<string> GenerarSiguienteNumeroComprobanteAsync(CancellationToken cancellationToken)
        {
            var prefix = DateTime.Now.ToString("ddMMyy");
            var count = await _context.RecibosFactura
                .Where(r => r.NumeroComprobante != null && r.NumeroComprobante.StartsWith(prefix + "-"))
                .CountAsync(cancellationToken);
            return $"{prefix}-{(count + 1):D2}";
        }
    }
}