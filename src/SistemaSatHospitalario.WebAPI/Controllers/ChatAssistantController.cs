using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SistemaSatHospitalario.WebAPI.Infrastructure;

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
    private const int DefaultProviderTokenLimit = 4096;
    private const int MinimumProviderTokenLimit = 512;
    private const int MaximumProviderTokenLimit = 4096;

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
          "description": "Consulta únicamente endpoints GET registrados en ApiCapabilityRegistry. Las escrituras genéricas están deshabilitadas; las modificaciones solo se ofrecen mediante herramientas tipadas con validación y confirmación.",
          "parameters": {
            "type": "object",
            "properties": {
              "method": { "type": "string", "enum": ["GET"] },
              "path": { "type": "string", "description": "Ruta relativa que empieza por /api/ (sin host ni query string)." },
              "query": { "type": "object", "description": "Parámetros query opcionales." },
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

    private static readonly Regex PersonalIdentifierPattern = new(
        @"(?<!\w)(?:[VEJPG]\s*[-.]?\s*\d{5,12}|\d{5,12})(?!\w)|\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b|(?:\+?58[\s().-]*|0)(?:4\d{2}|2\d{2})[\s().-]*\d{3}[\s().-]*\d{4}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex InvoiceReferencePattern = new(
        @"\b(?:factura|recibo)\s*(?:n(?:ro|umero)?\.?|#)?\s*[:\-]?\s*(?:[A-Z]{1,8}[-/]?\d{3,}[A-Z0-9/\-]*|\d{4,})\b",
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
    private static long _groqPrimaryCooldownUntilUnixSeconds;
    private static long _cloudflareUnavailableUntilUnixSeconds;
    private static long _cloudflarePrimaryCooldownUntilUnixSeconds;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<ChatAssistantController> _logger;
    private readonly IPromptPatientNameRedactor _patientNameRedactor;

    public ChatAssistantController(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<ChatAssistantController> logger,
        IPromptPatientNameRedactor patientNameRedactor)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
        _patientNameRedactor = patientNameRedactor ?? throw new ArgumentNullException(nameof(patientNameRedactor));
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

        // Redact known patient display names from user/tool messages before provider dispatch.
        var redactedPatientNames = await _patientNameRedactor.RedactKnownPatientNamesAsync(
            request.Messages,
            cancellationToken);
        if (redactedPatientNames > 0)
        {
            _logger.LogInformation(
                "Redacted {NameCount} known patient-name occurrence(s) before provider dispatch.",
                redactedPatientNames);
        }

        foreach (var message in request.Messages)
        {
            var validationError = ValidateMessage(message);
            if (validationError is not null)
                return BadRequest(new { message = validationError });
        }

        if (!ChatAssistantPolicyGuard.TrySanitizeConversationMessages(
                request.Messages,
                out var safeMessages,
                out var policyError))
        {
            return BadRequest(new { message = policyError });
        }

        foreach (var message in safeMessages)
            messages.Add(message);

        var payload = new JsonObject
        {
            ["messages"] = messages,
            ["tools"] = JsonNode.Parse(ToolsJson),
            ["tool_choice"] = "auto",
            ["temperature"] = 0,
            ["parallel_tool_calls"] = false,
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

        if (!ChatAssistantPolicyGuard.TryNormalizeProviderCompletion(
                result.Body,
                out var normalizedBody,
                out var completionError))
        {
            _logger.LogWarning("El proveedor devolvió una herramienta no permitida o un contrato inválido: {Reason}", completionError);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { message = "El proveedor devolvió una respuesta que no cumple la política de seguridad del asistente." });
        }

        Response.Headers["X-Chat-Assistant-Provider"] = result.Provider;
        return Content(normalizedBody, "application/json; charset=utf-8");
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

        if (role == "user" && ReadString(content) is string textWithInvoiceReference &&
            InvoiceReferencePattern.IsMatch(textWithInvoiceReference))
        {
            return "El mensaje contiene un número de factura o recibo. Usa la consulta local de ítems de factura; ese número no se envía a los proveedores de IA.";
        }

        if (role == "user" && ReadString(content) is string textWithIdentifiers &&
            PersonalIdentifierPattern.IsMatch(textWithIdentifiers))
        {
            return "El mensaje contiene un posible documento, teléfono o correo personal. No se envían identificadores personales a los proveedores de IA; usa el módulo correspondiente para búsquedas locales.";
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

    private static bool IsSafeApiRequestArguments(string? argumentsJson, out string? error) =>
        ChatAssistantPolicyGuard.IsSafeApiRequestArguments(argumentsJson, out error);

    private async Task<ProviderResult?> GetCompletionAsync(
        JsonObject basePayload,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var groqKey = _configuration["ChatAssistant:Groq:ApiKey"];
        var groqConfigured = !string.IsNullOrWhiteSpace(groqKey);
        var groqUnavailableUntil = Interlocked.Read(ref _groqFallbackUntilUnixSeconds);

        if (groqConfigured && groqUnavailableUntil <= now)
        {
            var primaryModel = GetProviderModel(
                "ChatAssistant:Groq:PrimaryModel",
                "ChatAssistant:Groq:Model",
                "openai/gpt-oss-120b");
            var fallbackModel = GetConfiguredFallbackModel(
                "ChatAssistant:Groq:FallbackModel",
                "openai/gpt-oss-20b");
            var primaryCooldownUntil = Interlocked.Read(ref _groqPrimaryCooldownUntilUnixSeconds);
            var useFallbackModel = primaryCooldownUntil > now ||
                string.Equals(primaryModel, fallbackModel, StringComparison.Ordinal);

            try
            {
                var selectedModel = useFallbackModel ? fallbackModel : primaryModel;
                var groqResult = await SendToGroqAsync(
                    basePayload,
                    groqKey!,
                    selectedModel,
                    cancellationToken);

                if (groqResult.IsSuccess)
                {
                    if (!useFallbackModel)
                        Interlocked.Exchange(ref _groqPrimaryCooldownUntilUnixSeconds, 0L);

                    return groqResult;
                }

                if (!ShouldFallback(groqResult.StatusCode))
                    return groqResult;

                if (useFallbackModel)
                {
                    SetGroqCooldown(groqResult.Body);
                    _logger.LogWarning(
                        "El modelo fallback de Groq no está disponible (HTTP {StatusCode}). Se intentará Cloudflare.",
                        groqResult.StatusCode);
                }
                else if (IsDailyGroqQuota(groqResult.Body))
                {
                    // No gastar otra llamada de Groq cuando la cuota diaria está agotada.
                    SetGroqCooldown(groqResult.Body);
                    _logger.LogWarning(
                        "La cuota diaria de Groq está agotada. Se intentará Cloudflare sin llamar al modelo fallback de Groq.");
                }
                else if (!string.Equals(primaryModel, fallbackModel, StringComparison.Ordinal))
                {
                    SetGroqPrimaryCooldown();
                    _logger.LogWarning(
                        "El modelo primario de Groq no está disponible (HTTP {StatusCode}); se probará el modelo rápido.",
                        groqResult.StatusCode);

                    try
                    {
                        var fallbackResult = await SendToGroqAsync(
                            basePayload,
                            groqKey!,
                            fallbackModel,
                            cancellationToken);

                        if (fallbackResult.IsSuccess)
                            return fallbackResult;

                        SetGroqCooldown(fallbackResult.Body);
                        _logger.LogWarning(
                            "El modelo rápido de Groq tampoco está disponible (HTTP {StatusCode}). Se intentará Cloudflare.",
                            fallbackResult.StatusCode);
                    }
                    catch (HttpRequestException exception)
                    {
                        SetShortGroqCooldown();
                        _logger.LogWarning(exception, "No fue posible conectar con el modelo rápido de Groq. Se intentará Cloudflare.");
                    }
                    catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        SetShortGroqCooldown();
                        _logger.LogWarning(exception, "El modelo rápido de Groq excedió el tiempo de espera. Se intentará Cloudflare.");
                    }
                }
                else
                {
                    SetGroqCooldown(groqResult.Body);
                }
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

        var cloudflareUnavailableUntil = Interlocked.Read(ref _cloudflareUnavailableUntilUnixSeconds);
        if (cloudflareUnavailableUntil > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return null;

        var cloudflarePrimaryModel = GetProviderModel(
            "ChatAssistant:Cloudflare:PrimaryModel",
            "ChatAssistant:Cloudflare:Model",
            "@cf/meta/llama-3.3-70b-instruct-fp8-fast");
        var cloudflareFallbackModel = GetConfiguredFallbackModel(
            "ChatAssistant:Cloudflare:FallbackModel",
            "@cf/openai/gpt-oss-20b");
        var cloudflarePrimaryCooldownUntil =
            Interlocked.Read(ref _cloudflarePrimaryCooldownUntilUnixSeconds);
        var useCloudflareFallback = cloudflarePrimaryCooldownUntil > DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
            string.Equals(cloudflarePrimaryModel, cloudflareFallbackModel, StringComparison.Ordinal);

        try
        {
            var selectedModel = useCloudflareFallback
                ? cloudflareFallbackModel
                : cloudflarePrimaryModel;
            var cloudflareResult = await SendToCloudflareAsync(
                basePayload,
                selectedModel,
                cancellationToken);

            if (cloudflareResult.IsSuccess)
            {
                if (!useCloudflareFallback)
                    Interlocked.Exchange(ref _cloudflarePrimaryCooldownUntilUnixSeconds, 0L);

                return cloudflareResult;
            }

            if (!ShouldFallback(cloudflareResult.StatusCode))
                return cloudflareResult;

            if (useCloudflareFallback ||
                string.Equals(cloudflarePrimaryModel, cloudflareFallbackModel, StringComparison.Ordinal))
            {
                SetCloudflareCooldown(cloudflareResult.Body);
                return cloudflareResult;
            }

            SetCloudflarePrimaryCooldown();
            _logger.LogWarning(
                "El modelo primario de Cloudflare no está disponible (HTTP {StatusCode}); se probará el modelo de emergencia.",
                cloudflareResult.StatusCode);

            try
            {
                var fallbackResult = await SendToCloudflareAsync(
                    basePayload,
                    cloudflareFallbackModel,
                    cancellationToken);

                if (fallbackResult.IsSuccess)
                    return fallbackResult;

                SetCloudflareCooldown(fallbackResult.Body);
                _logger.LogWarning(
                    "El modelo de emergencia de Cloudflare tampoco está disponible (HTTP {StatusCode}).",
                    fallbackResult.StatusCode);
                return fallbackResult;
            }
            catch (HttpRequestException exception)
            {
                SetShortCloudflareCooldown();
                _logger.LogWarning(exception, "No fue posible conectar con el modelo de emergencia de Cloudflare.");
                return null;
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                SetShortCloudflareCooldown();
                _logger.LogWarning(exception, "El modelo de emergencia de Cloudflare excedió el tiempo de espera.");
                return null;
            }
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

    private async Task<ProviderResult> SendToGroqAsync(
        JsonObject basePayload,
        string apiKey,
        string model,
        CancellationToken cancellationToken)
    {
        var payload = (JsonObject)basePayload.DeepClone();
        payload["model"] = model;
        payload.Remove("max_tokens");
        payload["max_completion_tokens"] = GetProviderTokenLimit(
            "ChatAssistant:Groq:MaxCompletionTokens");

        return await SendAsync(GroqEndpoint, apiKey, payload, "Groq", cancellationToken);
    }

    private string GetProviderModel(string primaryKey, string legacyKey, string defaultModel)
    {
        var configuredPrimary = _configuration[primaryKey];
        if (!string.IsNullOrWhiteSpace(configuredPrimary))
            return configuredPrimary.Trim();

        var configuredLegacy = _configuration[legacyKey];
        return string.IsNullOrWhiteSpace(configuredLegacy)
            ? defaultModel
            : configuredLegacy.Trim();
    }

    private string GetConfiguredFallbackModel(string configurationKey, string defaultModel)
    {
        var configuredModel = _configuration[configurationKey];
        return string.IsNullOrWhiteSpace(configuredModel)
            ? defaultModel
            : configuredModel.Trim();
    }

    private async Task<ProviderResult> SendToCloudflareAsync(
        JsonObject basePayload,
        string model,
        CancellationToken cancellationToken)
    {
        var accountId = _configuration["ChatAssistant:Cloudflare:AccountId"]!;
        var apiToken = _configuration["ChatAssistant:Cloudflare:ApiToken"]!;
        var endpoint = string.Format(CloudflareEndpointTemplate, accountId);
        var payload = (JsonObject)basePayload.DeepClone();
        payload["model"] = model;
        payload.Remove("max_completion_tokens");
        payload["max_tokens"] = GetProviderTokenLimit(
            "ChatAssistant:Cloudflare:MaxTokens");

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

    private int GetProviderTokenLimit(string configurationKey)
    {
        var configuredValue = _configuration.GetValue<int?>(configurationKey)
            ?? DefaultProviderTokenLimit;
        return Math.Clamp(configuredValue, MinimumProviderTokenLimit, MaximumProviderTokenLimit);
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

    private static bool IsDailyGroqQuota(string errorBody)
    {
        var normalized = errorBody.ToLowerInvariant();
        return normalized.Contains("per day") ||
               normalized.Contains("daily") ||
               normalized.Contains("tpd") ||
               normalized.Contains("rpd");
    }

    private static void SetGroqPrimaryCooldown() =>
        Interlocked.Exchange(
            ref _groqPrimaryCooldownUntilUnixSeconds,
            DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());

    private static void SetGroqCooldown(string errorBody)
    {
        var until = IsDailyGroqQuota(errorBody)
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

    private static void SetCloudflarePrimaryCooldown() =>
        Interlocked.Exchange(
            ref _cloudflarePrimaryCooldownUntilUnixSeconds,
            DateTimeOffset.UtcNow.AddMinutes(2).ToUnixTimeSeconds());

    private static void SetCloudflareCooldown(string errorBody)
    {
        var normalized = errorBody.ToLowerInvariant();
        var dailyLimit = normalized.Contains("per day") ||
                         normalized.Contains("daily") ||
                         normalized.Contains("neurons") ||
                         normalized.Contains("quota") ||
                         normalized.Contains("tpd") ||
                         normalized.Contains("rpd");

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
