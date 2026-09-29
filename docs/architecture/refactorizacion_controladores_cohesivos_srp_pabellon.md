# Arquitectura: Refactorización a Controladores Cohesivos por Subdominio (Pabellón Quirúrgico)

## 1. Executive Summary
La descomposición del "God Controller" `PabellonController` en controladores altamente cohesivos resuelve de raíz las violaciones al Principio de Responsabilidad Única (**SRP**) y el Principio Abierto/Cerrado (**OCP**), preservando el desacoplamiento de negocio provisto por MediatR. Se dividió la superficie HTTP en 5 subdominios funcionales independientes sin alterar las rutas ni los contratos de consumo del frontend Angular. Adicionalmente, se eliminó el boilerplate repetitivo de bloques `try-catch` mediante la interceptación semántica de excepciones de dominio en `GlobalExceptionHandler` y se centralizó el control de acceso en `AuthorizationConstants.PersonalQuirurgico`.

---

## 2. Architectural Blueprint

### Diagrama de Descomposición por Subdominio REST

```mermaid
graph TD
    Client["Frontend Angular 19+ (PabellonService)"]

    subgraph API_Layer ["Capa WebAPI (ASP.NET Core .NET 9)"]
        direction TB
        OC["PabellonOrdenesController<br/>[api/Pabellon/Ordenes, Calendario, Pacientes]"]
        IC["PabellonInsumosController<br/>[api/Pabellon/AsignarKit, Devoluciones, Extras]"]
        RC["PabellonRequisitosController<br/>[api/Pabellon/RequisitosCatalogo, Checklist]"]
        TC["PabellonTrasladosController<br/>[api/Pabellon/Ordenes/{id}/Traslado]"]
        FC["PabellonFinanzasController<br/>[api/Pabellon/ActualizarHonorariosYPrecios, CargoExtra]"]
        GEH["GlobalExceptionHandler<br/>(400 Bad Request para excepciones de dominio)"]
    end

    subgraph DTOs_Layer ["DTOs Especializados (WebAPI/DTOs/Pabellon)"]
        D1["TrasladarPacienteCirugiaRequest"]
        D2["ToggleRequisitoRequest"]
        D3["AddRequisitoToOrdenCirugiaRequest"]
    end

    subgraph App_Layer ["Capa de Aplicación (MediatR CQRS)"]
        direction TB
        M["IMediator Pipeline"]
        H1["Commands & Queries de Órdenes"]
        H2["Commands & Queries de Insumos & Kárdex"]
        H3["Commands & Queries de Requisitos"]
        H4["Commands de Traslado y Asignación de Camas"]
        H5["Commands de Costos y Facturación"]
    end

    Client -->|HTTP GET/POST/PATCH/DELETE| OC
    Client -->|HTTP POST| IC
    Client -->|HTTP GET/POST/DELETE/PATCH| RC
    Client -->|HTTP POST| TC
    Client -->|HTTP POST| FC

    TC -.-> D1
    RC -.-> D2
    RC -.-> D3

    OC --> M
    IC --> M
    RC --> M
    TC --> M
    FC --> M

    M --> H1
    M --> H2
    M --> H3
    M --> H4
    M --> H5

    API_Layer -.-> GEH
```

---

## 3. Subdominios y Responsabilidades Segregadas

| Controlador Cohesivo | Subdominio y Responsabilidad Única (SRP) | Rutas y Verbos HTTP Atendidos |
| :--- | :--- | :--- |
| **`PabellonOrdenesController`** | Gestión del ciclo de vida de órdenes, agenda y programación quirúrgica. | `GET api/Pabellon/Ordenes`<br/>`GET api/Pabellon/Calendario`<br/>`GET api/Pabellon/Pacientes`<br/>`GET api/Pabellon/Ordenes/{id}`<br/>`POST api/Pabellon/Ordenes`<br/>`POST api/Pabellon/Ordenes/Estado`<br/>`POST api/Pabellon/Reprogramar` |
| **`PabellonInsumosController`** | Logística quirúrgica: kits predefinidos, solicitudes ad-hoc y devoluciones a almacén. | `POST api/Pabellon/AsignarKit`<br/>`POST api/Pabellon/DevolucionInsumo`<br/>`POST api/Pabellon/SolicitarInsumoExtra`<br/>`POST api/Pabellon/DespacharSolicitudExtra`<br/>`POST api/Pabellon/DevolucionMasiva` |
| **`PabellonRequisitosController`** | Catálogo DB-Driven de requisitos y checklist preoperatorio de seguridad del paciente. | `GET api/Pabellon/RequisitosCatalogo`<br/>`POST api/Pabellon/RequisitosCatalogo`<br/>`POST api/Pabellon/Ordenes/{id}/Requisitos`<br/>`DELETE api/Pabellon/Ordenes/{id}/Requisitos/{reqId}`<br/>`DELETE api/Pabellon/Ordenes/{id}/Requisitos`<br/>`PATCH api/Pabellon/Ordenes/{id}/Requisitos/{reqId}` |
| **`PabellonTrasladosController`** | Movimiento físico de pacientes, retención/liberación de camas e ingreso a quirófano/UCI. | `POST api/Pabellon/Ordenes/{id}/Traslado` |
| **`PabellonFinanzasController`** | Imputación financiera: honorarios de N médicos, derechos de sala y cargos extras. | `POST api/Pabellon/ActualizarHonorariosYPrecios`<br/>`POST api/Pabellon/CargoExtra` |

---

## 4. Core Technical Implementation

### A. Eliminación de Boilerplate `try-catch` en Controladores
Los controladores ya no capturan excepciones genéricas ni duplican código defensivo. Delegaron el manejo a `GlobalExceptionHandler`:

```csharp
// GlobalExceptionHandler.cs
if (exception is InvalidOperationException || exception is ArgumentException || exception is KeyNotFoundException)
{
    _logger.LogWarning(exception, "Domain/Validation exception captured at {RequestPath}: {Message}", httpContext.Request.Path, exception.Message);
    httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
    await httpContext.Response.WriteAsJsonAsync(new { message = exception.Message }, cancellationToken);
    return true;
}
```

Esto permite que los métodos de los controladores mantengan máxima legibilidad y foco directo:
```csharp
[HttpPost("Ordenes")]
[ProducesResponseType(StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
public async Task<IActionResult> CrearOrden([FromBody] CrearOrdenCirugiaCommand command)
{
    command.UsuarioCreacion = CurrentUser;
    var result = await _mediator.Send(command);
    return Ok(new { id = result });
}
```

### B. Extracción de Modelos DTO
Los DTOs que antes residían al pie del archivo del controlador se extrajeron a clases independientes en `SistemaSatHospitalario.WebAPI.DTOs.Pabellon`:
- `TrasladarPacienteCirugiaRequest.cs`
- `ToggleRequisitoRequest.cs`
- `AddRequisitoToOrdenCirugiaRequest.cs`

### C. Normalización de Políticas de Autorización
Se reemplazó la concatenación manual de cadenas en `[Authorize]` por la constante centralizada de dominio:
```csharp
// AuthorizationConstants.cs
public const string PersonalQuirurgico = AdminRoles + "," + Medico + "," + AsistenteHospitalario + "," + AsistenteEmergencia + "," + Cajero + "," + Supervisor;

// En cada controlador cohesivo:
[Authorize(Roles = AuthorizationConstants.PersonalQuirurgico)]
```

---

## 5. Security & Reliability Analysis
1. **Compatibilidad Hacia Atrás (Zero Breaking Changes)**: Todas las URIs base `api/Pabellon/...` continúan operando exactamente en las mismas rutas esperadas por `pabellon.service.ts` y las pruebas e2e.
2. **Resiliencia en Manejo de Errores**: Las excepciones de reglas de negocio (`InvalidOperationException`) ya no generan tickets 500 en logs de auditoría; se transforman de forma homogénea en HTTP 400 Bad Request con mensaje contextual para el usuario.
3. **Auditoría e Identidad Segura**: Cada controlador cohesivo extrae el usuario autenticado a través del helper `CurrentUser` (`ClaimTypes.Name` o `Identity.Name`), inyectándolo en los comandos MediatR antes de su ejecución.

---

## 6. Cobertura de Pruebas Unitarias e Integración (TDD)
Se diseñó la suite `PabellonCohesiveControllersTests.cs` en `SistemaSatHospitalario.IntegrationTests.Features` con 5 pruebas que verifican exhaustivamente la interacción HTTP real con los nuevos controladores:
- `PabellonOrdenesController_GetEndpoints_ReturnSuccess`: Valida `/api/Pabellon/Ordenes`, `/api/Pabellon/Calendario` y `/api/Pabellon/Pacientes`.
- `PabellonRequisitosController_CatalogoEndpoints_WorkProperly`: Valida `GET` y `POST` a `/api/Pabellon/RequisitosCatalogo`.
- `PabellonInsumosController_DevolucionMasiva_NonExistentSurgery_ReturnsBadRequestViaGlobalHandler`: Valida la respuesta HTTP 400 y serialización `{ message }`.
- `PabellonFinanzasController_ActualizarHonorarios_NonExistentSurgery_ReturnsSuccessFalse`: Valida el endpoint de finanzas ante orden inexistente.
- `PabellonTrasladosController_TrasladarPaciente_NonExistentSurgery_ReturnsBadRequestViaGlobalHandler`: Valida el endpoint de traslados y el payload DTO.

**Total de Pruebas Integradas**: 87/87 superadas (0 fallos, 0 errores).
