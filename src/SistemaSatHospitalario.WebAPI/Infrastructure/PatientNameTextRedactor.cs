using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Pure text redactor. Matching is accent-insensitive and requires complete word boundaries.
/// It only replaces names supplied by the local patient directory.
/// </summary>
public static class PatientNameTextRedactor
{
    public const string Replacement = "[NOMBRE_REDACTADO]";

    public static int RedactMessages(
        IList<JsonObject> messages,
        IReadOnlyList<string?> knownPatientNames)
    {
        if (messages is null || messages.Count == 0 ||
            knownPatientNames is null || knownPatientNames.Count == 0)
        {
            return 0;
        }

        var redactedCount = 0;
        foreach (var message in messages)
        {
            if (message is null)
                continue;

            var role = ReadString(message["role"]);
            if (role is "user" or "tool" or "assistant")
                redactedCount += RedactProperty(message, "content", knownPatientNames);

            if (role == "assistant" && message["tool_calls"] is JsonArray calls)
            {
                foreach (var call in calls)
                {
                    if (call?["function"] is JsonObject function)
                        redactedCount += RedactProperty(function, "arguments", knownPatientNames);
                }
            }
        }

        return redactedCount;
    }

    public static (string Text, int RedactedCount) Redact(
        string text,
        IEnumerable<string?> knownPatientNames)
    {
        if (string.IsNullOrWhiteSpace(text))
            return (text, 0);

        var normalizedText = Normalize(text);
        if (normalizedText.Value.Length == 0)
            return (text, 0);

        var promptTokens = normalizedText.Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

        var normalizedNames = (knownPatientNames ?? Array.Empty<string?>())
            .Select(name => Normalize(name ?? string.Empty).Value)
            .Where(name => CountLetters(name) >= 3)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        // Include full names and every two-part combination so a prompt containing
        // first + surname is redacted even when the stored NombreCorto has a middle name.
        var candidates = new HashSet<string>(normalizedNames, StringComparer.Ordinal);
        var nonNameParticles = new HashSet<string>(StringComparer.Ordinal)
        {
            "DE", "DEL", "LA", "LAS", "LOS", "Y", "DA", "DAS", "DO", "DOS", "VAN", "VON"
        };

        foreach (var name in normalizedNames)
        {
            var tokens = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var token in tokens)
            {
                // Even common first names are masked: ambiguity is not a reason to
                // disclose a real patient's name to an external model provider.
                if (CountLetters(token) >= 3 && !nonNameParticles.Contains(token))
                    candidates.Add(token);
            }

            for (var left = 0; left < tokens.Length; left++)
            {
                for (var right = left + 1; right < tokens.Length; right++)
                {
                    candidates.Add(tokens[left] + " " + tokens[right]);
                    candidates.Add(tokens[right] + " " + tokens[left]);
                }
            }
        }

        var names = candidates
            .Where(name => name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .All(promptTokens.Contains))
            .OrderByDescending(name => name.Length)
            .ToList();

        if (names.Count == 0)
            return (text, 0);

        var matches = new List<(int Start, int End)>();

        foreach (var name in names)
        {
            var searchFrom = 0;
            while (searchFrom < normalizedText.Value.Length)
            {
                var index = normalizedText.Value.IndexOf(name, searchFrom, StringComparison.Ordinal);
                if (index < 0)
                    break;

                var end = index + name.Length;
                var hasLeftBoundary = index == 0 || !char.IsLetterOrDigit(normalizedText.Value[index - 1]);
                var hasRightBoundary = end == normalizedText.Value.Length || !char.IsLetterOrDigit(normalizedText.Value[end]);

                if (hasLeftBoundary && hasRightBoundary)
                {
                    var originalStart = normalizedText.OriginalStarts[index];
                    var originalEnd = normalizedText.OriginalEnds[end - 1];

                    if (!matches.Any(match => originalStart < match.End && originalEnd > match.Start))
                    {
                        matches.Add((originalStart, originalEnd));
                    }
                }

                searchFrom = Math.Max(end, index + 1);
            }
        }

        if (matches.Count == 0)
            return (text, 0);

        var output = new StringBuilder(text.Length);
        var cursor = 0;

        foreach (var match in matches.OrderBy(match => match.Start))
        {
            if (match.Start < cursor)
                continue;

            output.Append(text, cursor, match.Start - cursor);
            output.Append(Replacement);
            cursor = match.End;
        }

        output.Append(text, cursor, text.Length - cursor);
        return (output.ToString(), matches.Count);
    }

    private static int RedactProperty(
        JsonObject owner,
        string propertyName,
        IReadOnlyList<string?> knownPatientNames)
    {
        var original = ReadString(owner[propertyName]);
        if (original is null)
            return 0;

        var result = Redact(original, knownPatientNames);
        if (result.RedactedCount == 0)
            return 0;

        owner[propertyName] = result.Text;
        return result.RedactedCount;
    }

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    private static int CountLetters(string value) =>
        value.Count(char.IsLetter);

    private static NormalizedText Normalize(string value)
    {
        var normalized = new StringBuilder(value.Length);
        var originalStarts = new List<int>(value.Length);
        var originalEnds = new List<int>(value.Length);
        var pendingSeparator = false;
        var separatorStart = 0;
        var separatorEnd = 0;

        for (var index = 0; index < value.Length; index++)
        {
            // Treat UTF-16 surrogate pairs (for example emoji) as separators.
            // Normalizing an isolated surrogate would throw and fail the entire request.
            if (char.IsSurrogate(value[index]))
            {
                if (!pendingSeparator)
                {
                    separatorStart = index;
                    separatorEnd = index + 1;
                }
                else
                {
                    separatorEnd = index + 1;
                }

                pendingSeparator = true;
                continue;
            }

            var decomposed = value[index].ToString().Normalize(NormalizationForm.FormD);
            foreach (var character in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(character);
                if (category is UnicodeCategory.NonSpacingMark or
                    UnicodeCategory.SpacingCombiningMark or
                    UnicodeCategory.EnclosingMark)
                {
                    continue;
                }

                if (char.IsLetterOrDigit(character))
                {
                    if (pendingSeparator && normalized.Length > 0)
                    {
                        normalized.Append(' ');
                        originalStarts.Add(separatorStart);
                        originalEnds.Add(separatorEnd);
                    }

                    pendingSeparator = false;
                    normalized.Append(char.ToUpperInvariant(character));
                    originalStarts.Add(index);
                    originalEnds.Add(index + 1);
                }
                else
                {
                    if (!pendingSeparator)
                    {
                        separatorStart = index;
                        separatorEnd = index + 1;
                    }
                    else
                    {
                        separatorEnd = index + 1;
                    }

                    pendingSeparator = true;
                }
            }
        }

        while (normalized.Length > 0 && normalized[normalized.Length - 1] == ' ')
        {
            normalized.Length--;
            originalStarts.RemoveAt(originalStarts.Count - 1);
            originalEnds.RemoveAt(originalEnds.Count - 1);
        }

        return new NormalizedText(normalized.ToString(), originalStarts, originalEnds);
    }

    private sealed record NormalizedText(
        string Value,
        IReadOnlyList<int> OriginalStarts,
        IReadOnlyList<int> OriginalEnds);
}
