# Remediación: Normalización de Horarios en Agenda y Desacoplamiento de Montos en Control de Citas

## 1. Executive Summary
Este documento describe la resolución técnica de dos anomalías operativas críticas en el módulo de Citas y Facturación:
1. **Desfase horario y bloqueo visual en agenda**: Las citas agendadas mutaban su hora a `00:00` / `00:30` en base de datos y Control de Citas, dejando el bloque horario original en estado "Libre" pero impidiendo reservas posteriores por colisión oculta.
2. **Arrastre indebido de servicios adicionales en Control de Citas**: Al facturar consultas junto con otros conceptos clínicos (ej. ecocardiogramas, medicamentos o insumos), Control de Citas acumulaba el total completo de la cuenta ($130) en vez de reflejar únicamente el importe de la consulta médica ($60).

---

## 2. Diagnóstico y Causa Raíz

### 2.1 Desfase Horario (Horas a `00:00` / `00:30`)
- **Backend (`GlobalJsonConverters.cs`)**:
  Los serializadores `DateTimeJsonConverter` y `NullableDateTimeJsonConverter` agregaban indiscriminadamente el sufijo `'Z'` (`yyyy-MM-ddTHH:mm:ss.fffZ`) a todas las fechas, incluso aquellas con `DateTimeKind.Unspecified` o local, indicando falsamente a los clientes que la hora representaba UTC (Tiempo Universal Coordinado).
- **Frontend (`FacturacionComponent.ts`)**:
  Al invocar `new Date(slot.hora)`, el motor JavaScript interpretaba la `'Z'` como UTC y aplicaba el offset del huso horario del cliente, restando horas y transformando un turno de las `08:00` en `00:00` y `08:30` en `00:30`.
- **Efecto en la Agenda (`GetDoctorScheduleQueryHandler`)**:
  El servidor generaba los slots de atención de `08:00` a `18:30` e intentaba encontrar citas mediante `c.HoraPautada == current`. Como en la base de datos la cita estaba registrada a las `00:00:00`, la comparación fallaba y el slot `08:00 - 08:30` se mostraba visualmente como **`LIBRE`**. Sin embargo, al intentar seleccionarlo de nuevo, el comando de reserva detectaba la cita existente a las `00:00:00` y arrojaba excepción bloqueando la acción.

### 2.2 Arrastre de Montos en Control de Citas (`GetControlCitasQueryHandler`)
- En `GetControlCitasQueryHandler.cs`, la consulta sumaba todos los registros de `DetallesServicioCuenta` de la `CuentaServicioId` sin filtrar por categoría.
- En cuentas con servicios mixtos (ej. `CONSULTA CIRUGIA GENERAL` $60 + `ECOCARDIOGRAMA` $70), el DTO devolvía `MontoUSD = 130.00`.

---

## 3. Solución Arquitectónica Implementada

```mermaid
sequenceDiagram
    participant UI as Facturación (Angular 19)
    participant API as WebAPI (.NET 9)
    participant DB as Base de Datos (MySQL)

    Note over UI,API: Selección de Horario sin Mutación de Zona Horaria
    UI->>API: POST /api/Billing/CargarServicio (horaCita: "2026-11-02T08:00:00")
    API->>DB: INSERT CitaMedica (HoraPautada: 2026-11-02 08:00:00)
    Note over API,DB: Hora persistida con precisión de reloj local hospitalario

    Note over UI,API: Consulta de Control de Citas
    UI->>API: GET /api/admision/expediente/citas?date=2026-11-02
    API->>DB: SELECT CitasMedicas + DetallesServicioCuenta WHERE TipoServicioId == Medico
    API-->>UI: Retorna ControlCitasDto (Hora: "2026-11-02T08:00:00", MontoUSD: 60.00)
    Note over UI: Visualización limpia: 08:00 | Monto: $60.00
```

### 3.1 Corrección de Serialización JSON (`GlobalJsonConverters.cs`)
- Fechas locales (`DateTimeKind.Unspecified` o `Local`) se serializan como ISO 8601 local sin sufijo `Z` (`yyyy-MM-ddTHH:mm:ss`).
- Fechas explícitamente UTC preservan el sufijo `Z`.
- En deserialización se emplea `DateTimeStyles.RoundtripKind` y `DateTimeStyles.None` para evitar conversiones forzosas a UTC.

### 3.2 Extracción Inmune a Zonas Horarias en Frontend (`FacturacionComponent.ts`)
- En `seleccionarTurno`, se extraen los componentes de fecha y hora directamente de la cadena (`slot.hora.split('T')`), garantizando que la hora elegida por el operador (`08:00`) se envíe íntegra al backend sin ser alterada por el navegador.

### 3.3 Filtro Estricto de Consultas en Control de Citas (`GetControlCitasQuery.cs`)
- Se reemplazó la agregación total de la cuenta por una consulta filtrada:
  ```csharp
  var matchingDetails = detallesConsultas
      .Where(d => d.CuentaServicioId == cita.CuentaServicioId &&
                 (d.MedicoResponsableId == cita.MedicoId || 
                  (!d.MedicoResponsableId.HasValue && d.TipoServicioId == TipoServicioConstants.Medico)))
      .ToList();
  ```
- Excluye automáticamente insumos, medicamentos, estudios de laboratorio y servicios de imagenología.

---

## 4. Evidencia de Pruebas y Certificación

1. **Pruebas Unitarias xUnit**:
   - `GlobalJsonConvertersTests.DateTimeJsonConverter_Should_Serialize_UnspecifiedDateTime_Without_Z_Suffix`: Superada.
   - `GetControlCitasQueryHandlerTests.Handle_Should_CalculateOnlyConsultationAmount_AndExcludeOtherServicesLikeEcocardiograma`: Superada (Total esperado: $60.00, Total anterior: $130.00).
   - Suite completa de Backend: **323 / 323 pruebas superadas**.
2. **Terna Obligatoria**:
   - `dotnet build src/SistemaSatHospitalario.WebAPI -c Release`: 0 errores, 0 warnings.
   - `node node_modules/typescript/lib/tsc.js --noEmit`: 0 errores en todo el árbol TypeScript.
   - `npm run build`: 83 chunks generados, 0 errores, 0 advertencias.

