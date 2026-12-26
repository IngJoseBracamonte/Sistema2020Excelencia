using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.WebAPI.Controllers;

/// <summary>
/// Proporciona al asistente exclusivamente indicadores agregados y no identificables.
/// Nunca devuelve nombres, documentos, teléfonos, historias clínicas, triages ni cuentas individuales.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin,Administrador")]
[EnableRateLimiting("fixed")]
public sealed class ChatAssistantDataController : ControllerBase
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<ChatAssistantDataController> _logger;

    public ChatAssistantDataController(
        IApplicationDbContext context,
        ILogger<ChatAssistantDataController> logger)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    [HttpGet("summary")]
    [Produces("application/json")]
    public async Task<IActionResult> GetSummary(
        [FromQuery] string module,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        var normalizedModule = module?.Trim().ToLowerInvariant();
        if (normalizedModule is not ("pacientes" or "enfermeria" or "inventario" or "cxc"))
        {
            return BadRequest(new
            {
                message = "El módulo solicitado no está habilitado para consultas del asistente."
            });
        }

        var todayUtc = DateTime.UtcNow.Date;
        var startDate = (fromDate ?? todayUtc.AddDays(-30)).Date;
        var endDate = (toDate ?? todayUtc).Date;

        if (endDate < startDate || (endDate - startDate).TotalDays > 366)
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
        var todayUtc = DateTime.UtcNow.Date;

        // Alinear el consolidado con CxC: excluir cuentas de servicio anuladas y
        // deduplicar por CuentaServicioId antes de sumar saldos.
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
            .Where(item => item.DueDate.HasValue && item.DueDate.Value.Date < todayUtc)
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
}
