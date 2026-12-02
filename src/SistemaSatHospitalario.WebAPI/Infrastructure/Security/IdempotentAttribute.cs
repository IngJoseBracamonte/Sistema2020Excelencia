using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Security
{
    /// <summary>
    /// Filtro de acción para garantizar la idempotencia en peticiones críticas.
    /// Soporta resolución multicanal (X-Idempotency-Key, Idempotency-Key, query y DTO)
    /// más respaldo determinista SHA-256 de 30s para terminales con caché transitoria en LAN.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class IdempotentAttribute : Attribute, IAsyncActionFilter
    {
        private sealed record IdempotencyEntry(string Status, DateTime TimestampUtc, TimeSpan Retention);

        private static readonly ConcurrentDictionary<string, IdempotencyEntry> _cache = new(StringComparer.Ordinal);
        private static readonly TimeSpan CompletedRetention = TimeSpan.FromHours(24);
        private static readonly TimeSpan FallbackRetention = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ProcessingTimeout = TimeSpan.FromMinutes(5);

        public static void ClearCacheForTesting() => _cache.Clear();

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            string pathPrefix = context.HttpContext.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() ?? string.Empty;
            var (rawKey, isFallback) = ResolveIdempotencyKey(context, pathPrefix);

            if (string.IsNullOrWhiteSpace(rawKey))
            {
                context.Result = new BadRequestObjectResult(new { Error = "Falta la cabecera 'X-Idempotency-Key' requerida para esta operación." });
                return;
            }

            PruneExpiredEntries();

            string cacheKey = $"{pathPrefix}:{rawKey}";
            var now = DateTime.UtcNow;
            var retention = isFallback ? FallbackRetention : CompletedRetention;

            EvictIfExpired(cacheKey, now);

            if (!_cache.TryAdd(cacheKey, new IdempotencyEntry("Processing", now, retention)))
            {
                context.Result = new ConflictObjectResult(new { Error = "Esta petición ya ha sido procesada o está en curso. Por favor, espere o verifique el estado." });
                return;
            }

            try
            {
                var executedContext = await next();

                bool hasUnhandledException = executedContext.Exception != null && !executedContext.ExceptionHandled;
                int? resultStatusCode = (executedContext.Result as Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult)?.StatusCode;
                bool hasErrorStatus = (resultStatusCode.HasValue && resultStatusCode.Value >= 400)
                    || context.HttpContext.Response.StatusCode >= 400;

                if (hasUnhandledException || hasErrorStatus || executedContext.Canceled)
                {
                    _cache.TryRemove(cacheKey, out _);
                }
                else
                {
                    _cache[cacheKey] = new IdempotencyEntry("Completed", DateTime.UtcNow, retention);
                }
            }
            catch
            {
                _cache.TryRemove(cacheKey, out _);
                throw;
            }
        }

        private static void EvictIfExpired(string cacheKey, DateTime now)
        {
            if (!_cache.TryGetValue(cacheKey, out var existing))
            {
                return;
            }

            bool isStaleProcessing = existing.Status == "Processing" && (now - existing.TimestampUtc) > ProcessingTimeout;
            bool isExpiredCompleted = existing.Status == "Completed" && (now - existing.TimestampUtc) > existing.Retention;

            if (isStaleProcessing || isExpiredCompleted)
            {
                _cache.TryRemove(cacheKey, out _);
            }
        }

        private static (string? Key, bool IsFallback) ResolveIdempotencyKey(ActionExecutingContext context, string pathPrefix)
        {
            string? explicitKey = TryResolveExplicitKey(context);
            if (!string.IsNullOrWhiteSpace(explicitKey))
            {
                return (explicitKey, false);
            }

            string? fallbackKey = TryComputeDeterministicFallback(context, pathPrefix);
            if (!string.IsNullOrWhiteSpace(fallbackKey))
            {
                return (fallbackKey, true);
            }

            return (null, false);
        }

        private static string? TryResolveExplicitKey(ActionExecutingContext context)
        {
            var headers = context.HttpContext.Request.Headers;
            if (headers.TryGetValue("X-Idempotency-Key", out var xKey) && !string.IsNullOrWhiteSpace(xKey.ToString()))
            {
                return xKey.ToString().Trim();
            }

            if (headers.TryGetValue("Idempotency-Key", out var stdKey) && !string.IsNullOrWhiteSpace(stdKey.ToString()))
            {
                return stdKey.ToString().Trim();
            }

            if (context.HttpContext.Request.Query.TryGetValue("idempotencyKey", out var queryKey)
                && !string.IsNullOrWhiteSpace(queryKey.ToString()))
            {
                return queryKey.ToString().Trim();
            }

            return TryExtractBodyPropertyKey(context);
        }

        private static string? TryExtractBodyPropertyKey(ActionExecutingContext context)
        {
            foreach (var arg in context.ActionArguments.Values)
            {
                if (arg == null)
                {
                    continue;
                }

                var prop = arg.GetType().GetProperty(
                    "IdempotencyKey",
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);

                if (prop?.PropertyType == typeof(string) && prop.GetValue(arg) is string bodyKey && !string.IsNullOrWhiteSpace(bodyKey))
                {
                    return bodyKey.Trim();
                }
            }

            return null;
        }

        private static string? TryComputeDeterministicFallback(ActionExecutingContext context, string pathPrefix)
        {
            bool hasBoundPayload = context.ActionArguments.Values.Any(v => v != null);
            if (!hasBoundPayload)
            {
                return null;
            }

            string userIdentity = context.HttpContext.User?.Identity?.Name
                ?? context.HttpContext.Connection.RemoteIpAddress?.ToString()
                ?? "lan-client";

            string serializedArgs = JsonSerializer.Serialize(context.ActionArguments);
            byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{userIdentity}|{pathPrefix}|{serializedArgs}"));
            string fingerprint = $"fp:{Convert.ToHexString(hashBytes).ToLowerInvariant()}";

            var logger = context.HttpContext.RequestServices?.GetService<ILogger<IdempotentAttribute>>();
            logger?.LogWarning(
                "[IDEMPOTENCY-FALLBACK] Petición en {Path} desde {RemoteIp} sin X-Idempotency-Key explícita. Aplicando huella determinista SHA-256 por {WindowSeconds}s.",
                pathPrefix,
                context.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                (int)FallbackRetention.TotalSeconds);

            return fingerprint;
        }

        private static void PruneExpiredEntries()
        {
            if (_cache.Count < 512)
            {
                return;
            }

            var now = DateTime.UtcNow;
            foreach (var kvp in _cache)
            {
                var age = now - kvp.Value.TimestampUtc;
                if ((kvp.Value.Status == "Completed" && age > kvp.Value.Retention)
                    || (kvp.Value.Status == "Processing" && age > ProcessingTimeout))
                {
                    _cache.TryRemove(kvp.Key, out _);
                }
            }
        }
    }
}
