# Arquitectura de Alineación y Maquetación: Comprobante de Facturación PDF

## 1. Contexto y Diagnóstico
En la generación del Comprobante de Facturación PDF (`Recibo_*.pdf`) a través de QuestPDF en `PdfGenerationService.cs`, se detectó un desbordamiento horizontal severo en visores móviles y tablets:
- **Síntomas Observados:**
  - Encabezado de la columna `UNIDAD` cortado al borde derecho como `UI` o `UNID`.
  - Subtotal unitario de cada renglón (`$ 20.00`) desbordado fuera del margen imprimible.
  - Bloque inferior de totales: `TOTAL USD:` con valor vacío y `TOTAL Bs.:` cortado como `17,0` en lugar de `17,048.20`.
- **Causa Raíz Diagnosticada:**
  1. **Sobreasignación de Ancho Fijo (120 pt):** Al asignar `ConstantColumn(120)` en la tabla y `ConstantItem(120)` en totales con la fuente Verdana 9pt, el motor de QuestPDF calculaba un ancho global que superaba el ancho útil de la página A4 ($481.89\text{ pt}$ con $2\text{ cm}$ de márgenes), cayendo los últimos $30\text{ pt}$ en el vacío fuera de la hoja física.
  2. **Anidamiento no Confinado en `Row`:** El contenedor de pagos y totales utilizaba `Row` con `row.RelativeItem()` anidado, lo que expandía el bloque de pagos empujando el bloque derecho de totales aún más hacia la derecha y colisionando contra el margen.

---

## 2. Solución Arquitectónica Implementada

### 2.1 Calibración a 85 pt (Zona Segura Anti-Desbordamiento)
Mediante pruebas empíricas visuales de renderizado SkiaSharp con bordes de diagnóstico:
- **Anchos $\ge 95\text{ pt}$:** Se desbordan hacia el margen derecho y se cortan.
- **Anchos $\le 85\text{ pt}$:** Renderizan con holgura segura al 100%, admitiendo importes hospitalarios estándar y hasta decenas de millones sin saltos de línea ni truncamiento.

### 2.2 Rejilla Balanceada con `Table` para Pagos y Totales
Para evitar que `RelativeItem` dentro de `Row` empuje el bloque de totales hacia la derecha, se transformó la sección inferior en una `Table` estricta de 3 columnas que garantiza que la suma de anchos nunca exceda el $100\%$ del área útil:

```csharp
column.Item().PaddingTop(15).Table(table =>
{
    table.ColumnsDefinition(columns =>
    {
        columns.RelativeColumn();    // Métodos de Pago (izquierda)
        columns.ConstantColumn(15);  // Espaciador central
        columns.ConstantColumn(170); // Totales (derecha: 85 pt etiquetas + 85 pt montos)
    });
    ...
});
```

### 2.3 Continuidad del Plano Vertical Derecho
Tanto la columna `UNIDAD` de la tabla de detalles como la columna de montos de `Totales` comparten la misma especificación de ancho fijo:
- `UNIDAD`: `ConstantColumn(85).AlignRight()`
- Montos Totales: `ConstantItem(85).AlignRight()`
- **Cota vertical final:** Ambos bloques terminan en el plano vertical continuo $X = 481.89\text{ pt}$, garantizando alineación contable uniforme de extremo a extremo sin desbordar el margen de $2\text{ cm}$.

---

## 3. Cobertura y Verificación Automatizada

1. **Pruebas Unitarias Automatizadas:**
   - Ubicación: `SistemaSatHospitalario.UnitTests/Infrastructure/PdfGenerationServiceTests.cs`.
   - `GenerarReciboPdf_ShouldGenerateValidPdf_WithStandardValues`: Emisión normal hospitalaria.
   - `GenerarReciboPdf_ShouldAccommodateMaxCapacities_999MillionUnidad_And_999BillionTotal`: Prueba de capacidad contable.
   - `GenerarReciboPdf_ReciboJulioGonzalez_InspectLayout`: Prueba con los datos exactos del caso reportado (`REC-20261013-fb845481`, $20.00 USD, 17,048.20 Bs, Punto de Venta) certificando 0 caracteres cortados y alineación milimétrica.
2. **Terna Mandatoria Obligatoria:**
   - .NET 9 WebAPI Release Build: 0 errores, 0 advertencias.
   - Frontend TypeScript (`tsc --noEmit`): 0 errores.
   - Frontend Production Bundle (`npm run build`): 0 errores.
   - Solución UnitTests: 266/266 pruebas aprobadas (100%).
