# Arquitectura de Manejo de Excepciones SOLID: Strategy Pattern & Clean Controllers

**Versión:** SistemaSatHospitalario v4.0.9  
**Fecha:** Septiembre 2026  
**Autor:** Senior Full-Stack Architect (.NET 9 / Clean Architecture)  
**Alcance:** Backend WebAPI, Infrastructure, Controllers, Middleware de Excepciones

---

## 1. Executive Summary

La arquitectura previa presentaba una acumulación de bloques `try-catch` redundantes en los controladores de la WebAPI, dispersando la lógica de mapeo HTTP e infringiendo el principio de Responsabilidad Única (SRP). En lugar de reemplazarlo con un `GlobalExceptionHandler` monolítico acoplado a un `switch/case` o cadenas de `if (ex is ...)` que vulneraría el principio Abierto/Cerrado (OCP), se diseñó e implementó un patrón **Strategy + Chain of Responsibility** extensible mediante la abstracción `IExceptionStrategy`. Esta solución centraliza la traducción de excepciones de dominio, concurrencia, integridad relacional y validaciones hacia códigos HTTP semánticos (400, 404, 409, 500) manteniendo total compatibilidad dual (`{ message, error }`) con el frontend y desinfectando información sensible (PII) en los tickets de auditoría.

---

## 2. Architectural Blueprint

### Diagrama de Secuencia y Despacho de Excepciones

```mermaid
sequenceDiagram
    autonumber
    actor Cliente as Frontend (Angular 19+)
    participant Controller as WebAPI Controller (Clean)
    participant MediatR as MediatR Pipeline / Handler
    participant Middleware as GlobalExceptionHandler (Dispatcher)
    participant Registry as IEnumerable<IExceptionStrategy>
    participant Strategy as Concrete Exception Strategy
    participant Fallback as FallbackSystemErrorStrategy
    participant Audit as Error Ticket Store / DB

    Cliente->>Controller: HTTP Request (POST /api/Billing/CloseAccount)
    Note over Controller: Cero bloques try-catch redundantes
    Controller->>MediatR: Send(Command)
    MediatR-->>Controller: Lanza Excepción (e.g. InvalidOperationException)
    Controller-->>Middleware: Propagación limpia de excepción
    Middleware->>Registry: Iterar estrategias ordenadas por Priority
    Registry->>Strategy: CanHandle(exception)? -> TRUE
    Middleware->>Strategy: HandleAsync(httpContext, exception, cancellationToken)
    Strategy-->>Cliente: HTTP 400 Bad Request { message, error, tipoError }
    
    alt Excepción No Controlada (500)
        Registry-->>Middleware: Ninguna estrategia de dominio aplica
        Middleware->>Fallback: HandleFallbackAsync(httpContext, exception, cancellationToken)
        Fallback->>Fallback: Regex Sanitize PII (Passwords, Tokens, RIF)
        Fallback->>Audit: CreateErrorTicketCommand (MediatR Scoped)
        Fallback-->>Cliente: HTTP 500 Internal Server Error { message, error, ticketId }
    end
```

### Diagrama de Clases (Inversión de Dependencias y OCP)

```mermaid
classDiagram
    class IExceptionStrategy {
        <<interface>>
        +int Priority
        +bool CanHandle(Exception exception)
        +Task<bool> HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    }

    class DomainValidationExceptionStrategy {
        +int Priority = 100
        +bool CanHandle(Exception ex)
        +Task<bool> HandleAsync(...)
    }

    class ArgumentValidationExceptionStrategy {
        +int Priority = 110
        +bool CanHandle(Exception ex)
        +Task<bool> HandleAsync(...)
    }

    class NotFoundExceptionStrategy {
        +int Priority = 120
        +bool CanHandle(Exception ex)
        +Task<bool> HandleAsync(...)
    }

    class ConcurrencyExceptionStrategy {
        +int Priority = 130
        +bool CanHandle(Exception ex)
        +Task<bool> HandleAsync(...)
    }

    class DbIntegrityExceptionStrategy {
        +int Priority = 140
        +bool CanHandle(Exception ex)
        +Task<bool> HandleAsync(...)
    }

    class IFallbackSystemErrorStrategy {
        <<interface>>
        +Task HandleFallbackAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    }

    class FallbackSystemErrorStrategy {
        +Task HandleFallbackAsync(...)
        -string SanitizeSensitiveData(string raw)
    }

    class GlobalExceptionHandler {
        -IEnumerable~IExceptionStrategy~ _strategies
        -IFallbackSystemErrorStrategy _fallbackStrategy
        +ValueTask<bool> TryHandleAsync(...)
    }

    IExceptionStrategy <|.. DomainValidationExceptionStrategy
    IExceptionStrategy <|.. ArgumentValidationExceptionStrategy
    IExceptionStrategy <|.. NotFoundExceptionStrategy
    IExceptionStrategy <|.. ConcurrencyExceptionStrategy
    IExceptionStrategy <|.. DbIntegrityExceptionStrategy
    IFallbackSystemErrorStrategy <|.. FallbackSystemErrorStrategy

    GlobalExceptionHandler --> IExceptionStrategy : Despacha por prioridad
    GlobalExceptionHandler --> IFallbackSystemErrorStrategy : Invoca si ninguna estrategia aplica
```

---

## 3. Core Technical Implementation

### A. Abstracción Estratégica (`IExceptionStrategy`)

```csharp
namespace SistemaSatHospitalario.WebAPI.Infrastructure.Exceptions;

public interface IExceptionStrategy
{
    int Priority { get; }
    bool CanHandle(Exception exception);
    Task<bool> HandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken);
}
```

### B. Despachador Puro Abierto/Cerrado (`GlobalExceptionHandler`)

El manejador global desconoce por completo los detalles de implementación o tipos específicos de error; únicamente orquesta la colección inyectada por el contenedor de dependencias:

```csharp
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IEnumerable<IExceptionStrategy> _strategies;
    private readonly IFallbackSystemErrorStrategy _fallbackStrategy;

    public GlobalExceptionHandler(
        IEnumerable<IExceptionStrategy> strategies,
        IFallbackSystemErrorStrategy fallbackStrategy)
    {
        _strategies = strategies ?? throw new ArgumentNullException(nameof(strategies));
        _fallbackStrategy = fallbackStrategy ?? throw new ArgumentNullException(nameof(fallbackStrategy));
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        foreach (var strategy in _strategies.OrderBy(s => s.Priority))
        {
            if (strategy.CanHandle(exception))
            {
                var handled = await strategy.HandleAsync(httpContext, exception, cancellationToken);
                if (handled) return true;
            }
        }

        await _fallbackStrategy.HandleFallbackAsync(httpContext, exception, cancellationToken);
        return true;
    }
}
```

### C. Estrategias Especializadas Implementadas

1. **`DomainValidationExceptionStrategy` (Prioridad 100):** Captura `InvalidOperationException` emitidas por entidades y reglas de negocio del dominio. Excluye deliberadamente fallos de secuencias LINQ vacías (`Sequence contains no elements`), las cuales constituyen defectos de software e ingresan al fallback 500 con ticket de auditoría.
2. **`ArgumentValidationExceptionStrategy` (Prioridad 110):** Captura `ArgumentException`, `ArgumentNullException`, `ArgumentOutOfRangeException`. Emite HTTP 400 Bad Request.
3. **`NotFoundExceptionStrategy` (Prioridad 120):** Captura `KeyNotFoundException`. Emite HTTP 404 Not Found con `{ tipoError = "RecursoNoEncontrado" }`.
4. **`ConcurrencyExceptionStrategy` (Prioridad 130):** Captura `DbUpdateConcurrencyException`. Emite HTTP 409 Conflict notificando al usuario que recargue los datos antes de reintentar.
5. **`DbIntegrityExceptionStrategy` (Prioridad 140):** Captura `DbUpdateException`. Sanitiza la excepción y responde HTTP 400 Bad Request protegiendo detalles internos del motor MySQL.
6. **`FallbackSystemErrorStrategy`:** Sanitiza cadenas sensibles mediante expresiones regulares (tokens, passwords, contraseñas) y persiste un `ErrorTicket` asíncrono para investigación técnica mediante MediatR en un scope aislado.

### D. Compatibilidad Dual de Payload JSON (Frontend Friendly)

Para asegurar compatibilidad con código frontend existente y nuevo, cada respuesta serializa concurrentemente:
```json
{
  "message": "Descripción amigable del error para toasts y alertas",
  "error": "Misma descripción amigable para componentes legacy",
  "tipoError": "ValidacionDominio | RecursoNoEncontrado | ConflictoConcurrencia | ErrorServidor",
  "ticketId": "ERR-2026-09-XXXX" // En caso de errores 500
}
```

---

## 4. Controladores Limpios y Cohesivos

Tras la aplicación del patrón, los controladores actúan como puntos de entrada delgados (Thin Controllers) dedicados exclusivamente a:
1. Enriquecer el contexto de seguridad (`User.GetUserId()`, `User.GetUserName()`).
2. Despachar a MediatR (`_mediator.Send(command/query)`).
3. Retornar `Ok(...)`, `Created(...)`, `NoContent(...)`.

Controladores saneados de bloques `try-catch` repetitivos:
- `BillingController` (19 endpoints saneados)
- `CajaController` (4 endpoints saneados)
- `AppointmentsController` (1 endpoint saneado)
- `CuentasPorPagarController` (5 cascadas saneadas)
- `ReceivablesController` (2 endpoints saneados)
- `ReciboFacturaController` (3 endpoints saneados)
- `ImagingController` (SaveChangesAsync saneado)
- `InventoryController` (GetKardex, Descarte, EnvioSubArea, RecordMovement saneados)

---

## 5. Security & Reliability Analysis

1. **No Data Leakage / PII Sanitization:** Ninguna contraseña, hash de autenticación o token Bearer viaja en la respuesta o queda registrado en logs sin enmascarar.
2. **Concurrencia Optimista Protegida:** Conflictos de versión en transacciones simultáneas se resuelven con HTTP 409 semántico, evitando corrupción silenciosa o estados indeterminados en facturación e inventario.
3. **Resiliencia de Scope:** Si la base de datos se encuentra temporalmente no disponible al momento de registrar el ticket de error en `FallbackSystemErrorStrategy`, la estrategia realiza un fallback degradado a `ILogger` sin bloquear la respuesta HTTP al cliente.

---

## 6. Senior Recommendations & Future Extensions

1. **Extensión OCP sin Toques al Núcleo:** Cualquier nuevo subdominio (e.g. Laboratorio, UCI) que defina excepciones específicas (e.g. `MuestraVencidaException`) solo requiere crear una nueva clase `MuestraVencidaStrategy : IExceptionStrategy` y registrarla en DI (`services.AddSingleton<IExceptionStrategy, MuestraVencidaStrategy>()`). El `GlobalExceptionHandler` y los controladores permanecerán 100% inalterados.
2. **Alertas en Tiempo Real:** Extender `FallbackSystemErrorStrategy` para emitir notificaciones webhook automáticas a canales de soporte crítico cuando se capturen errores 500 recurrentes.
