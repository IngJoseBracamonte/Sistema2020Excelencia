# Emisión Oficial de Corte de Cuenta Hospitalario (Estado de Cuenta Parcial)

## 1. Executive Summary
La funcionalidad de emisión del **Corte de Cuenta Hospitalario** permite al personal clínico y administrativo generar con un solo clic el estado de cuenta parcial consolidado de cualquier paciente en Hospitalización, Emergencia o UCI directamente desde la pantalla de Cierre de Cuenta. El documento se vectoriza en el backend mediante el motor de alta fidelidad **QuestPDF**, agrupando consumos clínicos por rubros (Servicios Médicos, Hospitalización, Insumos/Medicamentos y Laboratorio/Imágenes) con soporte para ítems en cortesía y deducción de abonos previos. En estricto cumplimiento de la **Regla 21**, todos los renglones, subtotales, cortesías, abonos y el saldo pendiente se proyectan al 100% en **Bolívares (Bs.)** a la tasa oficial BCV del día, sin mostrar referencias ni símbolos de divisas extranjeras en el documento impreso.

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

### A. Cumplimiento de la Regla 21 (Moneda Exclusiva en Bolívares Bs.)
El sistema persiste todas sus transacciones base en Dólares ($ USD) conforme al dominio base hospitalario, pero la proyección visual del corte de cuenta transforma matemáticamente cada valor:
$$\text{Monto en Bs.} = \text{Monto en USD} \times \text{Tasa Oficial BCV}$$

En el documento PDF maquetado:
- Cero símbolos `$` o palabras `USD` / `Dólares`.
- Todo subtotal e importe lleva el sufijo explícito `Bs.` (e.g. `1.278.615,00 Bs.`).
- En ítems exentos o en cortesía (`IncluidoEnTarifaBase = true`), el subtotal se refleja como `0,00 Bs.` y se adiciona la etiqueta `[CORTESÍA / EXENTO]`.

```csharp
// PdfGenerationService.cs
var precioUnitBs = item.PrecioUnitarioBS;
var subtotalBs = item.EsCortesia ? 0m : item.SubtotalBS;

table.Cell().Element(ItemStyle).Text(cantStr);
table.Cell().Element(ItemStyle).Text(t =>
{
    t.Span(desc);
    if (!string.IsNullOrWhiteSpace(item.MedicoNombre))
    {
        t.Span($" (Méd: {item.MedicoNombre})").FontSize(6.5f).FontColor(Colors.Grey.Darken1);
    }
});
table.Cell().Element(ItemStyle).AlignRight().Text(item.EsCortesia ? "0,00 Bs." : $"{precioUnitBs:N2} Bs.");
table.Cell().Element(ItemStyle).AlignRight().Text(item.EsCortesia ? "0,00 Bs." : $"{subtotalBs:N2} Bs.");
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
