using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.WebAPI.Infrastructure;

namespace SistemaSatHospitalario.WebAPI.Controllers;

/// <summary>
/// Consultas locales del asistente. Estas rutas devuelven información sensible
/// directamente al navegador autenticado y nunca se invocan desde el gateway LLM.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin,Administrador")]
[EnableRateLimiting("fixed")]
public sealed class ChatAssistantDataController : ControllerBase
{
    private const int MaxInvoiceMatches = 20;
    private const int MaxProductSearchResults = 20;
    private const int MaxConsultationDays = 366;

    private readonly IApplicationDbContext _context;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IUserResolverService _userResolver;
    private readonly ChatAssistantAuditService _audit;
    private readonly ILogger<ChatAssistantDataController> _logger;

    public ChatAssistantDataController(
        IApplicationDbContext context,
        IDateTimeProvider dateTimeProvider,
        IUserResolverService userResolver,
        ChatAssistantAuditService audit,
        ILogger<ChatAssistantDataController> logger)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _dateTimeProvider = dateTimeProvider ?? throw new ArgumentNullException(nameof(dateTimeProvider));
        _userResolver = userResolver ?? throw new ArgumentNullException(nameof(userResolver));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    [HttpGet("server-date")]
    public IActionResult GetServerDate()
    {
        SetNoStore();
        return Ok(new
        {
            fechaServidor = _dateTimeProvider.HospitalNow.Date.ToString("yyyy-MM-dd"),
            zonaHoraria = "America/Caracas (UTC-04:00)"
        });
    }

    [HttpGet("summary")]
    [Produces("application/json")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string module,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken)
    {
        SetNoStore();

        var normalizedModule = module?.Trim().ToLowerInvariant();
        if (normalizedModule is not ("pacientes" or "enfermeria" or "inventario" or "cxc"))
        {
            return BadRequest(new
            {
                message = "El módulo solicitado no está habilitado para consultas del asistente."
            });
        }

        var todayUtc = _dateTimeProvider.TodayUtc.Date;
        var startDate = (fromDate ?? todayUtc.AddDays(-30)).Date;
        var endDate = (toDate ?? todayUtc).Date;

        if (endDate < startDate || (endDate - startDate).TotalDays > MaxConsultationDays)
        {
            return BadRequest(new
            {
                message = "El período debe ser válido y no puede superar 366 días."
            });
        }

        var endExclusive = endDate.AddDays(1);
        _logger.LogInformation(
            "Chat assistant requested an aggregate module summary. Module: {Module}; From: {FromDate}; To: {ToDate}; User: {User}.",
            normalizedModule,
            startDate,
            endDate,
            User.Identity?.Name ?? "unknown");

        return normalizedModule switch
        {
            "pacientes" => await GetPatientSummaryAsync(startDate, endDate, endExclusive, cancellationToken),
            "enfermeria" => await GetNursingSummaryAsync(startDate, endDate, endExclusive, cancellationToken),
            "inventario" => await GetInventorySummaryAsync(cancellationToken),
            "cxc" => await GetReceivablesSummaryAsync(cancellationToken),
            _ => BadRequest()
        };
    }

    /// <summary>
    /// Busca un paciente y entrega su facturación/estancia en una fecha local.
    /// La cédula y el resultado nunca se incorporan al historial de Groq/Cloudflare.
    /// </summary>
    [HttpGet("facturacion-paciente")]
    public async Task<IActionResult> GetPatientBillingByDay(
        [FromQuery] string cedula,
        [FromQuery] DateTime fecha,
        CancellationToken cancellationToken)
    {
        SetNoStore();

        var normalizedId = NormalizeDocument(cedula);
        if (normalizedId.Length is < 5 or > 18)
            return BadRequest(new { message = "Indica una cédula o pasaporte válido." });

        if (!TryValidateOperationalDate(fecha, out var localDate, out var dateError))
            return BadRequest(new { message = dateError });

        var possibleIds = new[]
        {
            normalizedId,
            "V" + normalizedId,
            "E" + normalizedId,
            "J" + normalizedId,
            "P" + normalizedId,
            "G" + normalizedId
        };

        var patients = await _context.PacientesAdmision
            .AsNoTracking()
            .Where(patient => possibleIds.Contains(
                patient.CedulaPasaporte
                    .Replace("-", "")
                    .Replace(" ", "")
                    .Replace(".", "")
                    .ToUpper()))
            .Take(2)
            .ToListAsync(cancellationToken);

        if (patients.Count == 0)
        {
            if (!await AuditAsync("CHAT_QUERY_PATIENT_BILLING", null, localDate, localDate, 0, false, "paciente", cancellationToken))
                return AuditUnavailable();

            return Ok(new
            {
                encontrado = false,
                fecha = localDate.ToString("yyyy-MM-dd"),
                cuentas = Array.Empty<object>(),
                mensaje = "No se encontró un paciente con esa identificación."
            });
        }

        if (patients.Count > 1)
        {
            if (!await AuditAsync("CHAT_QUERY_PATIENT_BILLING", null, localDate, localDate, patients.Count, false, "paciente-ambiguo", cancellationToken))
                return AuditUnavailable();

            return Conflict(new
            {
                encontrado = false,
                ambiguo = true,
                mensaje = "La identificación coincide con más de un registro. Revisa el dato en Admisión."
            });
        }

        var patient = patients[0];
        var (startUtc, endUtc) = GetUtcRangeForVenezuelaDay(localDate);

        var accounts = await _context.CuentasServicios
            .AsNoTracking()
            .Include(account => account.TipoIngresoNav)
            .Include(account => account.EstadoNav)
            .Include(account => account.Convenio)
            .Include(account => account.ResponsableIngreso)
            .Where(account =>
                account.PacienteId == patient.Id &&
                account.EstadoId != EstadoCuentaConstants.AnuladaId &&
                (
                    (account.FechaCarga < endUtc &&
                     (!account.FechaCierre.HasValue || account.FechaCierre.Value >= startUtc)) ||
                    _context.DetallesServicioCuenta.Any(detail =>
                        detail.CuentaServicioId == account.Id &&
                        detail.FechaCarga >= startUtc &&
                        detail.FechaCarga < endUtc) ||
                    _context.RecibosFactura.Any(receipt =>
                        receipt.CuentaServicioId == account.Id &&
                        (receipt.EstadoFiscalNav == null || receipt.EstadoFiscalNav.Nombre != EstadoConstants.Anulada) &&
                        (
                            (receipt.FechaEmision >= startUtc && receipt.FechaEmision < endUtc) ||
                            receipt.DetallesPago.Any(payment =>
                                !payment.Anulado &&
                                payment.FechaPago >= startUtc &&
                                payment.FechaPago < endUtc)
                        ))
                ))
            .OrderByDescending(account => account.FechaCarga)
            .ToListAsync(cancellationToken);

        if (accounts.Count == 0)
        {
            if (!await AuditAsync("CHAT_QUERY_PATIENT_BILLING", new[] { patient.Id }, localDate, localDate, 0, true, "paciente", cancellationToken))
                return AuditUnavailable();

            return Ok(new
            {
                encontrado = true,
                paciente = new
                {
                    pacienteId = patient.Id,
                    cedula = patient.CedulaPasaporte,
                    nombreCompleto = patient.NombreCompleto,
                    telefono = patient.TelefonoContact
                },
                fecha = localDate.ToString("yyyy-MM-dd"),
                cuentas = Array.Empty<object>(),
                mensaje = "No hay cuentas activas ni actividad de facturación para el paciente en esa fecha."
            });
        }

        var accountIds = accounts.Select(account => account.Id).ToList();
        var details = await _context.DetallesServicioCuenta
            .AsNoTracking()
            .Include(detail => detail.TipoServicioNav)
            .Include(detail => detail.MedicosResponsables)
            .Where(detail => accountIds.Contains(detail.CuentaServicioId))
            .OrderBy(detail => detail.FechaCarga)
            .ToListAsync(cancellationToken);

        var receipts = await _context.RecibosFactura
            .AsNoTracking()
            .Include(receipt => receipt.EstadoFiscalNav)
            .Include(receipt => receipt.DetallesPago)
            .Where(receipt =>
                accountIds.Contains(receipt.CuentaServicioId) &&
                (receipt.EstadoFiscalNav == null || receipt.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
            .OrderBy(receipt => receipt.FechaEmision)
            .ToListAsync(cancellationToken);

        var areaIds = accounts
            .Where(account => account.AreaClinicaId.HasValue)
            .Select(account => account.AreaClinicaId!.Value)
            .Distinct()
            .ToList();
        var areas = areaIds.Count == 0
            ? new Dictionary<Guid, AreaClinica>()
            : await _context.AreasClinicas
                .AsNoTracking()
                .Include(area => area.Sede)
                .Where(area => areaIds.Contains(area.Id))
                .ToDictionaryAsync(area => area.Id, cancellationToken);

        var doctorIds = GetResponsibleDoctorIds(details);
        var doctors = doctorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _context.Medicos
                .AsNoTracking()
                .Where(doctor => doctorIds.Contains(doctor.Id))
                .ToDictionaryAsync(doctor => doctor.Id, doctor => doctor.Nombre, cancellationToken);

        var detailsByAccount = details.GroupBy(detail => detail.CuentaServicioId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var receiptsByAccount = receipts.GroupBy(receipt => receipt.CuentaServicioId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var accountResults = accounts.Select(account =>
        {
            var accountDetails = detailsByAccount.GetValueOrDefault(account.Id) ?? new List<DetalleServicioCuenta>();
            var dayDetails = accountDetails
                .Where(detail => detail.FechaCarga >= startUtc && detail.FechaCarga < endUtc)
                .OrderBy(detail => detail.FechaCarga)
                .ToList();

            var accountReceipts = receiptsByAccount.GetValueOrDefault(account.Id) ?? new List<ReciboFactura>();
            var dayReceipts = accountReceipts
                .Where(receipt => receipt.FechaEmision >= startUtc && receipt.FechaEmision < endUtc)
                .ToList();

            var isActive = account.EstadoId == EstadoCuentaConstants.AbiertaId && !account.FechaCierre.HasValue;
            var admissionLocal = VenezuelaTimeHelper.ToVenezuelaTime(account.FechaCarga);
            var dischargeLocal = account.FechaCierre.HasValue
                ? VenezuelaTimeHelper.ToVenezuelaTime(account.FechaCierre.Value)
                : (DateTime?)null;
            var estanciaHasta = dischargeLocal?.Date ?? localDate.Date;
            var stayDays = Math.Max(1, (estanciaHasta - admissionLocal.Date).Days + 1);

            string location;
            if (account.AreaClinicaId.HasValue && areas.TryGetValue(account.AreaClinicaId.Value, out var area))
            {
                var siteName = area.Sede?.Nombre ?? "Sede no identificada";
                var areaName = area.Nombre;
                location = string.IsNullOrWhiteSpace(account.SubAreaClinica)
                    ? $"{siteName} · {areaName}"
                    : $"{siteName} · {areaName} · {account.SubAreaClinica}";
            }
            else
            {
                location = "Ambulatorio / Consulta Externa";
            }

            var incomeType = account.TipoIngresoNav?.Nombre ?? "No especificado";
            var paymentMode = account.ConvenioId.HasValue && account.Convenio is not null
                ? $"CONVENIO: {account.Convenio.Nombre}"
                : "PARTICULAR";

            var responsible = incomeType.Contains("seguro", StringComparison.OrdinalIgnoreCase)
                ? account.ResponsableIngreso
                : null;

            var totalAccumulated = accountDetails.Sum(detail => detail.ObtenerSubtotal());
            var totalPaid = accountReceipts.Sum(receipt =>
                receipt.DetallesPago.Where(payment => !payment.Anulado)
                    .Sum(payment => payment.EquivalenteAbonadoBase));

            return new
            {
                cuentaServicioId = account.Id,
                estadoId = account.EstadoId,
                estaActivo = isActive,
                estado = isActive
                    ? "ACTIVO (En curso)"
                    : account.EstadoId == EstadoCuentaConstants.FacturadaId
                        ? "DADO DE ALTA / FACTURADA"
                        : account.EstadoNav?.Nombre ?? "CERRADA",
                fechaIngreso = admissionLocal.ToString("yyyy-MM-dd HH:mm"),
                fechaAlta = dischargeLocal?.ToString("yyyy-MM-dd HH:mm"),
                diasEstancia = stayDays,
                tipoIngreso = incomeType,
                ubicacion = location,
                esConvenio = account.ConvenioId.HasValue,
                modalidadPago = paymentMode,
                titularResponsable = responsible is null ? null : new
                {
                    nombre = responsible.NombresApellidos,
                    cedula = responsible.CedulaPasaporte,
                    parentesco = responsible.Parentesco
                },
                totalFacturadoDiaUsd = Math.Round(dayDetails.Sum(detail => detail.ObtenerSubtotal()), 2),
                totalAcumuladoCuentaUsd = Math.Round(totalAccumulated, 2),
                totalPagadoCuentaUsd = Math.Round(totalPaid, 2),
                saldoPendienteUsd = Math.Round(Math.Max(0m, totalAccumulated - totalPaid), 2),
                itemsTotalesCuenta = accountDetails.Count,
                itemsDelDia = dayDetails.Select(detail => new
                {
                    hora = VenezuelaTimeHelper.ToVenezuelaTime(detail.FechaCarga).ToString("HH:mm"),
                    descripcion = detail.Descripcion,
                    tipoServicio = detail.TipoServicioNav?.Nombre ?? detail.TipoServicioId.ToString(),
                    cantidad = detail.Cantidad,
                    precioUnitarioUsd = detail.Precio,
                    honorarioUsd = detail.Honorario * detail.Cantidad,
                    subtotalUsd = detail.ObtenerSubtotal(),
                    medicoResponsable = ResolveResponsibleDoctorNames(detail, doctors)
                }).ToList(),
                recibosDelDia = dayReceipts.Select(receipt => new
                {
                    numeroRecibo = receipt.NumeroRecibo,
                    numeroComprobante = receipt.NumeroComprobante,
                    fechaEmision = VenezuelaTimeHelper.ToVenezuelaTime(receipt.FechaEmision).ToString("yyyy-MM-dd HH:mm"),
                    totalFacturadoUsd = receipt.TotalFacturadoUSD
                }).ToList()
            };
        }).ToList();

        if (!await AuditAsync("CHAT_QUERY_PATIENT_BILLING", new[] { patient.Id }, localDate, localDate, accountResults.Count, true, "paciente", cancellationToken))
            return AuditUnavailable();

        return Ok(new
        {
            encontrado = true,
            paciente = new
            {
                pacienteId = patient.Id,
                cedula = patient.CedulaPasaporte,
                nombreCompleto = patient.NombreCompleto,
                telefono = patient.TelefonoContact
            },
            fecha = localDate.ToString("yyyy-MM-dd"),
            cuentas = accountResults
        });
    }

    /// <summary>Buscador local de insumos: el texto nunca pasa por el modelo.</summary>
    [HttpGet("buscar-insumos")]
    public async Task<IActionResult> SearchInventoryItems(
        [FromQuery] string q,
        CancellationToken cancellationToken)
    {
        SetNoStore();

        var search = q?.Trim();
        if (string.IsNullOrWhiteSpace(search) || search.Length < 2 || search.Length > 80)
            return BadRequest(new { message = "Escribe al menos 2 caracteres para buscar un insumo." });

        var results = await _context.Insumos
            .AsNoTracking()
            .Include(item => item.UnidadMedidaNav)
            .Where(item => !item.IsDeleted &&
                           (item.Codigo.Contains(search) || item.Nombre.Contains(search)))
            .OrderBy(item => item.Codigo)
            .Take(MaxProductSearchResults)
            .Select(item => new
            {
                id = item.Id,
                codigo = item.Codigo,
                nombre = item.Nombre,
                unidadMedida = item.UnidadMedidaNav.Nombre,
                simbolo = item.UnidadMedidaNav.Simbolo
            })
            .ToListAsync(cancellationToken);

        return Ok(results);
    }

    /// <summary>
    /// Reconstruye existencias y movimientos de un insumo en un día operativo.
    /// Los datos de pacientes en facturacionesProducto solo vuelven al navegador autenticado.
    /// </summary>
    [HttpGet("inventario-producto-dia")]
    public async Task<IActionResult> GetInventoryProductDay(
        [FromQuery] Guid insumoId,
        [FromQuery] DateTime fecha,
        [FromQuery] Guid? sedeId,
        CancellationToken cancellationToken)
    {
        SetNoStore();

        if (insumoId == Guid.Empty)
            return BadRequest(new { message = "Selecciona un insumo válido." });

        if (sedeId == Guid.Empty)
            sedeId = null;

        if (!TryValidateOperationalDate(fecha, out var localDate, out var dateError))
            return BadRequest(new { message = dateError });

        var item = await _context.Insumos
            .AsNoTracking()
            .Include(inventoryItem => inventoryItem.UnidadMedidaNav)
            .FirstOrDefaultAsync(inventoryItem => inventoryItem.Id == insumoId && !inventoryItem.IsDeleted, cancellationToken);

        if (item is null)
            return NotFound(new { message = "El insumo no existe o está inactivo." });

        var (startUtc, endUtc) = GetUtcRangeForVenezuelaDay(localDate);
        var stocksQuery = _context.StocksSedes.AsNoTracking().Where(stock => stock.InsumoId == insumoId);
        var movementsQuery = _context.MovimientosInsumo
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movement => movement.InsumoId == insumoId);

        if (sedeId.HasValue)
        {
            stocksQuery = stocksQuery.Where(stock => stock.SedeId == sedeId.Value);
            movementsQuery = movementsQuery.Where(movement => movement.SedeId == sedeId.Value);
        }

        var currentStock = await stocksQuery.SumAsync(stock => (decimal?)stock.StockActual, cancellationToken) ?? 0m;
        var movementsFromDay = await movementsQuery
            .Where(movement => movement.Fecha >= startUtc)
            .Include(movement => movement.Sede)
            .Include(movement => movement.UnidadMedidaNav)
            .Include(movement => movement.OrdenCompra)
                .ThenInclude(order => order!.Proveedor)
            .OrderBy(movement => movement.Fecha)
            .ToListAsync(cancellationToken);

        // El stock actual incluye todos los movimientos desde el inicio. Restar la variación
        // desde el día consultado reconstruye el saldo de apertura sin inventar saldos.
        var netMovementAfterStart = movementsFromDay.Sum(movement =>
            movement.EsEntrada()
                ? Math.Abs(movement.CantidadBase)
                : -Math.Abs(movement.CantidadBase));
        var openingBalance = currentStock - netMovementAfterStart;

        var dayMovements = movementsFromDay
            .Where(movement => movement.Fecha >= startUtc && movement.Fecha < endUtc)
            .OrderBy(movement => movement.Fecha)
            .ToList();

        var entryMovements = dayMovements.Where(movement => movement.EsEntrada()).ToList();
        var exitMovements = dayMovements.Where(movement => !movement.EsEntrada()).ToList();
        var totalEntries = entryMovements.Sum(movement => Math.Abs(movement.CantidadBase));
        var totalExits = exitMovements.Sum(movement => Math.Abs(movement.CantidadBase));
        var closingBalance = openingBalance + totalEntries - totalExits;

        var consumptions = await _context.ConsumosServiciosRealizados
            .AsNoTracking()
            .Include(consumption => consumption.DetalleServicioCuenta)
                .ThenInclude(detail => detail.CuentaServicio)
                    .ThenInclude(account => account.Paciente)
            .Include(consumption => consumption.DetalleServicioCuenta)
                .ThenInclude(detail => detail.CuentaServicio)
                    .ThenInclude(account => account.TipoIngresoNav)
            .Include(consumption => consumption.DetalleServicioCuenta)
                .ThenInclude(detail => detail.CuentaServicio)
                    .ThenInclude(account => account.AreaClinica)
                        .ThenInclude(area => area!.Sede)
            .Where(consumption =>
                consumption.InsumoId == insumoId &&
                (!sedeId.HasValue || consumption.DetalleServicioCuenta.CuentaServicio.AreaClinica != null &&
                 consumption.DetalleServicioCuenta.CuentaServicio.AreaClinica.SedeId == sedeId.Value) &&
                consumption.FechaConsumo >= startUtc &&
                consumption.FechaConsumo < endUtc &&
                consumption.DetalleServicioCuenta.CuentaServicio.EstadoId != EstadoCuentaConstants.AnuladaId)
            .OrderBy(consumption => consumption.FechaConsumo)
            .ToListAsync(cancellationToken);

        var factureRows = consumptions.Select(consumption => new
        {
            hora = VenezuelaTimeHelper.ToVenezuelaTime(consumption.FechaConsumo).ToString("HH:mm"),
            pacienteNombre = consumption.DetalleServicioCuenta.CuentaServicio.Paciente.NombreCorto,
            pacienteCedula = consumption.DetalleServicioCuenta.CuentaServicio.Paciente.CedulaPasaporte,
            tipoIngreso = consumption.DetalleServicioCuenta.CuentaServicio.TipoIngresoNav.Nombre,
            sede = consumption.DetalleServicioCuenta.CuentaServicio.AreaClinica?.Sede?.Nombre,
            servicioDescripcion = consumption.DetalleServicioCuenta.Descripcion,
            cantidadConsumidaBase = consumption.CantidadConsumidaBase,
            unidadMedida = item.UnidadMedidaNav.Nombre,
            costoTotalUsd = consumption.CostoTotalUSD
        }).ToList();

        if (!await AuditAsync(
                "CHAT_QUERY_PRODUCT_DAY",
                new[] { insumoId }.Concat(sedeId.HasValue ? new[] { sedeId.Value } : Array.Empty<Guid>()),
                localDate,
                localDate,
                dayMovements.Count + factureRows.Count,
                true,
                "producto",
                cancellationToken))
            return AuditUnavailable();

        var movementUserIds = dayMovements
            .Where(movement => movement.UsuarioIdentityId.HasValue)
            .Select(movement => movement.UsuarioIdentityId!.Value)
            .Distinct()
            .ToList();
        var movementUserNames = await _userResolver.GetDisplayNameMapAsync(movementUserIds, cancellationToken);

        var movements = dayMovements.Select(movement =>
        {
            var entry = movement.EsEntrada();
            var order = movement.OrdenCompra;
            return new
            {
                movimientoId = movement.Id,
                hora = VenezuelaTimeHelper.ToVenezuelaTime(movement.Fecha).ToString("HH:mm"),
                tipoMovimiento = movement.TipoMovimiento.ToString(),
                cantidad = Math.Abs(movement.CantidadBase),
                cantidadFirmada = entry ? Math.Abs(movement.CantidadBase) : -Math.Abs(movement.CantidadBase),
                unidadMedida = movement.UnidadMedidaNav?.Nombre ?? item.UnidadMedidaNav.Nombre,
                sede = movement.Sede?.Nombre ?? "Sede no identificada",
                usuario = movement.UsuarioIdentityId.HasValue &&
                          movementUserNames.TryGetValue(movement.UsuarioIdentityId.Value, out var userName)
                    ? userName
                    : "Sistema",
                motivo = movement.Motivo,
                numeroFactura = order?.NumeroFactura,
                proveedor = order?.Proveedor?.RazonSocial
            };
        }).ToList();

        return Ok(new
        {
            insumo = new
            {
                id = item.Id,
                codigo = item.Codigo,
                nombre = item.Nombre,
                unidadMedida = item.UnidadMedidaNav.Nombre
            },
            fecha = localDate.ToString("yyyy-MM-dd"),
            sedeId,
            saldoInicialDia = openingBalance,
            totalEntradasDia = totalEntries,
            totalSalidasDia = totalExits,
            saldoFinalDia = closingBalance,
            totalUnidadesFacturadas = consumptions.Sum(consumption => consumption.CantidadConsumidaBase),
            costoTotalFacturadoUsd = Math.Round(consumptions.Sum(consumption => consumption.CostoTotalUSD), 2),
            entradas = movements.Where(movement => movement.cantidadFirmada > 0).ToList(),
            salidas = movements.Where(movement => movement.cantidadFirmada < 0).ToList(),
            facturacionesProducto = factureRows,
            notaSaldo = "El saldo inicial se reconstruye desde stock actual y movimientos registrados desde la fecha consultada. Verifica ajustes físicos no registrados en Kardex."
        });
    }

    /// <summary>
    /// Busca recibos/facturas de pacientes y facturas de compra por número.
    /// Cuando hay coincidencias múltiples, devuelve solo opciones para desambiguar.
    /// </summary>
    [HttpGet("items-factura")]
    public async Task<IActionResult> GetInvoiceItems(
        [FromQuery] string numero,
        [FromQuery] string tipo = "auto",
        [FromQuery] Guid? documentoId = null,
        CancellationToken cancellationToken = default)
    {
        SetNoStore();

        var number = numero?.Trim();
        var documentType = tipo?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(number) || number.Length > 80)
            return BadRequest(new { message = "Indica un número de factura o recibo válido." });

        if (documentType is not ("auto" or "paciente" or "compra"))
            return BadRequest(new { message = "El tipo debe ser auto, paciente o compra." });

        var patientReceipts = new List<ReciboFactura>();
        var purchaseOrders = new List<OrdenCompraInventario>();

        if (documentType is "auto" or "paciente")
        {
            var receiptQuery = _context.RecibosFactura
                .AsNoTracking()
                .Include(receipt => receipt.EstadoFiscalNav)
                .Include(receipt => receipt.CuentaServicio)
                    .ThenInclude(account => account.Paciente)
                .Include(receipt => receipt.CuentaServicio)
                    .ThenInclude(account => account.TipoIngresoNav)
                .Include(receipt => receipt.CuentaServicio)
                    .ThenInclude(account => account.Convenio)
                .Where(receipt =>
                    receipt.EstadoFiscalNav == null ||
                    receipt.EstadoFiscalNav.Nombre != EstadoConstants.Anulada);

            if (documentoId.HasValue)
                receiptQuery = receiptQuery.Where(receipt => receipt.Id == documentoId.Value);

            var candidates = await receiptQuery
                .Where(receipt =>
                    receipt.NumeroRecibo.Contains(number) ||
                    (receipt.NumeroComprobante != null && receipt.NumeroComprobante.Contains(number)))
                .OrderBy(receipt => receipt.NumeroRecibo == number || receipt.NumeroComprobante == number ? 0 : 1)
                .ThenByDescending(receipt => receipt.FechaEmision)
                .Take(MaxInvoiceMatches)
                .ToListAsync(cancellationToken);
            patientReceipts = PreferExactReceiptMatches(candidates, number);
        }

        if (documentType is "auto" or "compra")
        {
            var orderQuery = _context.OrdenesCompraInventario
                .AsNoTracking()
                .Include(order => order.Proveedor)
                .Include(order => order.Pagos)
                .AsQueryable();

            if (documentoId.HasValue)
                orderQuery = orderQuery.Where(order => order.Id == documentoId.Value);

            var candidates = await orderQuery
                .Where(order => order.NumeroFactura.Contains(number))
                .OrderBy(order => order.NumeroFactura == number ? 0 : 1)
                .ThenByDescending(order => order.FechaEmision)
                .Take(MaxInvoiceMatches)
                .ToListAsync(cancellationToken);
            purchaseOrders = PreferExactPurchaseMatches(candidates, number);
        }

        var hasExactMatch =
            patientReceipts.Any(receipt =>
                string.Equals(receipt.NumeroRecibo, number, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(receipt.NumeroComprobante, number, StringComparison.OrdinalIgnoreCase)) ||
            purchaseOrders.Any(order =>
                string.Equals(order.NumeroFactura, number, StringComparison.OrdinalIgnoreCase));

        if (hasExactMatch)
        {
            patientReceipts = patientReceipts.Where(receipt =>
                string.Equals(receipt.NumeroRecibo, number, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(receipt.NumeroComprobante, number, StringComparison.OrdinalIgnoreCase)).ToList();
            purchaseOrders = purchaseOrders.Where(order =>
                string.Equals(order.NumeroFactura, number, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var resultCount = patientReceipts.Count + purchaseOrders.Count;
        var invoiceResourceIds = patientReceipts.Select(receipt => receipt.Id)
            .Concat(purchaseOrders.Select(order => order.Id))
            .ToArray();
        if (!await AuditAsync(
                "CHAT_QUERY_INVOICE_ITEMS",
                invoiceResourceIds,
                null,
                null,
                resultCount,
                resultCount > 0,
                documentType,
                cancellationToken))
            return AuditUnavailable();

        if (resultCount == 0)
        {
            return Ok(new
            {
                encontrado = false,
                coincidencias = Array.Empty<object>(),
                documento = (object?)null,
                mensaje = "No se encontró una factura o recibo con ese número."
            });
        }

        if (resultCount > 1 && !documentoId.HasValue)
        {
            var options = patientReceipts.Select(receipt => (object)new
            {
                id = receipt.Id,
                tipo = "paciente",
                numero = receipt.NumeroRecibo,
                numeroComprobante = receipt.NumeroComprobante,
                fecha = VenezuelaTimeHelper.ToVenezuelaTime(receipt.FechaEmision).ToString("yyyy-MM-dd HH:mm"),
                tercero = receipt.CuentaServicio?.Paciente?.NombreCorto ?? "Paciente no disponible",
                estado = receipt.EstadoFiscalNav?.Nombre ?? "Sin estado fiscal",
                totalUsd = receipt.TotalFacturadoUSD
            }).Concat(purchaseOrders.Select(order => (object)new
            {
                id = order.Id,
                tipo = "compra",
                numero = order.NumeroFactura,
                numeroComprobante = (string?)null,
                fecha = VenezuelaTimeHelper.ToVenezuelaTime(order.FechaEmision).ToString("yyyy-MM-dd HH:mm"),
                tercero = order.Proveedor?.RazonSocial ?? "Proveedor no disponible",
                estado = order.Anulada ? "Anulada" : order.Estado,
                totalUsd = order.MontoTotalFacturaUSD
            })).ToList();

            return Ok(new
            {
                encontrado = true,
                requiereSeleccion = true,
                coincidencias = options,
                documento = (object?)null,
                mensaje = "Se encontraron varios documentos. Selecciona el documento exacto para ver sus ítems."
            });
        }

        if (patientReceipts.Count == 1 && purchaseOrders.Count == 0)
        {
            var receipt = patientReceipts[0];
            var details = await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Include(detail => detail.TipoServicioNav)
                .Include(detail => detail.MedicosResponsables)
                .Where(detail => detail.CuentaServicioId == receipt.CuentaServicioId)
                .OrderBy(detail => detail.FechaCarga)
                .ToListAsync(cancellationToken);

            var doctorIds = GetResponsibleDoctorIds(details);
            var doctorMap = doctorIds.Count == 0
                ? new Dictionary<Guid, string>()
                : await _context.Medicos.AsNoTracking()
                    .Where(doctor => doctorIds.Contains(doctor.Id))
                    .ToDictionaryAsync(doctor => doctor.Id, doctor => doctor.Nombre, cancellationToken);

            var account = receipt.CuentaServicio;
            return Ok(new
            {
                encontrado = true,
                requiereSeleccion = false,
                documento = new
                {
                    id = receipt.Id,
                    tipo = "paciente",
                    origen = "Factura / Recibo de paciente",
                    numeroRecibo = receipt.NumeroRecibo,
                    numeroComprobante = receipt.NumeroComprobante,
                    fechaEmision = VenezuelaTimeHelper.ToVenezuelaTime(receipt.FechaEmision).ToString("yyyy-MM-dd HH:mm"),
                    estadoFiscal = receipt.EstadoFiscalNav?.Nombre ?? "Sin estado fiscal",
                    paciente = account?.Paciente?.NombreCorto,
                    cedula = account?.Paciente?.CedulaPasaporte,
                    tipoIngreso = account?.TipoIngresoNav?.Nombre ?? "No especificado",
                    convenio = account?.Convenio?.Nombre,
                    totalFacturadoUsd = receipt.TotalFacturadoUSD,
                    items = details.Select(detail => new
                    {
                        descripcion = detail.Descripcion,
                        tipoServicio = detail.TipoServicioNav?.Nombre ?? detail.TipoServicioId.ToString(),
                        cantidad = detail.Cantidad,
                        precioUnitarioUsd = detail.Precio,
                        honorarioUsd = detail.Honorario * detail.Cantidad,
                        subtotalUsd = detail.ObtenerSubtotal(),
                        medicoResponsable = ResolveResponsibleDoctorNames(detail, doctorMap)
                    }).ToList()
                }
            });
        }

        if (purchaseOrders.Count == 1 && patientReceipts.Count == 0)
        {
            var order = purchaseOrders[0];
            var movements = await _context.MovimientosInsumo
                .AsNoTracking()
                .Include(movement => movement.Insumo)
                    .ThenInclude(item => item.UnidadMedidaNav)
                .Include(movement => movement.UnidadMedidaNav)
                .Include(movement => movement.Sede)
                .Where(movement =>
                    movement.OrdenCompraId == order.Id &&
                    movement.TipoMovimiento == TipoMovimientoInsumo.Ingreso)
                .OrderBy(movement => movement.Fecha)
                .ToListAsync(cancellationToken);

            return Ok(new
            {
                encontrado = true,
                requiereSeleccion = false,
                documento = new
                {
                    id = order.Id,
                    tipo = "compra",
                    origen = "Factura de compra / Cuentas por pagar",
                    numeroFactura = order.NumeroFactura,
                    fechaEmision = VenezuelaTimeHelper.ToVenezuelaTime(order.FechaEmision).ToString("yyyy-MM-dd HH:mm"),
                    proveedor = order.Proveedor?.RazonSocial,
                    rifProveedor = order.Proveedor?.RIF,
                    estado = order.Anulada ? "Anulada" : order.Estado,
                    totalFacturaUsd = order.MontoTotalFacturaUSD,
                    totalAbonadoUsd = order.TotalAbonadoUSD,
                    saldoPendienteUsd = order.SaldoPendienteUSD,
                    totalNetoPagarUsd = order.MontoTotalUSD,
                    montoIvaUsd = order.MontoIvaUSD,
                    montoRetenidoUsd = order.MontoIvaRetenidoUSD,
                    items = movements.Select(movement => new
                    {
                        insumoId = movement.InsumoId,
                        codigo = movement.Insumo.Codigo,
                        producto = movement.Insumo.Nombre,
                        cantidadRecibida = Math.Abs(movement.CantidadBase),
                        unidad = movement.UnidadMedidaNav?.Nombre ?? movement.Insumo.UnidadMedidaNav.Nombre,
                        almacenSede = movement.Sede.Nombre,
                        costoUnitarioReferenciaUsd = movement.Insumo.CostoUnitarioBaseUSD,
                        fechaRecepcion = VenezuelaTimeHelper.ToVenezuelaTime(movement.Fecha).ToString("yyyy-MM-dd HH:mm"),
                        referenciaCosto = "El movimiento de inventario no conserva costo unitario histórico; se muestra el costo base vigente del catálogo."
                    }).ToList(),
                    notaCostos = "El Kardex conserva cantidades y trazabilidad de la orden, pero no almacena el costo histórico por línea. El costo mostrado es el costo vigente del catálogo y no debe interpretarse como costo exacto de la factura."
                }
            });
        }

        return Ok(new
        {
            encontrado = true,
            requiereSeleccion = true,
            coincidencias = Array.Empty<object>(),
            documento = (object?)null,
            mensaje = "No fue posible resolver el documento seleccionado."
        });
    }

    /// <summary>Consulta local del médico activo para poblar el Stepper sin pasar por IA.</summary>
    [HttpGet("medicos")]
    public async Task<IActionResult> GetActiveDoctors(CancellationToken cancellationToken)
    {
        SetNoStore();
        var doctors = await _context.Medicos
            .AsNoTracking()
            .Where(doctor => doctor.Activo)
            .OrderBy(doctor => doctor.Nombre)
            .Select(doctor => new
            {
                id = doctor.Id,
                nombre = doctor.Nombre,
                especialidad = doctor.Especialidad.Nombre,
                honorarioBaseUsd = doctor.HonorarioBase
            })
            .ToListAsync(cancellationToken);

        return Ok(doctors);
    }

    /// <summary>
    /// Detalle de citas y servicios con honorario para un médico/rango de fechas.
    /// Incluye datos personales solo en la respuesta local de esta API administrativa.
    /// </summary>
    [HttpGet("consultas-medico")]
    public async Task<IActionResult> GetDoctorConsultations(
        [FromQuery] Guid medicoId,
        [FromQuery] DateTime fechaDesde,
        [FromQuery] DateTime fechaHasta,
        CancellationToken cancellationToken)
    {
        SetNoStore();

        if (medicoId == Guid.Empty)
            return BadRequest(new { message = "Selecciona un médico válido." });

        if (!TryValidateDateRange(fechaDesde, fechaHasta, out var startLocal, out var endLocal, out var dateError))
            return BadRequest(new { message = dateError });

        var doctor = await _context.Medicos
            .AsNoTracking()
            .Include(item => item.Especialidad)
            .FirstOrDefaultAsync(item => item.Id == medicoId, cancellationToken);

        if (doctor is null)
            return NotFound(new { message = "No se encontró el médico seleccionado." });

        var (startUtc, _) = GetUtcRangeForVenezuelaDay(startLocal);
        var (_, endExclusiveUtc) = GetUtcRangeForVenezuelaDay(endLocal);
        var appointments = await _context.CitasMedicas
            .AsNoTracking()
            .Include(appointment => appointment.CuentaServicio)
                .ThenInclude(account => account.Paciente)
            .Include(appointment => appointment.CuentaServicio)
                .ThenInclude(account => account.TipoIngresoNav)
            .Include(appointment => appointment.CuentaServicio)
                .ThenInclude(account => account.Convenio)
            .Include(appointment => appointment.EstadoNav)
            .Where(appointment =>
                appointment.MedicoId == medicoId &&
                appointment.HoraPautada >= startUtc &&
                appointment.HoraPautada < endExclusiveUtc &&
                appointment.CuentaServicio.EstadoId != EstadoCuentaConstants.AnuladaId)
            .OrderBy(appointment => appointment.HoraPautada)
            .ThenBy(appointment => appointment.FechaRegistro)
            .ToListAsync(cancellationToken);

        var accountIds = appointments.Select(appointment => appointment.CuentaServicioId).Distinct().ToList();
        var candidateDetails = accountIds.Count == 0
            ? new List<DetalleServicioCuenta>()
            : await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Include(detail => detail.MedicosResponsables)
                .Where(detail =>
                    accountIds.Contains(detail.CuentaServicioId) &&
                    (detail.TipoServicioId == TipoServicioConstants.Medico ||
                     detail.MedicoResponsableId == medicoId ||
                     detail.MedicosResponsables.Any(responsible => responsible.MedicoId == medicoId)))
                .OrderBy(detail => detail.FechaCarga)
                .ToListAsync(cancellationToken);

        var claimedDetailIds = new HashSet<Guid>();
        var consultationRows = new List<object>();
        decimal attendedFees = 0m;
        decimal pendingFees = 0m;
        decimal billedClinic = 0m;
        var attendedCount = 0;
        var pendingCount = 0;
        var cancelledCount = 0;
        var turn = 0;

        foreach (var appointment in appointments)
        {
            turn++;
            var candidates = candidateDetails
                .Where(detail => detail.CuentaServicioId == appointment.CuentaServicioId &&
                                 !claimedDetailIds.Contains(detail.Id))
                .ToList();

            var allocatedDetail = candidates.FirstOrDefault(detail =>
                detail.MedicosResponsables.Any(responsible =>
                    responsible.MedicoId == medicoId && responsible.MontoHonorario > 0m));
            var directDetail = allocatedDetail ?? candidates.FirstOrDefault(detail => detail.MedicoResponsableId == medicoId);
            var generalDetail = directDetail ?? candidates.FirstOrDefault(detail =>
                detail.TipoServicioId == TipoServicioConstants.Medico &&
                !detail.MedicoResponsableId.HasValue &&
                !detail.MedicosResponsables.Any());
            var matchedDetail = generalDetail;

            if (matchedDetail is not null)
                claimedDetailIds.Add(matchedDetail.Id);

            var multiDoctorHonorarium = allocatedDetail?.MedicosResponsables
                .Where(responsible => responsible.MedicoId == medicoId)
                .Sum(responsible => responsible.MontoHonorario) ?? 0m;
            var detailHonorarium = matchedDetail?.Honorario ?? 0m;
            var honorariumOrigin = multiDoctorHonorarium > 0m
                ? "Asignado en cuenta"
                : detailHonorarium > 0m
                    ? "Honorario del detalle"
                    : "Base del médico";
            var honorarium = multiDoctorHonorarium > 0m
                ? multiDoctorHonorarium
                : detailHonorarium > 0m
                    ? detailHonorarium * (matchedDetail?.Cantidad ?? 1m)
                    : doctor.HonorarioBase * (matchedDetail?.Cantidad ?? 1m);

            var stateId = appointment.EstadoId;
            var isAttended = stateId == EstadoCitaConstants.AtendidaId;
            var isCancelled = stateId == EstadoCitaConstants.CanceladaId;
            if (isAttended)
            {
                attendedCount++;
                attendedFees += honorarium;
            }
            else if (isCancelled)
            {
                cancelledCount++;
            }
            else
            {
                pendingCount++;
                pendingFees += honorarium;
            }

            var billed = matchedDetail?.ObtenerSubtotal() ?? 0m;
            billedClinic += billed;
            var account = appointment.CuentaServicio;
            var modality = account.ConvenioId.HasValue && account.Convenio is not null
                ? "CONVENIO"
                : ResolveIncomeModality(account.TipoIngresoNav?.Nombre);

            consultationRows.Add(new
            {
                id = appointment.Id,
                cuentaServicioId = appointment.CuentaServicioId,
                hora = VenezuelaTimeHelper.ToVenezuelaTime(appointment.HoraPautada).ToString("yyyy-MM-dd HH:mm"),
                turno = turn,
                estadoCita = appointment.EstadoNav?.Nombre ?? EstadoCitaConstants.ToLegacyString(stateId),
                pacienteNombre = account.Paciente.NombreCorto,
                pacienteCedula = account.Paciente.CedulaPasaporte,
                modalidadPago = modality,
                convenio = account.Convenio?.Nombre,
                servicioDescripcion = matchedDetail?.Descripcion ?? "Consulta médica",
                montoCobradoUsd = billed,
                honorarioColocadoUsd = honorarium,
                origenHonorario = honorariumOrigin
            });
        }

        // Añade servicios realizados y asignados al médico que no fueron consumidos por una cita.
        var extraDetails = await _context.DetallesServicioCuenta
            .AsNoTracking()
            .Include(detail => detail.CuentaServicio)
                .ThenInclude(account => account.Paciente)
            .Include(detail => detail.CuentaServicio)
                .ThenInclude(account => account.TipoIngresoNav)
            .Include(detail => detail.CuentaServicio)
                .ThenInclude(account => account.Convenio)
            .Include(detail => detail.MedicosResponsables)
            .Where(detail =>
                detail.Realizado &&
                detail.TipoServicioId != TipoServicioConstants.Medico &&
                detail.CuentaServicio.EstadoId != EstadoCuentaConstants.AnuladaId &&
                (detail.FechaRealizacion ?? detail.FechaCarga) >= startUtc &&
                (detail.FechaRealizacion ?? detail.FechaCarga) < endExclusiveUtc &&
                (detail.MedicoResponsableId == medicoId ||
                 detail.MedicosResponsables.Any(responsible => responsible.MedicoId == medicoId)))
            .OrderBy(detail => detail.FechaRealizacion ?? detail.FechaCarga)
            .ToListAsync(cancellationToken);

        var extraRows = extraDetails
            .Where(detail => !claimedDetailIds.Contains(detail.Id))
            .Select(detail =>
            {
                var assignedAmount = detail.MedicosResponsables
                    .Where(responsible => responsible.MedicoId == medicoId)
                    .Sum(responsible => responsible.MontoHonorario);
                var fee = assignedAmount > 0m
                    ? assignedAmount
                    : detail.Honorario > 0m
                        ? detail.Honorario * detail.Cantidad
                        : doctor.HonorarioBase * detail.Cantidad;
                var account = detail.CuentaServicio;
                billedClinic += detail.ObtenerSubtotal();
                attendedFees += fee;

                return new
                {
                    id = detail.Id,
                    cuentaServicioId = detail.CuentaServicioId,
                    hora = VenezuelaTimeHelper.ToVenezuelaTime(detail.FechaRealizacion ?? detail.FechaCarga).ToString("yyyy-MM-dd HH:mm"),
                    turno = (int?)null,
                    estadoCita = "SERVICIO REALIZADO",
                    pacienteNombre = account.Paciente.NombreCorto,
                    pacienteCedula = account.Paciente.CedulaPasaporte,
                    modalidadPago = account.ConvenioId.HasValue && account.Convenio is not null
                        ? "CONVENIO"
                        : ResolveIncomeModality(account.TipoIngresoNav?.Nombre),
                    convenio = account.Convenio?.Nombre,
                    servicioDescripcion = detail.Descripcion,
                    montoCobradoUsd = detail.ObtenerSubtotal(),
                    honorarioColocadoUsd = fee,
                    origenHonorario = assignedAmount > 0m ? "Asignado en cuenta" :
                        detail.Honorario > 0m ? "Honorario del detalle" : "Base del médico"
                };
            })
            .Cast<object>()
            .ToList();

        var allRows = consultationRows.Concat(extraRows)
            .OrderBy(row => ReadSortDate(row))
            .ToList();

        if (!await AuditAsync(
                "CHAT_QUERY_DOCTOR_CONSULTATIONS",
                new[] { medicoId },
                startLocal,
                endLocal,
                allRows.Count,
                allRows.Count > 0,
                "medico",
                cancellationToken))
            return AuditUnavailable();

        return Ok(new
        {
            medico = new
            {
                id = doctor.Id,
                nombre = doctor.Nombre,
                especialidad = doctor.Especialidad?.Nombre ?? "No especificada",
                honorarioBaseUsd = doctor.HonorarioBase
            },
            fechaDesde = startLocal.ToString("yyyy-MM-dd"),
            fechaHasta = endLocal.ToString("yyyy-MM-dd"),
            totalConsultas = appointments.Count,
            atendidas = attendedCount,
            pendientes = pendingCount,
            canceladas = cancelledCount,
            totalHonorariosAtendidasUsd = Math.Round(attendedFees, 2),
            totalHonorariosPendientesUsd = Math.Round(pendingFees, 2),
            totalFacturadoClinicaUsd = Math.Round(billedClinic, 2),
            serviciosAdicionales = extraRows.Count,
            consultas = allRows
        });
    }

    private async Task<IActionResult> GetPatientSummaryAsync(
        DateTime startDate,
        DateTime endDate,
        DateTime endExclusive,
        CancellationToken cancellationToken)
    {
        var totalPatients = await _context.PacientesAdmision
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var accountsCreatedInPeriod = await _context.CuentasServicios
            .AsNoTracking()
            .Where(account => account.FechaCarga >= startDate && account.FechaCarga < endExclusive)
            .CountAsync(cancellationToken);

        return Ok(new
        {
            module = "pacientes",
            fechaDesdeUtc = startDate.ToString("yyyy-MM-dd"),
            fechaHastaUtc = endDate.ToString("yyyy-MM-dd"),
            totalPacientesRegistrados = totalPatients,
            cuentasCreadasEnPeriodo = accountsCreatedInPeriod,
            alcance = "Indicadores agregados; no se consultan ni devuelven datos identificables."
        });
    }

    private async Task<IActionResult> GetNursingSummaryAsync(
        DateTime startDate,
        DateTime endDate,
        DateTime endExclusive,
        CancellationToken cancellationToken)
    {
        var triagesRegisteredInPeriod = await _context.TriagesEnfermeria
            .AsNoTracking()
            .Where(triage => triage.FechaRegistro >= startDate && triage.FechaRegistro < endExclusive)
            .CountAsync(cancellationToken);

        var accountsCreatedInPeriod = await _context.CuentasServicios
            .AsNoTracking()
            .Where(account => account.FechaCarga >= startDate && account.FechaCarga < endExclusive)
            .CountAsync(cancellationToken);

        var openAccounts = await _context.CuentasServicios
            .AsNoTracking()
            .Where(account => account.EstadoId == EstadoCuentaConstants.AbiertaId)
            .CountAsync(cancellationToken);

        return Ok(new
        {
            module = "enfermeria",
            fechaDesdeUtc = startDate.ToString("yyyy-MM-dd"),
            fechaHastaUtc = endDate.ToString("yyyy-MM-dd"),
            triagesRegistradosEnPeriodo = triagesRegisteredInPeriod,
            cuentasCreadasEnPeriodo = accountsCreatedInPeriod,
            cuentasAbiertasActuales = openAccounts,
            alcance = "Solo volúmenes operativos agregados; no se devuelven signos vitales, motivos de consulta ni información clínica."
        });
    }

    private async Task<IActionResult> GetInventorySummaryAsync(CancellationToken cancellationToken)
    {
        var items = await _context.Insumos
            .AsNoTracking()
            .Where(item => !item.IsDeleted)
            .Select(item => new
            {
                item.Codigo,
                item.Nombre,
                StockActual = item.StocksPorSede.Sum(stock => (decimal?)stock.StockActual) ?? 0m,
                StockMinimo = item.StocksPorSede.Sum(stock =>
                    (decimal?)(stock.StockMinimo ?? item.StockMinimo)) ?? item.StockMinimo
            })
            .ToListAsync(cancellationToken);

        var itemsWithoutStock = items.Count(item => item.StockActual <= 0m);
        var itemsBelowMinimum = items
            .Where(item => item.StockMinimo > 0m && item.StockActual < item.StockMinimo)
            .OrderBy(item => item.StockActual / item.StockMinimo)
            .Take(20)
            .Select(item => new
            {
                codigo = item.Codigo,
                nombre = item.Nombre,
                stockActual = item.StockActual,
                stockMinimo = item.StockMinimo
            })
            .ToList();

        return Ok(new
        {
            module = "inventario",
            totalInsumosActivos = items.Count,
            insumosSinExistencia = itemsWithoutStock,
            insumosBajoMinimo = items.Count(item =>
                item.StockMinimo > 0m && item.StockActual < item.StockMinimo),
            itemsBajoMinimo = itemsBelowMinimum,
            limiteListado = 20
        });
    }

    private async Task<IActionResult> GetReceivablesSummaryAsync(CancellationToken cancellationToken)
    {
        var todayUtc = _dateTimeProvider.TodayUtc.Date;

        var rawReceivables = await (
            from receivable in _context.CuentasPorCobrar.AsNoTracking()
            join serviceAccount in _context.CuentasServicios.AsNoTracking()
                on receivable.CuentaServicioId equals serviceAccount.Id
            where serviceAccount.EstadoId != EstadoCuentaConstants.AnuladaId
            select new
            {
                receivable.CuentaServicioId,
                receivable.FechaCreacion,
                receivable.MontoTotalBase,
                receivable.MontoPagadoBase,
                receivable.FechaVencimiento
            })
            .ToListAsync(cancellationToken);

        var consolidatedReceivables = rawReceivables
            .GroupBy(item => item.CuentaServicioId)
            .Select(group =>
            {
                var latest = group.OrderByDescending(item => item.FechaCreacion).First();
                var paid = group.Max(item => item.MontoPagadoBase);
                return new
                {
                    Balance = Math.Max(0m, latest.MontoTotalBase - paid),
                    DueDate = group
                        .OrderByDescending(item => item.FechaCreacion)
                        .Select(item => item.FechaVencimiento)
                        .FirstOrDefault(date => date.HasValue)
                };
            })
            .ToList();

        var pendingReceivables = consolidatedReceivables
            .Where(item => item.Balance > 0.005m)
            .ToList();
        var overdueReceivables = pendingReceivables
            .Where(item => item.DueDate.HasValue && item.DueDate.Value.Date < _dateTimeProvider.HospitalNow.Date)
            .ToList();

        return Ok(new
        {
            module = "cxc",
            fechaConsultaUtc = todayUtc.ToString("yyyy-MM-dd"),
            cuentasRegistradas = consolidatedReceivables.Count,
            cuentasConSaldoPendiente = pendingReceivables.Count,
            saldoPendienteBase = Math.Round(pendingReceivables.Sum(item => item.Balance), 2),
            cuentasVencidas = overdueReceivables.Count,
            saldoVencidoBase = Math.Round(overdueReceivables.Sum(item => item.Balance), 2),
            alcance = "Cartera consolidada y deduplicada por cuenta de servicio; no se devuelven pacientes, responsables, documentos ni movimientos individuales."
        });
    }

    private static List<Guid> GetResponsibleDoctorIds(IEnumerable<DetalleServicioCuenta> details) =>
        details
            .SelectMany(detail =>
                (detail.MedicoResponsableId.HasValue
                    ? new[] { detail.MedicoResponsableId.Value }
                    : Array.Empty<Guid>())
                .Concat(detail.MedicosResponsables.Select(responsible => responsible.MedicoId)))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

    private static string? ResolveResponsibleDoctorNames(
        DetalleServicioCuenta detail,
        IReadOnlyDictionary<Guid, string> doctorNames)
    {
        var names = new List<string>();
        if (detail.MedicoResponsableId.HasValue &&
            doctorNames.TryGetValue(detail.MedicoResponsableId.Value, out var directName))
        {
            names.Add(directName);
        }

        names.AddRange(detail.MedicosResponsables
            .Where(responsible => doctorNames.ContainsKey(responsible.MedicoId))
            .Select(responsible => doctorNames[responsible.MedicoId]));

        var distinctNames = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return distinctNames.Count == 0 ? null : string.Join(", ", distinctNames);
    }

    private Task<bool> AuditAsync(
        string actionType,
        IEnumerable<Guid>? resourceIds,
        DateTime? dateFrom,
        DateTime? dateTo,
        int resultCount,
        bool found,
        string? resourceKind,
        CancellationToken cancellationToken) =>
        _audit.RecordAsync(
            User,
            HttpContext,
            actionType,
            resourceIds,
            dateFrom?.ToString("yyyy-MM-dd"),
            dateTo?.ToString("yyyy-MM-dd"),
            resultCount,
            found,
            resourceKind,
            cancellationToken);

    private ObjectResult AuditUnavailable() =>
        StatusCode(StatusCodes.Status503ServiceUnavailable, new
        {
            message = "No se pudo registrar la auditoría de acceso. La consulta no se mostrará por seguridad."
        });

    private void SetNoStore()
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";
    }

    private bool TryValidateOperationalDate(DateTime value, out DateTime localDate, out string? error)
    {
        localDate = value.Date;
        error = null;
        if (value == default)
        {
            error = "Indica una fecha válida.";
            return false;
        }

        if (localDate > _dateTimeProvider.HospitalNow.Date)
        {
            error = "No se permiten consultas para fechas futuras.";
            return false;
        }

        return true;
    }

    private bool TryValidateDateRange(
        DateTime from,
        DateTime to,
        out DateTime startLocal,
        out DateTime endLocal,
        out string? error)
    {
        startLocal = from.Date;
        endLocal = to.Date;
        error = null;

        if (from == default || to == default || endLocal < startLocal)
        {
            error = "El rango de fechas no es válido.";
            return false;
        }

        if ((endLocal - startLocal).TotalDays > MaxConsultationDays)
        {
            error = "El rango no puede superar 366 días.";
            return false;
        }

        if (endLocal > _dateTimeProvider.HospitalNow.Date)
        {
            error = "La fecha final no puede estar en el futuro.";
            return false;
        }

        return true;
    }

    private static (DateTime StartUtc, DateTime EndExclusiveUtc) GetUtcRangeForVenezuelaDay(DateTime localDate)
    {
        var startUtc = DateTime.SpecifyKind(localDate.Date.AddHours(4), DateTimeKind.Utc);
        return (startUtc, startUtc.AddDays(1));
    }

    private static string NormalizeDocument(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var normalized = new string(raw
            .Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant)
            .ToArray());

        return normalized.Length > 0 && "VEJPG".Contains(normalized[0])
            ? normalized[1..]
            : normalized;
    }

    private static string ResolveIncomeModality(string? incomeType)
    {
        if (string.IsNullOrWhiteSpace(incomeType))
            return "PARTICULAR";

        var normalized = incomeType.Trim();
        if (normalized.Contains("hospital", StringComparison.OrdinalIgnoreCase))
            return "HOSPITALIZACIÓN";
        if (normalized.Contains("emergencia", StringComparison.OrdinalIgnoreCase))
            return "EMERGENCIA";
        if (normalized.Contains("uci", StringComparison.OrdinalIgnoreCase))
            return "UCI";
        if (normalized.Contains("seguro", StringComparison.OrdinalIgnoreCase))
            return "CONVENIO";

        return normalized.ToUpperInvariant();
    }

    private static List<ReciboFactura> PreferExactReceiptMatches(
        List<ReciboFactura> receipts,
        string number)
    {
        var exact = receipts.Where(receipt =>
            string.Equals(receipt.NumeroRecibo, number, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(receipt.NumeroComprobante, number, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return exact.Count > 0 ? exact : receipts;
    }

    private static List<OrdenCompraInventario> PreferExactPurchaseMatches(
        List<OrdenCompraInventario> orders,
        string number)
    {
        var exact = orders.Where(order =>
            string.Equals(order.NumeroFactura, number, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return exact.Count > 0 ? exact : orders;
    }

    private static DateTime ReadSortDate(object row)
    {
        var property = row.GetType().GetProperty("hora");
        var value = property?.GetValue(row) as string;
        return DateTime.TryParseExact(
            value,
            "yyyy-MM-dd HH:mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed)
            ? parsed
            : DateTime.MinValue;
    }
}
