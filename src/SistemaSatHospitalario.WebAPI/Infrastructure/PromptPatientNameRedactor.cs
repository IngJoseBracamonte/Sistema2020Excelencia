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
/// Loads only patient display names from the hospital database and removes exact matches
/// from user/tool message text. No patient name or raw prompt is written to logs.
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

        var hasRedactableText = messages.Any(message =>
            message is not null &&
            (string.Equals(ReadString(message["role"]), "user", StringComparison.Ordinal) ||
             string.Equals(ReadString(message["role"]), "tool", StringComparison.Ordinal) ||
             (string.Equals(ReadString(message["role"]), "assistant", StringComparison.Ordinal) &&
              (ReadString(message["content"]) is not null || message["tool_calls"] is JsonArray))));

        if (!hasRedactableText)
            return 0;

        // Project only the display name. Never load cedulas, phones, addresses or clinical data.
        var knownNames = await _context.PacientesAdmision
            .AsNoTracking()
            .Where(patient => patient.NombreCorto != null && patient.NombreCorto != "")
            .Select(patient => patient.NombreCorto)
            .Distinct()
            .ToListAsync(cancellationToken);

        var redactedCount = 0;
        foreach (var message in messages)
        {
            if (message is null)
                continue;

            var role = ReadString(message["role"]);
            if (role is "user" or "tool" or "assistant")
                redactedCount += RedactProperty(message, "content", knownNames);

            // Browser history can contain assistant tool arguments. Redact strings there
            // too, so an untrusted client cannot bypass name protection through tool_calls.
            if (role == "assistant" && message["tool_calls"] is JsonArray calls)
            {
                foreach (var call in calls)
                {
                    if (call?["function"] is JsonObject function)
                        redactedCount += RedactProperty(function, "arguments", knownNames);
                }
            }
        }

        return redactedCount;
    }

    private static int RedactProperty(
        JsonObject owner,
        string propertyName,
        IReadOnlyList<string> knownNames)
    {
        var original = ReadString(owner[propertyName]);
        if (original is null)
            return 0;

        var result = PatientNameTextRedactor.Redact(original, knownNames);
        if (result.RedactedCount == 0)
            return 0;

        owner[propertyName] = result.Text;
        return result.RedactedCount;
    }

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;
}
