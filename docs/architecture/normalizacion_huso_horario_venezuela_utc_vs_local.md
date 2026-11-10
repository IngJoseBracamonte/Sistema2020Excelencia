# Arquitectura de Huso Horario y Normalización Temporal (UTC vs. `America/Caracas` UTC-4)

**Fecha:** 06/11/2026  
**Módulos Afectados:** Core.Domain (`VenezuelaTimeHelper`), Infrastructure (`GlobalDateTimeConverters`, `SatHospitalarioDbContext`, `PdfGenerationService`), Core.Application (`GetCorteCuentaPdfQuery`, `GetReciboPdfQuery`, `ConsultationLoadingStrategy`), WebAPI (`GlobalJsonConverters`, `InventoryController`, `MedicosController`, `DiagnosticsController`), Orquestación Docker (`docker-compose.yml`, `docker-compose.dev.yml`).

---

## 1. Resumen Ejecutivo (Executive Summary)

Las marcas de tiempo de auditoría y eventos clínicos (`CuentaServicios.FechaCarga`, `DetalleServicioCuenta.FechaCarga`, `TriageEnfermeria.FechaRegistro`, `ReciboFactura.FechaEmision`, etc.) se persisten en el dominio mediante `DateTime.UtcNow`. Al almacenarse en columnas `DATETIME(6)` de MySQL (que no conservan metadatos de zona horaria), Entity Framework Core las hidrataba con `DateTimeKind.Unspecified`, provocando que `GlobalJsonConverters` omitiera el sufijo `'Z'` y el navegador mostrara las horas adelantadas por **+4 horas** (por ejemplo, `05:53 p. m.` en lugar de `01:53 p. m.`). Esta arquitectura segrega explícitamente las columnas de instante transaccional (`DateTimeKind.Utc`) de las columnas de calendario/reloj de pared (`DateTimeKind.Unspecified`) y estandariza la conversión hacia la zona horaria oficial de Venezuela (`America/Caracas`, `UTC-4`) en todos los reportes PDF y operaciones del servidor.

---

## 2. Diagrama de Arquitectura Temporal (Architectural Blueprint)

```mermaid
flowchart LR
    subgraph MySQL["MySQL 8.0 (DATETIME(6))"]
        DB_UTC["Columnas de Auditoría / Eventos\n(FechaCarga, FechaRegistro, FechaEmision Recibo)"]
        DB_LOCAL["Columnas de Calendario / Reloj de Pared\n(HoraPautada, FechaHoraProgramada, FechaNacimiento)"]
    end

    subgraph EFCore["EF Core ValueConverters"]
        CONV_UTC["DateTimeZeroConverter\nDateTime.SpecifyKind(v, DateTimeKind.Utc)"]
        CONV_LOCAL["LocalDateTimeZeroConverter\nDateTime.SpecifyKind(v, DateTimeKind.Unspecified)"]
    end

    subgraph Consumers["Consumidores de Tiempo"]
        JSON["GlobalJsonConverters (WebAPI)"]
        PDF["Generación PDF (QuestPDF)"]
        UI_UTC["Angular DatePipe\n(Convierte 'Z' a hora local UTC-4)"]
        UI_LOCAL["Angular Calendario / Citas\n(Mantiene '08:00' intacto sin restar 4h)"]
    end

    DB_UTC --> CONV_UTC
    DB_LOCAL --> CONV_LOCAL

    CONV_UTC -->|"Kind = Utc"| JSON
    CONV_UTC -->|"VenezuelaTimeHelper.ToVenezuelaTime()"| PDF
    JSON -->|"'2026-11-06T17:53:00Z'"| UI_UTC

    CONV_LOCAL -->|"Kind = Unspecified"| JSON
    JSON -->|"'2026-11-06T08:00:00'"| UI_LOCAL
```

---

## 3. Reglas de Clasificación de Columnas `DateTime`

### A. Columnas de Instante / Auditoría (`DateTimeZeroConverter` $\rightarrow$ `DateTimeKind.Utc`)
Son todas aquellas marcas de tiempo generadas automáticamente por el servidor (`DateTime.UtcNow`) al ocurrir un hecho clínico, administrativo o contable:
- `CuentaServicios.FechaCarga` y `CuentaServicios.FechaCierre`
- `DetalleServicioCuenta.FechaCarga`
- `TriageEnfermeria.FechaRegistro`
- `EvolucionMedica.FechaRegistro`
- `ReciboFactura.FechaEmision` y `PagoFactura.FechaPago`
- `MovimientoInventario.FechaMovimiento`, `PedidoInterSede.FechaSolicitud` / `FechaDespacho` / `FechaRecepcion`
- `AuditoriaAccion.FechaAccion` y `AuditoriaOrdenCompra.FechaRegistro`

Al hidratarse con `DateTimeKind.Utc`, `GlobalJsonConverters` serializa la fecha con el sufijo `'Z'` (ISO 8601 UTC) y el navegador del cliente en Venezuela (`UTC-4`) o `VenezuelaTimeHelper.ToVenezuelaTime(...)` en QuestPDF proyecta exactamente la hora local de Caracas.

### B. Columnas de Reloj de Pared / Calendario (`LocalDateTimeZeroConverter` $\rightarrow$ `DateTimeKind.Unspecified`)
Son fechas nominales o bloques horarios agendados donde el valor representa una hora o día literal de calendario (`08:00 AM`, `1990-05-15`):
- `CitaMedica.HoraPautada`, `ReservaTemporal.HoraPautada`, `BloqueoHorario.HoraPautada`
- `IncidenciaHorario.Inicio` y `IncidenciaHorario.Fin`
- `OrdenCirugia.FechaHoraProgramada`
- `PacienteAdmision.FechaNacimiento`
- `Insumo.FechaVencimiento`
- `TasaCambio.Fecha`
- `OrdenCompraInventario.FechaEmision`

Al hidratarse con `DateTimeKind.Unspecified`, `GlobalJsonConverters` las serializa **sin** sufijo `'Z'`, evitando desplazamientos de `-4 horas` en citas médicas o fechas de nacimiento.

---

## 4. Helper Transversal de Dominio (`VenezuelaTimeHelper`)

Ubicado en `SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper`, provee:
- `VenezuelaTimeHelper.Now()`: Retorna la fecha/hora actual en `UTC-4` (`DateTimeKind.Unspecified`) independientemente de si el contenedor Linux corre en `UTC` o el host Windows en otra zona.
- `VenezuelaTimeHelper.Today()`: Retorna la medianoche del día actual en Venezuela (`00:00:00`), utilizada para consultar la vigencia de `TasaCambio` y filtrar agendas del día.
- `VenezuelaTimeHelper.ToVenezuelaTime(DateTime)`: Normaliza cualquier `DateTime` (`Utc` o `Local`) a `UTC-4` antes de imprimirlo en documentos PDF (`Corte de Cuenta`, `Recibo de Cobro`, `Reporte de Honorarios Médicos`).

