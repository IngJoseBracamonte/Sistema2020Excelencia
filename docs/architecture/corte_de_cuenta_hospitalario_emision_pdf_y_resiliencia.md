# Emisión Oficial de Corte de Cuenta Hospitalario (Estado de Cuenta Parcial)

## 1. Executive Summary
La funcionalidad de emisión del **Corte de Cuenta Hospitalario** permite al personal clínico y administrativo generar con un solo clic el estado de cuenta parcial consolidado de cualquier paciente en Hospitalización, Emergencia o UCI directamente desde la pantalla de Cierre de Cuenta. El documento se vectoriza en el backend mediante el motor de alta fidelidad **QuestPDF**, agrupando consumos clínicos por rubros (Servicios Médicos, Hospitalización, Insumos/Medicamentos y Laboratorio/Imágenes) con soporte para ítems en cortesía y deducción de abonos previos. Por tratarse de un estado de cuenta parcial de auditoría interna hospitalaria, todos los renglones, subtotales, cortesías, abonos y el saldo pendiente en este reporte específico se expresan **únicamente en divisas (`$` / USD)**, perfectamente encuadrados dentro de los márgenes A4.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Staff as Personal de Facturación / Enfermería
    participant UI as CierreCuentaComponent (Angular 19+)
    participant Service as AdminBillingService
    participant API as BillingController (.NET 9 WebAPI)
    participant MediatR as GetCorteCuentaPdfQueryHandler
    participant DB as MySQL (SatHospitalario)
    participant PDF as PdfGenerationService (QuestPDF)

    Staff->>UI: Clic en [📄 Corte de Cuenta]
    UI->>Service: descargarCorteCuentaPdf(cuentaId)
    Service->>API: GET /api/Billing/cuentas-administrativas/{cuentaId}/corte-pdf
    API->>MediatR: Send(GetCorteCuentaPdfQuery { CuentaId })
    MediatR->>DB: Query CuentaServicios + Detalles + Paciente + Medico + TasaCambio + Recibos
    DB-->>MediatR: Entidades con AsSplitQuery() y AsNoTracking()
    MediatR->>MediatR: Clasificación por rubros, cálculo de cortesías y conversión a Bs. (USD * TasaBCV)
    MediatR-->>API: CorteCuentaPdfDto
    API->>PDF: GenerarCorteCuentaPdf(CorteCuentaPdfDto)
    PDF->>PDF: Renderizado vectorial A4, membrete institucional, firmas y aviso legal
    PDF-->>API: byte[] (PDF)
    API-->>Service: File(pdfBytes, "application/pdf")
    Service-->>UI: Blob recibido
    UI->>UI: openBlobInNewTab(blob) -> Apertura instantánea sin bloqueo de popups
```

### Descripción de Capas:
1. **Capa de Presentación (Angular 19+ Standalone & Signals):**
   - Integrado en `cierre-cuenta.component.html` en dos ubicaciones de alta visibilidad:
     - Encabezado de la tarjeta **Servicios Acumulados** (junto al contador de ítems y botón de alternancia detallada).
     - Tarjeta lateral **Vinculación CxC** para consulta inmediata de saldos pendientes.
   - Signal reactivo `isGeneratingCorte` para feedback visual ("Generando PDF...").
2. **Capa WebAPI & Seguridad (.NET 9):**
   - Endpoint `GET /api/Billing/cuentas-administrativas/{cuentaId:guid}/corte-pdf` protegido por directiva `[Authorize]` con roles clínicos y administrativos (`Admin`, `Supervisor`, `Asistente Hospitalario`, `Enfermera`, `Cajero`, etc.).
3. **Capa de Aplicación (MediatR CQRS):**
   - `GetCorteCuentaPdfQuery` y `GetCorteCuentaPdfQueryHandler` que desacoplan la extracción y cálculo de datos de la generación gráfica.
   - Consulta resiliente con `.AsSplitQuery()` y `.AsNoTracking()` previniendo Cartesian Explosions en colecciones complejas.
4. **Capa de Infraestructura (QuestPDF 2024.12+):**
   - `PdfGenerationService.ConstruirDocumentoCorteCuenta(data)` maqueta la cuadrícula tipográfica institucional A4, membrete oficial, ficha del paciente, rubros de consumos, historial de abonos y firmas de conformidad.

---

## 3. Core Technical Implementation & Rationale

### A. Expresión Exclusiva en Divisas ($ USD) y Alineación Milimétrica en QuestPDF
El reporte **Corte de Cuenta Hospitalario** expresa directamente los importes en Dólares (`$`), evitando desbordamientos horizontales en las tablas mediante alineación tipográfica interna `Text(t => { t.AlignRight(); t.Span(...); })`:

- Columnas de consumos: `PRECIO UNIT. ($)` y `SUBTOTAL ($)` (`ConstantColumn(95)`).
- Totales financieros (`Subtotal Servicios`, `Descuentos / Cortesías`, `Total Cargos Netos`, `Total Pagos / Abonos Recibidos` y `SALDO PENDIENTE POR PAGAR`) expresados en `$`.
- En ítems exentos o en cortesía (`IncluidoEnTarifaBase = true`), el importe se refleja como `$ 0.00` con la etiqueta `[CORTESÍA / EXENTO]`.
- **No Arrastre del Médico Tratante en Renglones:** El médico tratante de la cuenta (`cuenta.Medico.Nombre`) se muestra **únicamente** en el bloque de encabezado del paciente (`MÉDICO TRATANTE:`). La propiedad `MedicoNombre` fue eliminada de `CorteCuentaItemDto` y tanto `GetCorteCuentaPdfQueryHandler` como `PdfGenerationService` aplican sanitización defensiva (`LimpiarSufijoMedicoParentesis` con `TimeSpan.FromMilliseconds(100)`) para remover cualquier sufijo `(Méd: ...)` embebido, evitando arrastrar el médico tratante a servicios de laboratorio, estancias de UCI o interconsultas con otros especialistas.
- **Habilitación de Salida de Inventario en Negativo (Paso 2 - Cantidad):** En `StepQuantityComponent`, `Enfermería` y `Cierre de Cuenta`, se eliminó el bloqueo `isQuantityExceedingStock()` sobre el botón `SIGUIENTE` (`#btnStep2Next`) y sobre el selector de cantidad (`+` / input numérico), mostrando un aviso informativo ámbar cuando la cantidad supera el stock disponible para permitir el cargo inmediato en negativo.

```csharp
// PdfGenerationService.cs
var precioUnitUsd = item.PrecioUnitarioUSD;
var subtotalUsd = item.EsCortesia ? 0m : item.SubtotalUSD;

table.Cell().Element(ItemStyle).Text(cantStr);
table.Cell().Element(ItemStyle).Text(desc);
table.Cell().Element(ItemStyle).Text(t => { t.AlignRight(); t.Span(item.EsCortesia ? "$ 0.00" : $"$ {precioUnitUsd:N2}"); });
table.Cell().Element(ItemStyle).Text(t => { t.AlignRight(); t.Span(item.EsCortesia ? "$ 0.00" : $"$ {subtotalUsd:N2}"); });
```

### B. Invocación Segura en Frontend sin Bloqueo de Popups
Para evitar que los navegadores bloqueen la pestaña como popup malicioso, se utiliza la utilidad centralizada [`openBlobInNewTab`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/utils/file-download.util.ts), que genera una URL de objeto temporal (`URL.createObjectURL(blob)`) y la abre en el navegador.

---

## 4. Security & Reliability Analysis
- **Carácter Informativo / No Invasivo:** La emisión del corte de cuenta es puramente de lectura (`Query`); no modifica el estado de la cuenta (permanece `Abierta`), no libera camas hospitalarias ni interfiere con las rondas de medicación de enfermería.
- **Tolerancia Decimal a Flotantes ($\le 0.005$):** Si la diferencia entre el total neto de la cuenta y los abonos registrados es menor o igual a medio centavo de dólar, el saldo pendiente se proyecta automáticamente a `0,00 Bs.`, eliminando saldos residuales ficticios causados por redondeo binario.
- **Resiliencia de Datos de Paciente y Médico:** Se aplican fallbacks seguros si la cuenta no cuenta con médico asignado (`MÉDICO TRATANTE NO ASIGNADO`) o si el diagnóstico está en proceso (`CONTROL CLÍNICO GENERAL`).

---

## 5. Senior Recommendations
1. **Envío Automatizado por Correo / WhatsApp:** La arquitectura actual genera `byte[]` en memoria, permitiendo extender a futuro un servicio de notificación asíncrona para remitir el PDF al correo del familiar garante o aseguradora sin reescribir la lógica de generación.
2. **Corte Histórico por Turno de Enfermería:** Posibilidad de filtrar `Items` por rango de fechas para generar cortes parciales por turno (mañana, tarde, noche) en auditorías de insumos de alto costo.
