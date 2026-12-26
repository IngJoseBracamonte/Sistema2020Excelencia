using Serilog;
using System.Globalization;
using Serilog.Events;
using SistemaSatHospitalario.Core.Application;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Infrastructure;
using SistemaSatHospitalario.WebAPI;
using SistemaSatHospitalario.WebAPI.Extensions;
using SistemaSatHospitalario.WebAPI.Infrastructure;
using System.IdentityModel.Tokens.Jwt;
using Scalar.AspNetCore;

using SistemaSatHospitalario.WebAPI.Infrastructure.Json;

// [SEC-004] Standardize Claim Mapping (V14.1 Senior Patch)
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();

// [PHASE-1] Serilog Configuration
if (!Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")?.Equals("Testing", StringComparison.OrdinalIgnoreCase) ?? true)
{
    Log.Logger = new LoggerConfiguration()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.Console()
        .WriteTo.File("Logs/log-.txt", rollingInterval: RollingInterval.Day)
        .CreateLogger();
}
else
{
    Log.Logger = new LoggerConfiguration()
        .WriteTo.Console()
        .CreateLogger();
}
try 
{
    Log.Information("Iniciando Sistema Sat Hospitalario v{Version} (Cloud-Native Mode)...", SistemaSatHospitalario.Core.Domain.Constants.SystemVersionInfo.FullVersion);
    Log.Information("Último cambio aplicado: [{Version}] {LastChange} ({Date})", 
        SistemaSatHospitalario.Core.Domain.Constants.SystemVersionInfo.FullVersion, 
        SistemaSatHospitalario.Core.Domain.Constants.SystemVersionInfo.LastChange,
        SistemaSatHospitalario.Core.Domain.Constants.SystemVersionInfo.ReleaseDate);
    
    var builder = WebApplication.CreateBuilder(args);
    builder.Host.UseSerilog();

    // V12.6 Dynamic App.config Connection Override Strategy
    try
    {
        var connectionStrings = builder.Configuration.GetSection("ConnectionStrings");
        foreach (var cs in connectionStrings.GetChildren())
        {
            var originalValue = cs.Value;
            if (string.IsNullOrEmpty(originalValue) || cs.Key.Equals("Redis", StringComparison.OrdinalIgnoreCase)) continue;

            // Render/runtime environment variables must remain authoritative.
            // Never replace managed cloud hosts with legacy LAN values from Laboratorio/App.config.
            var environmentVariableName = $"ConnectionStrings__{cs.Key}";
            if (Environment.GetEnvironmentVariable(environmentVariableName) is not null)
            {
                Log.Information("[CONFIG] Preserving environment-provided ConnectionStrings:{Key}.", cs.Key);
                continue;
            }

            var resolvedValue = SistemaSatHospitalario.Infrastructure.Common.Helpers.ConnectionStringHelper.ResolveConnectionStringWithAppConfig(originalValue);
            if (originalValue != resolvedValue)
            {
                builder.Configuration[$"ConnectionStrings:{cs.Key}"] = resolvedValue;
                Log.Information("[CONFIG] Overrode ConnectionStrings:{Key} with values from App.config", cs.Key);
            }
        }
    }
    catch (Exception ex)
    {
        Log.Error(ex, "Failed to resolve connection strings from App.config");
    }

    // Core Services
    builder.AddServiceDefaults(); // Aspire
    builder.Services.AddRouting(options => 
    {
        options.LowercaseUrls = true;
        options.LowercaseQueryStrings = true; // Recomendado para los parámetros de URL
    });
    builder.Services.AddOpenApi();
    builder.Services.AddHttpClient("ChatAssistant", client => client.Timeout = TimeSpan.FromSeconds(45));
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
            options.JsonSerializerOptions.Converters.Add(new NullableGuidJsonConverter());
            options.JsonSerializerOptions.Converters.Add(new GuidJsonConverter());
            options.JsonSerializerOptions.Converters.Add(new NullableDateTimeJsonConverter());
            options.JsonSerializerOptions.Converters.Add(new DateTimeJsonConverter());
        });

    // Business & Data Layers
    builder.Services.AddApplicationServices();
    builder.Services.AddInfrastructureServices(builder.Configuration);

    // Abstractions
    builder.Services.AddCustomRateLimiting();
    builder.Services.AddCustomForwardedHeaders();
    builder.Services.AddCustomCors(builder.Configuration, "AngularPolicy");
    builder.Services.AddCustomDataProtection(builder.Configuration);
    builder.Services.AddCustomIdentityAndJwt(builder.Configuration, builder.Environment.IsDevelopment());
    builder.Services.AddCustomHealthChecks();
    builder.Services.AddCustomCaching(builder.Configuration);
    builder.Services.AddSignalR()
        .AddJsonProtocol(options =>
        {
            options.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        });
    
    // Notification Services
    builder.Services.AddScoped<SistemaSatHospitalario.Core.Application.Common.Interfaces.ITasaNotificationService, TasaNotificationService>();

    // Background Processing
    builder.Services.AddHostedService<SystemOptimizationService>();
    builder.Services.AddHostedService<LegacyOrderStatusWorker>();
    builder.Services.AddExceptionHandlingStrategies();
    builder.Services.AddProblemDetails();

    var app = builder.Build();

    // Middleware Pipeline
    app.MapDefaultEndpoints();
    app.UseForwardedHeaders();
    app.UseExceptionHandler();

    var deployMode = app.Configuration["DeploymentSettings:Mode"] ?? "Local";

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference(options => 
        {
            options.WithTitle("Sistema Sat Hospitalario API (Senior Dashboard)")
                   .WithDefaultHttpClient(Scalar.AspNetCore.ScalarTarget.CSharp, Scalar.AspNetCore.ScalarClient.HttpClient);
        });
    }
    else if (!deployMode.Equals("Docker", StringComparison.OrdinalIgnoreCase))
    {
        // Solo redirigir a HTTPS si NO estamos en Docker (ej. Cloud Native manual)
        app.UseHttpsRedirection();
        app.UseHsts();
    }

    app.UseCustomSecurityHeaders();

    // Database Initialization (Robust Loop)
    if (!app.Environment.IsEnvironment("Testing"))
    {
        var skipMigrations = app.Configuration.GetValue<bool>("DeploymentSettings:SkipMigrations");
        if (skipMigrations)
        {
            Log.Information("[DEPLOYMENT] Se omitió la inicialización y migración automática de la base de datos por configuración.");
        }
        else
        {
            await app.UseDatabaseInitializationAsync();
        }
    }

    app.UseRouting();
    app.UseRateLimiter();
    app.UseCors("AngularPolicy");
    app.UseAuthentication();
    app.UseAuthorization();

    // Hora del servidor para fechas operativas del Frontend. No depende del reloj del dispositivo cliente.
    app.MapGet("/api/system/server-time", async (
        IServerTimeProvider serverTimeProvider,
        CancellationToken cancellationToken) =>
    {
        var now = await serverTimeProvider.GetNowAsync(cancellationToken);
        var timeZone = TimeZoneInfo.Local;

        return Results.Ok(new
        {
            date = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dateTime = now.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture),
            timeZoneId = timeZone.Id,
            utcOffset = timeZone.GetUtcOffset(now).ToString()
        });
    }).AllowAnonymous();

    app.MapControllers();
    app.MapCustomHubs();

    // [TELEMETRY] Direct Minimal API for Frontend Logs (Bypass Controller Issues)
    app.MapPost("/api/diagnostics/logs", (LogPayload payload, ILogger<Program> logger) => {
        switch (payload.Level?.ToLower())
        {
            case "error": logger.LogError("[FE-ERROR] {Message} | Context: {Context}", payload.Message, payload.Context); break;
            case "warning": logger.LogWarning("[FE-WARN] {Message}", payload.Message); break;
            default: logger.LogInformation("[FE-INFO] {Message}", payload.Message); break;
        }
        return Results.Ok(new { Success = true });
    }).AllowAnonymous();

    await app.RunAsync();
}
catch (Exception ex)
{
    try
    {
        var tempErrorPath = Path.Combine(Path.GetTempPath(), "startup_error.txt");
        await File.WriteAllTextAsync(tempErrorPath, ex.ToString());
    }
    catch
    {
        // Ignorar fallos de escritura en disco para no enmascarar la excepción original
    }

    Log.Fatal(ex, "El sistema falló durante el arranque.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

namespace SistemaSatHospitalario.WebAPI
{
    public class LogPayload
    {
        public string Level { get; set; } = "info";
        public string Message { get; set; } = string.Empty;
        public object? Context { get; set; }
    }
}

public partial class Program
{
    protected Program() { }
}
