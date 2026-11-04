# Reporte Administrativo de Cálculo de Honorarios Médicos (Emisión e Impresión PDF)

## 1. Executive Summary
Se implementó la funcionalidad integral de emisión e impresión del **Reporte Administrativo de Cálculo de Honorarios Médicos**, permitiendo a los directores, contadores y administradores exportar e imprimir directamente desde la pantalla de `/admin/reportes/calculo-honorarios` el consolidado de liquidación a profesionales de la salud. La solución incorpora un documento PDF generado con QuestPDF que replica las métricas en tiempo real de la UI (médicos activos, honorarios acumulados en USD, promedio por servicio y desglose categorizado por profesional), con firmas de auditoría interna y apertura inmediata en el visor nativo del navegador.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Finanzas
    participant UI as AdminHonorariumsComponent (Angular)
    participant Svc as MedicoService (Frontend)
    participant API as MedicosController (WebAPI)
    participant CQRS as GetDoctorHonorariumSummaryQueryHandler
    participant PDF as PdfGenerationService (QuestPDF)

    Admin->>UI: Clic en "Imprimir Reporte" (Desde/Hasta)
    UI->>UI: isGeneratingPdf.set(true)
    UI->>Svc: descargarReporteHonorariosPdf(startDate, endDate)
    Svc->>API: GET /api/Medicos/reporte/calculo-honorarios/pdf?startDate=...&endDate=...
    API->>CQRS: Send(GetDoctorHonorariumSummaryQuery)
    CQRS-->>API: List<DoctorHonorariumSummaryDto> (Normalizado con Especialidad)
    API->>PDF: GenerarReporteHonorariosMedicosPdf(ReporteHonorariosMedicosPdfDto)
    PDF-->>API: byte[] (PDF Document Binario %PDF-)
    API-->>Svc: FileContentResult (application/pdf)
    Svc-->>UI: Blob
    UI->>UI: openBlobInNewTab(blob) -> Visor Nativo / Diálogo Imprimir
    UI->>UI: isGeneratingPdf.set(false)
```

## 3. Core Technical Implementation

### 3.1 DTO de Reporte y Normalización con Especialidad
- [`ReporteHonorariosMedicosPdfDto`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/DTOs/Admision/ReporteHonorariosMedicosPdfDto.cs): Encapsula rango de fechas, timestamp de emisión, usuario emisor y cálculo determinístico de totales y promedios.
- [`DoctorHonorariumSummaryDto`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/DTOs/Admision/DoctorHonorariumSummaryDto.cs): Enriquecido con `Especialidad` (obtenida por proyección LINQ en 3FN sin warnings de includes huérfanos, cumpliendo SonarCloud `csharpsquid:S9023`).

### 3.2 Servicio de Generación PDF (QuestPDF)
- [`PdfGenerationService.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Services/PdfGenerationService.cs):
  - **Encabezado Institucional**: Razón social de la clínica, RIF, dirección física barinesa, título del documento, rango de fechas y fecha/hora de emisión.
  - **Tarjetas KPI**: Réplica exacta de los 3 bloques de resumen de la pantalla (Médicos con Actividad, Total Honorarios Acumulados $ USD, Promedio por Actividad).
  - **Tabla Consolidada**: N°, Nombre del Médico, Cédula/ID corto, Especialidad, Desglose por Categoría (Consultas, Procedimientos), Cantidad de Servicios y Monto en USD.
  - **Fila Totalizadora**: Gran total consolidado de servicios y monto total acumulado.
  - **Bloque de Firmas**: 3 secciones de control interno (Elaborado por Contabilidad, Revisado por Administración, Aprobado por Dirección Médica y Gerencia).

### 3.3 Controlador WebAPI
- [`MedicosController.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Controllers/Admision/MedicosController.cs):
  - Endpoint: `GET /api/Medicos/reporte/calculo-honorarios/pdf`
  - Restringido a roles administrativos (`Admin,Administrador`).
  - Nombre de archivo atómico y fechado: `Reporte_Honorarios_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf`.

### 3.4 Interfaz de Usuario (Angular 19 Standalone)
- [`admin-honorariums.component.ts`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admin/honorariums/admin-honorariums.component.ts):
  - Botón integrado en la barra de filtros "Imprimir Reporte" con ícono Lucide `printer` / `loader-2`.
  - Estado reactivo con Signals (`isGeneratingPdf`).
  - Cumplimiento de accesibilidad WCAG 2.1 AA (`aria-label`, equivalencia de teclado `(keydown.enter)` en filas expandibles).
  - Integración con utilidad global [`openBlobInNewTab`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/utils/file-download.util.ts).

## 4. Security & Reliability Analysis
- **RBAC Estricto**: La generación del reporte administrativo está protegida a nivel de ruta y endpoint para personal autorizado de Administración y Gerencia.
- **Manejo Resiliente de Listas Vacías**: Si no hay actividad médica en el período consultado, el documento se genera con un banner claro de aviso sin lanzar excepciones ni corromper el stream.
- **TDD y Cobertura de Pruebas**:
  - `SistemaSatHospitalario.UnitTests`: 17 pruebas unitarias aprobadas (validación de cálculos de DTOs, stream binario QuestPDF con cabecera `%PDF-`, comportamiento ante listas vacías y aislamiento con Moq en controlador).
  - `admin-honorariums.component.spec.ts`: Pruebas de integración de componentes Angular validando suscripciones, estados de carga y visualización.

## 5. Senior Recommendations
1. **Comprobante Individual por Médico**: Se puede complementar permitiendo emitir una "Liquidación Individual de Honorarios" haciendo clic en un ícono de impresión dentro del renglón expandido de cada médico para entrega al profesional.
2. **Cierre de Período**: Considerar en siguientes versiones un botón de "Cerrar Período de Honorarios" para congelar los servicios liquidados y evitar dobles pagos a médicos en consultas históricas.

