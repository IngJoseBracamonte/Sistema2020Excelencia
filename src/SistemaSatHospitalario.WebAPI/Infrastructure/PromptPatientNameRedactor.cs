using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Loads only patient display names from the hospital database and redacts them from
/// user/assistant/tool content and assistant tool-call arguments before provider dispatch.
/// No patient name or raw prompt is written to logs.
/// </summary>
public sealed class PromptPatientNameRedactor : IPromptPatientNameRedactor
{
    private readonly IApplicationDbContext _context;

    public PromptPatientNameRedactor(IApplicationDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<int> RedactKnownPatientNamesAsync(
        IList<JsonObject> messages,
        CancellationToken cancellationToken)
    {
        if (messages is null || messages.Count == 0)
            return 0;

        var shouldInspectMessages = messages.Any(message =>
            message is not null &&
            (string.Equals(ReadString(message["role"]), "user", StringComparison.Ordinal) ||
             string.Equals(ReadString(message["role"]), "tool", StringComparison.Ordinal) ||
             string.Equals(ReadString(message["role"]), "assistant", StringComparison.Ordinal)));

        if (!shouldInspectMessages)
            return 0;

        // Project only the display name. Never load cedulas, phones, addresses or clinical data.
        var knownNames = await _context.PacientesAdmision
            .AsNoTracking()
            .Where(patient => patient.NombreCorto != null && patient.NombreCorto != "")
            .Select(patient => patient.NombreCorto)
            .Distinct()
            .ToListAsync(cancellationToken);

        return PatientNameTextRedactor.RedactMessages(messages, knownNames);
    }

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;
}
