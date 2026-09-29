# Remediación Integral: Íconos Lucide Faltantes y 400 Bad Request en Traslados Quirúrgicos

**Fecha:** 2026-09-29  
**Versión:** 4.0.14  
**Contexto:** Módulo de Pabellón Quirúrgico y Gestión de Pacientes (`SistemaSatHospitalario`)  

---

## 1. Executive Summary

Durante la operación interactiva del **Panel de Detalle Quirúrgico (`panel-detalle-cirugia.component.ts`)**, se diagnosticaron y solucionaron dos anomalías críticas:
1. **Frontend:** Excepciones en el manejador global por íconos no provistos (`arrow-right-left`, `list-plus`, `loader-2`), debido a que sus componentes y alias de Lucide no estaban registrados en el `LucideAngularModule.pick` de la configuración raíz (`app.config.ts`).
2. **Backend:** Respuesta HTTP 400 Bad Request al invocar el endpoint `POST /api/Pabellon/Ordenes/{id}/Traslado`, originada por un `NullReferenceException` en `TrasladarPacienteCirugiaCommandHandler` al consultar `cuenta.AreaClinica.ClasificacionId` (navegación no incluida en EF Core y referencia errónea que evaluaba el área origen en lugar de la cama/quirófano destino).

Ambos problemas fueron corregidos aplicando estrictamente **TDD (Pruebas de Integración xUnit primero)**, patrones de diseño DDD, encapsulación del agregado `OrdenCirugia`, reactividad fluida de Angular Signals y cumplimiento WCAG 2.1 AA.

---

## 2. Diagnóstico de Causa Raíz

### 2.1 Frontend: Proveedor de Íconos Lucide
- **Síntoma:** 
  ```text
  Error: The "arrow-right-left" icon has not been provided by any available icon providers.
  Error: The "list-plus" icon has not been provided by any available icon providers.
  Error: The "loader-2" icon has not been provided by any available icon providers.
  ```
- **Causa Raíz:** En Angular standalone con Lucide v0.577.0, los íconos referenciados por directiva `<lucide-icon name="...">` deben registrarse explícitamente vía `LucideAngularModule.pick({ ... })`. Los íconos `ArrowRightLeft`, `ListPlus`, `CalendarCheck`, `CircleX`, `XCircle`, `Loader2` y `LoaderCircle` estaban omitidos en `app.config.ts`.
- **Riesgo Adicional Detectado:** El `<select>` de la cama en el modal de traslado utilizaba la sintaxis `[(ngModel)]="trasladoCamaId"`, que en Angular sobrescribía el objeto `Signal` por un `string`, rompiendo futuras lecturas reactivas `trasladoCamaId()`.

### 2.2 Backend: 400 Bad Request en `POST /api/Pabellon/Ordenes/{id}/Traslado`
- **Síntoma:**
  ```text
  Failed to load resource: the server responded with a status of 400 (Bad Request)
  [PABELLON] Error en traslado: HttpErrorResponse
  ```
- **Causa Raíz:** En `TrasladarPacienteCirugiaCommandHandler.cs` (línea 78):
  ```csharp
  // CÓDIGO DEFECTUOSO:
  bool esDestinoQuirofano = cuenta.AreaClinica.ClasificacionId == AreaConstants.ClasificacionId_Quirofano;
  ```
  1. `cuenta` se consultaba con `FirstOrDefaultAsync` sin `.Include(c => c.AreaClinica)`, por lo que `cuenta.AreaClinica` siempre era `null`.
  2. Si la cuenta era instanciada al vuelo, `cuenta.AreaClinica` también era `null`.
  3. Lógicamente, la verificación pretendía evaluar si la cama **destino** (`camaArea`) era un Quirófano, pero leía la propiedad del área actual de la cuenta, lanzando `NullReferenceException`.
  4. El controlador capturaba la excepción retornando `BadRequest(new { message = ex.Message })`.

---

## 3. Architectural Blueprint & Ciclo de Vida del Traslado

```mermaid
sequenceDiagram
    autonumber
    actor Enf as Enfermera / Supervisor
    participant UI as PanelDetalleCirugiaComponent
    participant API as PabellonController
    participant Med as MediatR (TrasladarPacienteCirugiaCommand)
    participant DB as MySQL (SatHospitalarioDbContext)

    Enf->>UI: Selecciona Sede y Cama Destino -> Confirmar Traslado
    UI->>API: POST /api/Pabellon/Ordenes/{id}/Traslado
    API->>Med: Send(TrasladarPacienteCirugiaCommand)
    Med->>DB: Cargar OrdenCirugia + Cuenta + Cama Destino (camaArea)
    
    alt Destino es Quirófano (Pre-Quirúrgico)
        Med->>DB: Marcar Cama Origen previa en RetencionQuirurgica
        Med->>DB: Retener Cama en Cuenta (cuenta.AsignarCamaRetenida)
        Med->>DB: Guardar Ubicacion Origen en Orden
        Med->>DB: Marcar Quirófano como Ocupada
        Med->>DB: IniciarEspera() en Orden (si Programada)
    else Destino es Post-Quirúrgico (UCI / Habitación)
        Med->>DB: Liberar Quirófano previo (camaPrevia.Liberar)
        Med->>DB: Liberar Cama Retenida previa si cambia de destino
        Med->>DB: Marcar nueva Cama como Ocupada
        Med->>DB: Limpiar retención (cuenta.AsignarCamaRetenida(null))
        opt Tarifa de Estancia > 0
            Med->>DB: Registrar DetalleServicioCuenta (Hosp/UCI)
        end
    end
    
    Med->>DB: Registrar CirugiaLog inmutable y HistorialObservacion
    Med->>DB: SaveChangesAsync()
    Med-->>API: Task<bool> (true)
    API-->>UI: 200 OK { success: true }
    UI-->>Enf: Modal cerrado, UI actualizada reactivamente
```

---

## 4. Implementación y Remediación Técnica

### 4.1 Backend: Corrección en `TrasladarPacienteCirugiaCommandHandler.cs`
- Consulta segura con `.Include(o => o.CuentaServicio)`.
- Verificación precisa del destino basada en la entidad seleccionada `camaArea`:
  ```csharp
  bool esDestinoQuirofano = camaArea.ClasificacionId == AreaConstants.ClasificacionId_Quirofano 
      || camaArea.SedeId == SeedConstants.SedeId_Cirugia;
  ```
- Incorporación del método de dominio `AsignarUbicacionActual(camaArea.Id, camaArea.SedeId)` en la entidad `OrdenCirugia`.
- Limpieza explícita de `CamaRetenidaId` al concluir el traslado post-quirúrgico.
- Auditoría inmutable de usuario resiliente ante llamadas internas o de sistema.

### 4.2 Frontend: Registro Global de Íconos y Resiliencia en UI
- Registro en `app.config.ts`:
  ```typescript
  importProvidersFrom(LucideAngularModule.pick({
    // ...
    ArrowRightLeft, ListPlus, CalendarCheck, CircleX, XCircle, Loader2, LoaderCircle, Loader
  }))
  ```
- Corrección de binding bidireccional en Signals:
  ```html
  <select
    id="trasladoCamaSelect"
    [attr.aria-label]="esSedeCirugia() ? 'Quirófano o Sala Quirúrgica' : 'Habitación o Cama Destino'"
    [ngModel]="trasladoCamaId()"
    (ngModelChange)="trasladoCamaId.set($event)"
    ...
  >
  ```
- Feedback contextual dentro del modal con `errorTraslado = signal<string | null>(null)` y alerta neón visible, eliminando alertas bloqueantes (`alert(...)`).
- Accesibilidad WCAG 2.1 AA mediante `aria-label` en inputs y controles de selección.

---

## 5. Pruebas Unitarias e Integración (TDD)

Se añadieron dos pruebas de ciclo de vida completo en `PabellonQuirurgicoFullLifecycleIntegrationTests.cs`:
1. `TrasladarPacienteCirugia_PreQuirurgico_TrasladoA_Quirofano_DebeRetenerCamaOrigen_Y_PonerEnEspera`:
   - Valida la retención de la cama de hospitalización previa (`EstadoUbicacion.RetencionQuirurgica`).
   - Valida la ocupación del quirófano y la transición del estado a `EnEspera`.
2. `TrasladarPacienteCirugia_PostQuirurgico_TrasladoA_UCI_DebeLiberarQuirofano_Y_OcuparNuevaCama`:
   - Valida la liberación de la sala quirúrgica (`EstadoUbicacion.Disponible`).
   - Valida la ocupación de la cama de UCI y el despeje de retenciones de cama.

### Resultados de la Terna Obligatoria de Validación:
1. **Backend Build (Release):**
   `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`
   -> **0 Advertencias, 0 Errores**.
2. **TypeScript Estricto (`tsc --noEmit`):**
   `node node_modules/typescript/lib/tsc.js --noEmit`
   -> **0 Errores en todo el árbol de código y pruebas**.
3. **Frontend Production Bundle:**
   `npm run build`
   -> **Compilación completa y optimizada**.
4. **Suite Completa de Pruebas de Integración:**
   `dotnet test tests/SistemaSatHospitalario.IntegrationTests/SistemaSatHospitalario.IntegrationTests.csproj`
   -> **82/82 Pruebas Superadas (100% de éxito)**.
