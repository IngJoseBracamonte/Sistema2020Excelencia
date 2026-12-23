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
        var receivables = _context.CuentasPorCobrar.AsNoTracking();

        var totalAccounts = await receivables.CountAsync(cancellationToken);
        var pendingReceivables = receivables
            .Where(account => account.MontoTotalBase - account.MontoPagadoBase > 0.005m);

        var pendingCount = await pendingReceivables.CountAsync(cancellationToken);
        var pendingBalance = await pendingReceivables
            .SumAsync(account => account.MontoTotalBase - account.MontoPagadoBase, cancellationToken);

        var overdueReceivables = pendingReceivables
            .Where(account => account.FechaVencimiento.HasValue &&
                              account.FechaVencimiento.Value < todayUtc);

        var overdueCount = await overdueReceivables.CountAsync(cancellationToken);
        var overdueBalance = await overdueReceivables
            .SumAsync(account => account.MontoTotalBase - account.MontoPagadoBase, cancellationToken);

        return Ok(new
        {
            module = "cxc",
            fechaConsultaUtc = todayUtc.ToString("yyyy-MM-dd"),
            cuentasRegistradas = totalAccounts,
            cuentasConSaldoPendiente = pendingCount,
            saldoPendienteBase = Math.Round(pendingBalance, 2),
            cuentasVencidas = overdueCount,
            saldoVencidoBase = Math.Round(overdueBalance, 2),
            alcance = "Cartera consolidada; no se devuelven pacientes, responsables, documentos ni movimientos individuales."
        });
    }
}
