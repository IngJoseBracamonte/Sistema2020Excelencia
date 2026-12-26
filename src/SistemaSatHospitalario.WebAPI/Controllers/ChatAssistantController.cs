using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace SistemaSatHospitalario.WebAPI.Controllers;

/// <summary>
/// Pasarela aislada para el asistente administrativo.
/// No ejecuta operaciones del negocio: solo devuelve respuestas y solicitudes de herramientas.
/// Las herramientas se ejecutan desde Angular mediante las APIs existentes.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin,Administrador")]
[EnableRateLimiting("fixed")]
public sealed class ChatAssistantController : ControllerBase
{
    private const string GroqEndpoint = "https://api.groq.com/openai/v1/chat/completions";
    private const string CloudflareEndpointTemplate =
        "https://api.cloudflare.com/client/v4/accounts/{0}/ai/v1/chat/completions";

    private const string ToolsJson = """
    [
      {
        "type": "function",
        "function": {
          "name": "list_beds",
          "description": "Lista las camas y habitaciones, con sede, código y estado.",
          "parameters": {
            "type": "object",
            "properties": {
              "includeInactive": { "type": "boolean", "description": "Incluir camas desactivadas. Por defecto false." }
            },
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "reactivate_bed",
          "description": "Prepara la reactivación de una cama desactivada. Requiere el ID obtenido de list_beds. La interfaz pedirá confirmación.",
          "parameters": {
            "type": "object",
            "properties": {
              "areaId": { "type": "string", "description": "ID exacto de la cama obtenido desde list_beds." }
            },
            "required": ["areaId"],
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "list_specialties",
          "description": "Lista las especialidades médicas y sus IDs. Úsala antes de crear un médico.",
          "parameters": {
            "type": "object",
            "properties": {},
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "list_doctors",
          "description": "Lista los médicos registrados, con especialidad, honorario base y estado.",
          "parameters": {
            "type": "object",
            "properties": {},
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "create_doctor",
          "description": "Prepara el registro de un médico. Usa una especialidad obtenida de list_specialties. La interfaz mostrará los datos y pedirá confirmación antes de llamar a la API.",
          "parameters": {
            "type": "object",
            "properties": {
              "nombre": { "type": "string", "minLength": 2, "maxLength": 120 },
              "especialidadId": { "type": "string", "description": "ID de una especialidad activa obtenida de list_specialties." },
              "honorarioBase": { "type": "number", "minimum": 0 }
            },
            "required": ["nombre", "especialidadId", "honorarioBase"],
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "get_module_overview",
          "description": "Obtiene indicadores agregados de pacientes, inventario, enfermería o CxC.",
          "parameters": {
            "type": "object",
            "properties": {
              "module": { "type": "string", "enum": ["pacientes", "inventario", "enfermeria", "cxc"] },
              "fromDate": { "type": "string", "description": "Fecha inicial YYYY-MM-DD. Se usa en pacientes y enfermería; por defecto últimos 30 días." },
              "toDate": { "type": "string", "description": "Fecha final YYYY-MM-DD. Se usa en pacientes y enfermería; por defecto hoy." }
            },
            "required": ["module"],
            "additionalProperties": false
          }
        }
      },
      {
        "type": "function",
        "function": {
          "name": "execute_api_request",
          "description": "Ejecuta una operación contra cualquier API interna /api/... del sistema usando los permisos del administrador autenticado. Permite GET (lectura inmediata) y POST/PUT/PATCH (con confirmación explícita en la interfaz). NO permite DELETE ni endpoints de soft-delete (anular, desactivar, eliminar, soft-delete, baja, remove, purge).",
          "parameters": {
            "type": "object",
            "properties": {
              "method": { "type": "string", "enum": ["GET", "POST", "PUT", "PATCH"] },
              "path": { "type": "string", "description": "Ruta relativa que empieza por /api/ (sin host ni query string)." },
              "query": { "type": "object", "description": "Parámetros query opcionales." },
              "body": { "type": "object", "description": "Cuerpo JSON opcional para POST, PUT o PATCH." },
              "summary": { "type": "string", "description": "Descripción breve para la tarjeta de confirmación cuando sea POST, PUT o PATCH." }
            },
            "required": ["method", "path"],
            "additionalProperties": false
          }
        }
      }
    ]
    """;

    private static readonly string[] PatientDataIndicators =
    {
        "paciente",
        "cédula",
        "cedula",
        "diagnóstico",
        "diagnostico",
        "historia clínica",
        "historia clinica",
        "expediente médico",
        "expediente medico",
        "fecha de nacimiento",
        "número de historia",
        "numero de historia",
        "datos médicos",
        "datos medicos"
    };

    private static readonly Regex SafePatientAggregateRequest = new(
        @"^\s*[¿?]?\s*(?:(?:dame|muestra|mu[eé]strame|consulta|indica|quiero|necesito)\s+)?(?:(?:el|la)\s+)?(?:cu[aá]nt[oa]s?\s+pacientes?(?:\s+(?:hay|registrados?|atendidos?))?|(?:total|cantidad|conteo)\s+de\s+(?:los\s+)?pacientes?|(?:resumen|estad[ií]sticas|indicadores)\s+(?:de\s+)?(?:los\s+)?pacientes?)\s*[?!.]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedToolNames = new(StringComparer.Ordinal)
    {
        "list_beds",
        "reactivate_bed",
        "list_specialties",
        "list_doctors",
        "create_doctor",
        "get_module_overview",
        "execute_api_request"
    };

    private static readonly Regex ForbiddenSoftDeletePathPattern = new(
        @"(?:/|^)(?:delete|soft-?delete|eliminar|desactivar|anular|baja|remove|purge)(?:/|$|\?|-|_)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Breaker local al proceso: evita insistir con Groq después de agotar su cuota.
    private static long _groqFallbackUntilUnixSeconds;
    private static long _cloudflareUnavailableUntilUnixSeconds;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<ChatAssistantController> _logger;

    public ChatAssistantController(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<ChatAssistantController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        var enabled = _configuration.GetValue<bool>("ChatAssistant:Enabled");
        var hasProvider = HasGroqConfiguration() || HasCloudflareConfiguration();

        return Ok(new { enabled = enabled && hasProvider });
    }

    [HttpPost("chat")]
    [Produces("application/json")]
    public async Task<IActionResult> Chat(
        [FromBody] ChatAssistantRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        if (!_configuration.GetValue<bool>("ChatAssistant:Enabled"))
            return NotFound();

        if (request?.Messages is null || request.Messages.Count is < 1 or > 24)
            return BadRequest(new { message = "La conversación no tiene un historial válido." });

        if (!HasGroqConfiguration() && !HasCloudflareConfiguration())
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "El asistente no tiene un proveedor de IA configurado." });

        var promptPath = Path.Combine(
            _environment.ContentRootPath,
            "Prompts",
            "ChatAssistant.SystemPrompt.txt");

        if (!global::System.IO.File.Exists(promptPath))
        {
            _logger.LogError("No se encontró el System Prompt del asistente.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "El asistente no está configurado correctamente." });
        }

        string systemPrompt;
        try
        {
            systemPrompt = await global::System.IO.File.ReadAllTextAsync(promptPath, cancellationToken);
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "No se pudo leer el System Prompt del asistente.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "El asistente no está disponible en este momento." });
        }

        var messages = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "system",
                ["content"] = systemPrompt
            }
        };

        foreach (var message in request.Messages)
        {
            var validationError = ValidateMessage(message);
            if (validationError is not null)
                return BadRequest(new { message = validationError });

            messages.Add(message.DeepClone());
        }

        var payload = new JsonObject
        {
            ["messages"] = messages,
            ["tools"] = JsonNode.Parse(ToolsJson),
            ["tool_choice"] = "auto",
            ["parallel_tool_calls"] = false,
            ["max_tokens"] = 700,
            ["stream"] = false
        };

        ProviderResult? result;
        try
        {
            result = await GetCompletionAsync(payload, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "No fue posible conectar con los proveedores del asistente.");
            result = null;
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Los proveedores del asistente excedieron el tiempo de espera.");
            result = null;
        }

        if (result is null || !result.IsSuccess)
        {
            _logger.LogWarning(
                "No se pudo completar la solicitud del asistente. Proveedor: {Provider}; HTTP: {StatusCode}.",
                result?.Provider ?? "ninguno",
                result?.StatusCode);

            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Los proveedores de IA no están disponibles. Intenta nuevamente más tarde." });
        }

        Response.Headers["X-Chat-Assistant-Provider"] = result.Provider;
        return Content(result.Body, "application/json; charset=utf-8");
    }

    private static string? ValidateMessage(JsonObject? message)
    {
        if (message is null)
            return "El historial contiene un mensaje inválido.";

        var role = ReadString(message["role"]);
        if (role is not ("user" or "assistant" or "tool"))
            return "El historial contiene un rol no permitido.";

        var content = message["content"];
        if (content is not null && content.ToJsonString().Length > 12000)
            return "Uno de los mensajes supera el tamaño permitido.";

        if ((role == "user" || role == "tool") && ReadString(content) is null)
            return "El contenido del mensaje debe ser texto.";

        if (role == "user" && ReadString(content) is string userText &&
            PatientDataIndicators.Any(indicator => userText.Contains(indicator, StringComparison.OrdinalIgnoreCase)) &&
            !SafePatientAggregateRequest.IsMatch(userText))
        {
            return "Este asistente solo procesa indicadores agregados y no datos clínicos ni identificables de pacientes. No envíes nombres, cédulas, teléfonos, diagnósticos ni historias clínicas.";
        }

        if (role == "tool")
        {
            var toolName = ReadString(message["name"]);
            if (toolName is null || !AllowedToolNames.Contains(toolName))
                return "El historial contiene el resultado de una función no permitida.";

            if (ReadString(message["tool_call_id"]) is null)
                return "El resultado de la función no contiene su identificador.";

            if (toolName == "get_module_overview" &&
                (ReadString(content) is not string summaryJson || !IsSafeModuleSummary(summaryJson)))
            {
                return "El resumen del módulo contiene campos no permitidos o datos no agregados.";
            }
        }

        if (role == "assistant" && message["tool_calls"] is JsonArray calls)
        {
            foreach (var call in calls)
            {
                var name = ReadString(call?["function"]?["name"]);
                if (name is null || !AllowedToolNames.Contains(name))
                    return "El historial solicita una función que no está habilitada.";

                if (name == "execute_api_request")
                {
                    var argsRaw = ReadString(call?["function"]?["arguments"]);
                    if (!IsSafeApiRequestArguments(argsRaw, out var apiError))
                        return apiError ?? "La solicitud de API contiene una operación o ruta no permitida.";
                }
            }
        }

        return null;
    }

    private static bool IsSafeApiRequestArguments(string? argumentsJson, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            error = "La solicitud de API no incluye argumentos.";
            return false;
        }

        try
        {
            if (JsonNode.Parse(argumentsJson) is not JsonObject args)
            {
                error = "Los argumentos de la solicitud de API son inválidos.";
                return false;
            }

            var method = ReadString(args["method"])?.Trim().ToUpperInvariant();
            if (method is not ("GET" or "POST" or "PUT" or "PATCH"))
            {
                error = "Solo se permiten los métodos GET, POST, PUT y PATCH. DELETE y soft-delete están bloqueados.";
                return false;
            }

            var path = ReadString(args["path"])?.Trim();
            if (string.IsNullOrWhiteSpace(path) ||
                !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
                path.Contains("..", StringComparison.Ordinal) ||
                path.Contains("//", StringComparison.Ordinal) ||
                path.StartsWith("/api/ChatAssistant", StringComparison.OrdinalIgnoreCase))
            {
                error = "La ruta solicitada no es válida para el asistente.";
                return false;
            }

            if (ForbiddenSoftDeletePathPattern.IsMatch(path))
            {
                error = "Las operaciones de eliminación o soft-delete están bloqueadas en el asistente.";
                return false;
            }

            return true;
        }
        catch (global::System.Text.Json.JsonException)
        {
            error = "Los argumentos JSON de la solicitud de API no son válidos.";
            return false;
        }
    }

    private async Task<ProviderResult?> GetCompletionAsync(
        JsonObject basePayload,
        CancellationToken cancellationToken)
    {
        var groqKey = _configuration["ChatAssistant:Groq:ApiKey"];
        var groqConfigured = !string.IsNullOrWhiteSpace(groqKey);
        var cooldownUntil = Interlocked.Read(ref _groqFallbackUntilUnixSeconds);
        var groqCoolingDown = cooldownUntil > DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        if (groqConfigured && !groqCoolingDown)
        {
            try
            {
                var groqPayload = (JsonObject)basePayload.DeepClone();
                groqPayload["model"] = _configuration["ChatAssistant:Groq:Model"]
                    ?? "openai/gpt-oss-20b";

                var groqResult = await SendAsync(
                    GroqEndpoint,
                    groqKey!,
                    groqPayload,
                    "Groq",
                    cancellationToken);

                if (groqResult.IsSuccess)
                    return groqResult;

                if (!ShouldFallback(groqResult.StatusCode))
                    return groqResult;

                SetGroqCooldown(groqResult.Body);
                _logger.LogWarning(
                    "Groq no está disponible (HTTP {StatusCode}). Se utilizará Cloudflare Workers AI.",
                    groqResult.StatusCode);
            }
            catch (HttpRequestException exception)
            {
                SetShortGroqCooldown();
                _logger.LogWarning(exception, "No fue posible conectar con Groq. Se intentará Cloudflare Workers AI.");
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                SetShortGroqCooldown();
                _logger.LogWarning(exception, "Groq excedió el tiempo de espera. Se intentará Cloudflare Workers AI.");
            }
        }

        if (!HasCloudflareConfiguration())
        {
            _logger.LogWarning("Cloudflare Workers AI no está configurado como proveedor alternativo.");
            return null;
        }

        var cloudflareCooldownUntil = Interlocked.Read(ref _cloudflareUnavailableUntilUnixSeconds);
        if (cloudflareCooldownUntil > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return null;

        try
        {
            var cloudflareResult = await SendToCloudflareAsync(basePayload, cancellationToken);
            if (!cloudflareResult.IsSuccess && ShouldFallback(cloudflareResult.StatusCode))
                SetCloudflareCooldown(cloudflareResult.Body);

            return cloudflareResult;
        }
        catch (HttpRequestException exception)
        {
            SetShortCloudflareCooldown();
            _logger.LogWarning(exception, "No fue posible conectar con Cloudflare Workers AI.");
            return null;
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            SetShortCloudflareCooldown();
            _logger.LogWarning(exception, "Cloudflare Workers AI excedió el tiempo de espera.");
            return null;
        }
    }

    private async Task<ProviderResult> SendToCloudflareAsync(
        JsonObject basePayload,
        CancellationToken cancellationToken)
    {
        var accountId = _configuration["ChatAssistant:Cloudflare:AccountId"]!;
        var apiToken = _configuration["ChatAssistant:Cloudflare:ApiToken"]!;
        var endpoint = string.Format(CloudflareEndpointTemplate, accountId);
        var payload = (JsonObject)basePayload.DeepClone();
        payload["model"] = _configuration["ChatAssistant:Cloudflare:Model"]
            ?? "@cf/openai/gpt-oss-20b";

        return await SendAsync(endpoint, apiToken, payload, "Cloudflare", cancellationToken);
    }

    private async Task<ProviderResult> SendAsync(
        string endpoint,
        string apiKey,
        JsonObject payload,
        string provider,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("ChatAssistant");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new ProviderResult(provider, response.StatusCode, body);
    }

    private bool HasGroqConfiguration() =>
        !string.IsNullOrWhiteSpace(_configuration["ChatAssistant:Groq:ApiKey"]);

    private bool HasCloudflareConfiguration() =>
        !string.IsNullOrWhiteSpace(_configuration["ChatAssistant:Cloudflare:AccountId"]) &&
        !string.IsNullOrWhiteSpace(_configuration["ChatAssistant:Cloudflare:ApiToken"]);

    private static bool ShouldFallback(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.TooManyRequests ||
        statusCode == HttpStatusCode.RequestTimeout ||
        (int)statusCode >= 500;

    private static void SetGroqCooldown(string errorBody)
    {
        var normalized = errorBody.ToLowerInvariant();
        var dailyLimit = normalized.Contains("per day") ||
                         normalized.Contains("daily") ||
                         normalized.Contains("tpd") ||
                         normalized.Contains("rpd");

        var until = dailyLimit
            ? DateTimeOffset.UtcNow.Date.AddDays(1)
            : DateTimeOffset.UtcNow.AddMinutes(2);

        Interlocked.Exchange(ref _groqFallbackUntilUnixSeconds, until.ToUnixTimeSeconds());
    }

    private static void SetShortGroqCooldown()
    {
        Interlocked.Exchange(
            ref _groqFallbackUntilUnixSeconds,
            DateTimeOffset.UtcNow.AddSeconds(45).ToUnixTimeSeconds());
    }

    private static void SetCloudflareCooldown(string errorBody)
    {
        var normalized = errorBody.ToLowerInvariant();
        var dailyLimit = normalized.Contains("per day") ||
                         normalized.Contains("daily") ||
                         normalized.Contains("neurons") ||
                         normalized.Contains("quota");

        var until = dailyLimit
            ? DateTimeOffset.UtcNow.Date.AddDays(1)
            : DateTimeOffset.UtcNow.AddMinutes(2);

        Interlocked.Exchange(ref _cloudflareUnavailableUntilUnixSeconds, until.ToUnixTimeSeconds());
    }

    private static void SetShortCloudflareCooldown()
    {
        Interlocked.Exchange(
            ref _cloudflareUnavailableUntilUnixSeconds,
            DateTimeOffset.UtcNow.AddSeconds(45).ToUnixTimeSeconds());
    }

    private static bool IsSafeModuleSummary(string content)
    {
        try
        {
            if (JsonNode.Parse(content) is not JsonObject summary)
                return false;

            var module = ReadString(summary["module"]);
            var allowedFields = module switch
            {
                "pacientes" => new HashSet<string>(StringComparer.Ordinal)
                {
                    "module", "fechaDesdeUtc", "fechaHastaUtc", "totalPacientesRegistrados",
                    "cuentasCreadasEnPeriodo", "alcance"
                },
                "enfermeria" => new HashSet<string>(StringComparer.Ordinal)
                {
                    "module", "fechaDesdeUtc", "fechaHastaUtc", "triagesRegistradosEnPeriodo",
                    "cuentasCreadasEnPeriodo", "cuentasAbiertasActuales", "alcance"
                },
                "inventario" => new HashSet<string>(StringComparer.Ordinal)
                {
                    "module", "totalInsumosActivos", "insumosSinExistencia", "insumosBajoMinimo",
                    "itemsBajoMinimo", "limiteListado"
                },
                "cxc" => new HashSet<string>(StringComparer.Ordinal)
                {
                    "module", "fechaConsultaUtc", "cuentasRegistradas", "cuentasConSaldoPendiente",
                    "saldoPendienteBase", "cuentasVencidas", "saldoVencidoBase", "alcance"
                },
                _ => null
            };

            if (allowedFields is null || summary.Any(property => !allowedFields.Contains(property.Key)))
                return false;

            if (module == "inventario")
            {
                if (summary["itemsBajoMinimo"] is not JsonArray items || items.Count > 20)
                    return false;

                var itemFields = new HashSet<string>(StringComparer.Ordinal)
                {
                    "codigo", "nombre", "stockActual", "stockMinimo"
                };

                foreach (var item in items)
                {
                    if (item is not JsonObject itemObject ||
                        itemObject.Any(property => !itemFields.Contains(property.Key)) ||
                        itemFields.Any(field => itemObject[field] is null))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
        catch (global::System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static string? ReadString(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    private sealed record ProviderResult(string Provider, HttpStatusCode StatusCode, string Body)
    {
        public bool IsSuccess => (int)StatusCode is >= 200 and <= 299;
    }
}

public sealed class ChatAssistantRequest
{
    public List<JsonObject> Messages { get; set; } = new();
}
