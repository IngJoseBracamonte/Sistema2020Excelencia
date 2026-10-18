# Arquitectura y Diseño: Módulo de Responsables de Ingreso, Reportes y Compromisos de Pago

## 1. Resumen Ejecutivo (Executive Summary)

El presente módulo introduce una gestión dinámica, resiliente y no-bloqueante para la captura, persistencia y visualización del **Responsable / Acompañante Legal (Garante)** en los episodios clínicos de admisión hospitalaria (Emergencia, Hospitalización y UCI).

Cumpliendo con los estándares de **Tercera Forma Normal (3FN)** y la **Integridad Absoluta del Sistema Legacy**, la información del responsable se asocia a la instancia del episodio (`CuentaServicios`) en la base de datos moderna `SatHospitalario`. Esto previene sobreescrituras en pacientes crónicos o pediátricos que acudan con acompañantes distintos a lo largo del tiempo, y alimenta automáticamente los **Compromisos de Pago (Cuentas por Cobrar)** y los **Reportes Clínicos y Financieros (Egreso y Recibos)** sin duplicar digitación.

---

## 2. Blueprint Arquitectónico y Diagrama de Secuencia

```mermaid
sequenceDiagram
    autonumber
    actor Operador as Admisión / Enfermería
    participant UI as Angular (Cierre-Cuenta / Enfermería)
    participant API as WebAPI (.NET 9 / BillingController)
    participant MediatR as MediatR CQRS Handlers
    participant DB as MySQL (SatHospitalario)
    participant CxC as Cuentas por Cobrar / Compromisos
    participant Print as PrintService (Reportes / Recibos)

    Operador->>UI: Ingresa Paciente (Paso 1)
    alt Paciente Menor de Edad (< 18 años)
        UI-->>Operador: Alerta Proactiva + Sugiere Anexar Tutor
    end
    Operador->>UI: Activa Toggle "Con Responsable" (Opcional)
    Operador->>UI: Ingresa Nombres, Doc, Parentesco, Teléfono y Flags
    UI->>API: POST /api/Billing/abrir-cuenta (Payload con ResponsableDto)
    API->>MediatR: Send(AbrirCuentaClinicaCommand)
    MediatR->>DB: Persiste CuentaServicios + ResponsableIngreso (FK CuentaServicioId)
    DB-->>UI: Cuenta Creada Exitosamente

    Note over UI,CxC: Flujo Financiero y Legal Posterior
    CxC->>API: GET /api/Receivables/pending
    API->>DB: Query CuentaServicios JOIN ResponsablesIngreso
    DB-->>CxC: PendingARDto con ResponsableNombre, Cedula, Telefono
    Operador->>CxC: Clic en "Crear Compromiso"
    CxC-->>Operador: Modal pre-llenado 100% con datos del Garante

    Note over UI,Print: Emisión de Reportes
    Operador->>UI: Emite Reporte de Egreso / Recibo
    UI->>Print: generateDischargeReportHtml(..., responsable)
    Print-->>Operador: Documento Legal impreso con Ficha de Garante
```

---

## 3. Modelo de Dominio y Persistencia Relacional (3FN)

### 3.1. Entidad de Dominio `ResponsableIngreso`
Ubicación: `src/SistemaSatHospitalario.Core.Domain/Entities/Admision/ResponsableIngreso.cs`

- **Identidad**: GUID propio (`Id`).
- **Relación Relacional Estricta**: `CuentaServicioId` (Foreign Key hacia `CuentaServicios` con eliminación en cascada).
- **Atributos Atómicos**:
  - `NombresApellidos`: Nombre completo del garante o tutor.
  - `CedulaPasaporte`: Documento de identidad.
  - `Parentesco`: Vínculo familiar o legal (Madre, Padre, Cónyuge, Hijo(a), Hermano(a), Tutor Legal, Otro).
  - `TelefonoPrincipal`: Celular con código normalizado (`0414-XXXXXXX`).
  - `TelefonoSecundario`: Teléfono fijo o alternativo opcional.
  - `DireccionHabitacion`: Dirección de residencia del garante.
  - `EsGaranteFinanciero`: Bandera de responsabilidad contractual para compromisos y pagarés.
  - `EsContactoEmergencia`: Bandera para comunicación médica urgente.
  - `FechaRegistro`: Timestamp de auditoría inmutable.

### 3.2. Mapeo EF Core y Fluent API
Ubicación: `src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs`

```csharp
modelBuilder.Entity<ResponsableIngreso>(entity =>
{
    entity.ToTable("ResponsablesIngreso");
    entity.HasKey(e => e.Id);
    entity.Property(e => e.NombresApellidos).IsRequired().HasMaxLength(200);
    entity.Property(e => e.CedulaPasaporte).IsRequired().HasMaxLength(50);
    entity.Property(e => e.Parentesco).IsRequired().HasMaxLength(100);
    entity.Property(e => e.TelefonoPrincipal).IsRequired().HasMaxLength(50);
    entity.Property(e => e.TelefonoSecundario).HasMaxLength(50);
    entity.Property(e => e.DireccionHabitacion).HasMaxLength(300);

    entity.HasOne(e => e.CuentaServicio)
          .WithOne(c => c.ResponsableIngreso)
          .HasForeignKey<ResponsableIngreso>(e => e.CuentaServicioId)
          .OnDelete(DeleteBehavior.Cascade);

    entity.HasIndex(e => e.CuentaServicioId).IsUnique();
});
```

Migración generada: `20261018190544_AddResponsableIngresoEntity.cs`.

---

## 4. Endpoints y Capa de Aplicación (CQRS)

1. **`AbrirCuentaClinicaCommand`**: Soporta el sub-DTO `ResponsableIngresoDto? Responsable`. Si viene presente, invoca `cuenta.AsignarResponsableIngreso(...)` y persiste la entidad.
2. **`RegistrarOActualizarResponsableCuentaCommand`**: Permite asignar o actualizar el responsable de una cuenta abierta existente sin reabrirla.
   - Endpoint: `POST /api/Billing/cuentas/{cuentaId}/responsable`
3. **`GetResponsablePorCuentaQuery`**: Devuelve el responsable actual asignado a la cuenta.
   - Endpoint: `GET /api/Billing/cuentas/{cuentaId}/responsable`
4. **`GetPendingARQueryHandler`**: Proyecta `ResponsableNombre`, `ResponsableCedula`, `ResponsableParentesco`, `ResponsableTelefono` y `ResponsableDireccion` en cada cuenta por cobrar (`PendingARDto`).

---

## 5. Experiencia de Usuario en Frontend (Angular 19+)

### 5.1. Ingreso Dinámico y No-Bloqueante
- **Adulto sin acompañante**: El switch permanece en "El Paciente es Titular" y no se solicita ningún campo adicional.
- **Menor de edad**: Si `fechaNacimiento` indica menos de 18 años, el sistema calcula de forma reactiva `esMenorDeEdad = computed(...)`, muestra una alerta informativa amigable y ofrece el botón "Anexar Ahora".
- **Captura Flexible**: Incluye selector de código de área venezolano (`0414`, `0424`, `0412`, etc.) y validaciones amigables.

### 5.2. Visualización y Edición en Caliente
- En la tarjeta lateral de paciente activo (`cierre-cuenta.component.html`), se renderiza un widget neón:
  - Nombre del responsable con badge de parentesco.
  - Cédula de identidad.
  - Teléfono clickeable con protocolo `tel:` para llamada directa en 1 clic.
  - Badges de Garante Financiero y Contacto de Emergencia.
  - Botón "Editar" / "Asignar" que abre un modal flotante sin recargar la página.

### 5.3. Compromisos de Pago (Cuentas por Cobrar)
- En `receivables.component.ts`, la función `openCompromiso(ar)` pre-llena de forma transparente:
  - `titularNombre = ar.responsableNombre || ar.pacienteNombre`
  - `titularCedula = ar.responsableCedula || ar.pacienteCedula`
  - `titularTelefono = ar.responsableTelefono || ar.pacienteTelefono`
  - `titularDireccion = ar.responsableDireccion || ''`
- Ahorra el 100% del tipeo repetitivo al cajero y elimina errores de digitación en pagarés legales.

### 5.4. Reportes de Egreso y Recibos
- En `PrintService`, el método `generateDischargeReportHtml` incorpora el bloque destacado de Responsable Legal y Garante en la Ficha de Egreso.
- `ReceiptPrintData` imprime el garante y su teléfono en los comprobantes de pago cuando aplique.

---

## 6. Cobertura de Pruebas Unitarias (TDD)

- `ResponsableIngresoTests.cs` (9/9 pruebas pasando): Invariantes de dominio, validaciones de teléfono, nombres y actualización de datos.
- `ResponsableCuentaHandlerTests.cs` (4/4 pruebas pasando): Handlers de creación, actualización y consulta de responsables en cuentas.
- `CuentaPorCobrarSyncAndDeduplicationTests.cs` (5/5 pruebas pasando): Proyección relacional de responsables hacia `PendingARDto`.
- `BillingAndEnfermeriaAccountTests.cs` (6/6 pruebas pasando): Integración de apertura de cuenta con acompañante.
- **Total Suite**: 293/293 pruebas pasando sin errores.
