using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Registra el acceso a consultas sensibles del asistente. El contrato de entrada
/// solo acepta GUIDs, fechas, conteos y tipo de documento: nunca texto libre ni PII.
/// </summary>
public sealed class ChatAssistantAuditService
{
    private static readonly HashSet<string> AllowedActions = new(StringComparer.Ordinal)
    {
        "CHAT_QUERY_PATIENT_BILLING",
        "CHAT_QUERY_PRODUCT_DAY",
        "CHAT_QUERY_INVOICE_ITEMS",
        "CHAT_QUERY_DOCTOR_CONSULTATIONS"
    };

    private readonly IApplicationDbContext _context;
    private readonly ILogger<ChatAssistantAuditService> _logger;

    public ChatAssistantAuditService(
        IApplicationDbContext context,
        ILogger<ChatAssistantAuditService> logger)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<bool> RecordAsync(
        ClaimsPrincipal principal,
        HttpContext httpContext,
        string actionType,
        IEnumerable<Guid>? resourceIds,
        string? dateFrom,
        string? dateTo,
        int resultCount,
        bool found,
        string? resourceKind,
        CancellationToken cancellationToken)
    {
        if (!AllowedActions.Contains(actionType))
        {
            _logger.LogWarning("Rejected unknown chat audit action {ActionType}.", actionType);
            return false;
        }

        var identity = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal.FindFirst("sub")?.Value;

        if (!Guid.TryParse(identity, out var userId) || userId == Guid.Empty)
        {
            _logger.LogError("Chat query audit could not resolve an authenticated GUID identity for {ActionType}.", actionType);
            return false;
        }

        // Solo se serializan propiedades no identificables; no aceptar objetos genéricos.
        var safeResourceIds = (resourceIds ?? Array.Empty<Guid>())
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Take(25)
            .ToArray();

        var metadata = JsonSerializer.Serialize(new
        {
            resourceIds = safeResourceIds,
            dateFrom,
            dateTo,
            resultCount = Math.Max(0, resultCount),
            found,
            resourceKind
        });

        var audit = new AuditLog(
            actionType: actionType,
            usuarioIdentityId: userId,
            newValue: metadata,
            ipAddress: httpContext.Connection.RemoteIpAddress?.ToString());

        try
        {
            await _context.AuditLogs.AddAsync(audit, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception exception)
        {
            // No registrar parámetros, entidad, resultado ni excepción de proveedor,
            // porque podrían contener valores de la consulta.
            _logger.LogError(
                "Persisting chat audit failed for {ActionType}, actor {UserId}. Error type: {ErrorType}.",
                actionType,
                userId,
                exception.GetType().Name);
            return false;
        }
    }
}
