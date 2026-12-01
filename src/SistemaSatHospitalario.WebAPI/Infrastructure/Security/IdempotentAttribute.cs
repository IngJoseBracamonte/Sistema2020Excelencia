using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Collections.Concurrent;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Security
{
    /// <summary>
    /// Filtro de acción para garantizar la idempotencia en peticiones críticas.
    /// Exige la cabecera 'X-Idempotency-Key'.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class IdempotentAttribute : Attribute, IAsyncActionFilter
    {
        private sealed record IdempotencyEntry(string Status, DateTime TimestampUtc);

        private static readonly ConcurrentDictionary<string, IdempotencyEntry> _cache = new(StringComparer.Ordinal);
        private static readonly TimeSpan CompletedRetention = TimeSpan.FromHours(24);
        private static readonly TimeSpan ProcessingTimeout = TimeSpan.FromMinutes(5);

        public static void ClearCacheForTesting() => _cache.Clear();

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            string? rawKey = ResolveIdempotencyKey(context);
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                context.Result = new BadRequestObjectResult(new { Error = "Falta la cabecera 'X-Idempotency-Key' requerida para esta operación." });
                return;
            }

            PruneExpiredEntries();

            string pathPrefix = context.HttpContext.Request.Path.Value?.TrimEnd('/').ToLowerInvariant() ?? string.Empty;
            string cacheKey = $"{pathPrefix}:{rawKey}";
            var now = DateTime.UtcNow;

            if (_cache.TryGetValue(cacheKey, out var existing))
            {
                bool isStaleProcessing = existing.Status == "Processing" && (now - existing.TimestampUtc) > ProcessingTimeout;
                bool isExpiredCompleted = existing.Status == "Completed" && (now - existing.TimestampUtc) > CompletedRetention;
                if (isStaleProcessing || isExpiredCompleted)
                {
                    _cache.TryRemove(cacheKey, out _);
                }
            }

            if (!_cache.TryAdd(cacheKey, new IdempotencyEntry("Processing", now)))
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
                    _cache[cacheKey] = new IdempotencyEntry("Completed", DateTime.UtcNow);
                }
            }
            catch
            {
                _cache.TryRemove(cacheKey, out _);
                throw;
            }
        }

        private static string? ResolveIdempotencyKey(ActionExecutingContext context)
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

            foreach (var arg in context.ActionArguments.Values)
            {
                if (arg == null)
                {
                    continue;
                }

                var prop = arg.GetType().GetProperty(
                    "IdempotencyKey",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);

                if (prop?.PropertyType == typeof(string) && prop.GetValue(arg) is string bodyKey && !string.IsNullOrWhiteSpace(bodyKey))
                {
                    return bodyKey.Trim();
                }
            }

            return null;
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
                if ((kvp.Value.Status == "Completed" && age > CompletedRetention)
                    || (kvp.Value.Status == "Processing" && age > ProcessingTimeout))
                {
                    _cache.TryRemove(kvp.Key, out _);
                }
            }
        }
    }
}
