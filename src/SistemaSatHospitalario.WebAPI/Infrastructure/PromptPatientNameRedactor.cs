using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Loads only patient display names from the hospital database and removes exact matches
/// from user/tool message text. No patient name or raw prompt is written to logs.
/// </summary>
public sealed class PromptPatientNameRedactor : IPromptPatientNameRedactor
{
    private const string PatientNamesCacheKey = "ChatAssistant:PatientNameRedaction:KnownNames";
    private static readonly TimeSpan PatientNamesCacheDuration = TimeSpan.FromMinutes(2);

    private readonly IApplicationDbContext _context;
    private readonly IMemoryCache _memoryCache;

    public PromptPatientNameRedactor(IApplicationDbContext context, IMemoryCache memoryCache)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _memoryCache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
    }

    public async Task<int> RedactKnownPatientNamesAsync(
        IList<JsonObject> messages,
        CancellationToken cancellationToken)
    {
        if (messages is null || messages.Count == 0)
            return 0;

        var textMessages = messages
            .Where(message =>
                string.Equals(ReadString(message["role"]), "user", StringComparison.Ordinal) ||
                string.Equals(ReadString(message["role"]), "tool", StringComparison.Ordinal))
            .Where(message => ReadString(message["content"]) is not null)
            .ToList();

        if (textMessages.Count == 0)
            return 0;

        // Project only the display name. Never load cedulas, phones, addresses or clinical data.
        var knownNames = await _memoryCache.GetOrCreateAsync(
            PatientNamesCacheKey,
            async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = PatientNamesCacheDuration;
                return await _context.PacientesAdmision
                    .AsNoTracking()
                    .Where(patient => patient.NombreCorto != null && patient.NombreCorto != "")
                    .Select(patient => patient.NombreCorto)
                    .Distinct()
                    .ToListAsync(cancellationToken);
            }) ?? new List<string>();

        var redactedCount = 0;
        foreach (var message in textMessages)
        {
            var original = ReadString(message["content"]);
            if (original is null)
                continue;

            var result = PatientNameTextRedactor.Redact(original, knownNames);
            if (result.RedactedCount == 0)
                continue;

            message["content"] = result.Text;
            redactedCount += result.RedactedCount;
        }

        return redactedCount;
    }

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;
}
