# Arquitectura de Alineación y Maquetación: Comprobante de Facturación PDF

## 1. Contexto y Diagnóstico
En la generación del Comprobante de Facturación PDF (`Recibo_*.pdf`) a través de QuestPDF en `PdfGenerationService.cs`, se requería una calibración milimétrica basada en puntos tipográficos (pt) para soportar rangos contables de alta capacidad:
- **Precios de Unidad:** Capacidad requerida de hasta `999.999.999,99` (casi 1.000 Millones: 11 dígitos numéricos, 3 separadores y prefijo de moneda `$ ` = 16 caracteres).
- **Totales Finales (`TOTAL USD` y `TOTAL Bs.`):** Capacidad requerida de hasta `999.999.999.999,99` (casi 1 Billón: 14 dígitos numéricos, 4 separadores y prefijo de moneda `$ ` = 20 caracteres).
- **Alineación Continua:** Tanto el encabezado `UNIDAD`, los precios unitarios de cada servicio, como los totales finales deben terminar exactamente en la misma cota vertical derecha (plano vertical continuo), tomando como referencia estricta la alineación de la columna `UNIDAD`.

---

## 2. Cálculo Matemático de Anchos en Puntos Tipográficos (Verdana 9pt)

En tipografía digital, 1 pt = 1/72 de pulgada. En la fuente **Verdana** a **9 pt**, las proporciones métricas por glifo son:
- **Dígito estándar regular (0–9):** ~0.684 em × 9 pt = **6.16 pt**
- **Dígito SemiBold (0–9):** ~0.725 em × 9 pt = **6.53 pt**
- **Separadores (`.` y `,`):** ~0.350 em × 9 pt = **3.15 pt**
- **Espacio y símbolo `$ `:** ~0.900 em × 9 pt = **8.10 pt** (regular) / **8.65 pt** (SemiBold)

### 2.1 Cálculo para Precio Unitario (`UNIDAD` hasta 999.999.999,99)
- **Formato:** `$ 999,999,999.99` (16 caracteres).
- **Dígitos:** 11 dígitos × 6.16 pt = `67.76 pt`
- **Separadores:** 3 separadores × 3.15 pt = `9.45 pt`
- **Prefijo `$ `:** `8.10 pt`
- **Ancho teórico mínimo:** `67.76 + 9.45 + 8.10 = 85.31 pt` (regular) / `89.83 pt` (SemiBold).
- **Asignación seleccionada:** **120 pt** (garantiza holgura de ~30–35 pt para kerning y anti-aliasing sin desbordamiento).

### 2.2 Cálculo para Totales Finales (hasta 999.999.999.999,99)
- **Formato USD:** `$ 999,999,999,999.99` (20 caracteres SemiBold).
  - 14 dígitos × 6.53 pt = `91.42 pt`
  - 4 separadores × 3.15 pt = `12.60 pt`
  - Prefijo `$ ` = `8.65 pt`
  - **Ancho teórico:** `91.42 + 12.60 + 8.65 = 112.67 pt`.
  - *Comprobación empírica:* A 110 pt se producía salto de línea en el `$`. A **120 pt**, el texto renderiza en una sola línea con un margen de seguridad de `7.33 pt`.
- **Formato Bs.:** `999,999,999,999.99` (18 caracteres SemiBold).
  - 14 dígitos × 6.53 pt = `91.42 pt`
  - 4 separadores × 3.15 pt = `12.60 pt`
  - **Ancho teórico:** `91.42 + 12.60 = 104.02 pt` (cabe holgadamente dentro de 120 pt).

### 2.3 Etiquetas de Totales
- `TOTAL USD:` (10 caracteres SemiBold): ~56 pt.
- `TOTAL Bs.:` (10 caracteres SemiBold): ~54 pt.
- **Asignación seleccionada:** **85 pt** alineado a la derecha, garantizando separación limpia con el bloque numérico.

---

## 3. Arquitectura de Maquetación Implementada

### 3.1 Márgenes y Área Útil de Impresión
- **Página:** `PageSizes.A4` (595.28 pt de ancho).
- **Márgenes:** `2 cm` (56.69 pt por lado).
- **Ancho útil de contenido:** `595.28 - (2 × 56.69) = 481.89 pt`.

### 3.2 Rejilla de la Tabla de Ítems
```csharp
table.ColumnsDefinition(columns =>
{
    columns.ConstantColumn(35);   // CANT
    columns.RelativeColumn();     // DESCRIPCIÓN
    columns.ConstantColumn(120);  // UNIDAD (hasta 999.999.999,99)
});
```
- Encabezado `UNIDAD` y subtotales formateados como `$ {item.Subtotal:N2}` con `.AlignRight()`.
- La columna ocupa el intervalo horizontal `[361.89 pt, 481.89 pt]` y se alinea flush al límite derecho `X = 481.89 pt`.

### 3.3 Bloque de Totales Inferior
```csharp
// Bloque derecho de totales (205 pt = 85 pt etiquetas + 120 pt montos)
row.ConstantItem(205).Column(c =>
{
    c.Item().Row(r =>
    {
        r.ConstantItem(85).AlignRight().Text("TOTAL USD:").SemiBold().FontSize(9);
        r.ConstantItem(120).AlignRight().Text($"$ {data.TotalUSD:N2}").SemiBold().FontSize(9);
    });

    c.Item().PaddingTop(4).BorderTop(1).BorderColor(Colors.Grey.Lighten2).PaddingTop(4).Row(r =>
    {
        r.ConstantItem(85).AlignRight().Text("TOTAL Bs.:").SemiBold().FontSize(9).FontColor(Colors.Blue.Medium);
        r.ConstantItem(120).AlignRight().Text($"{data.TotalBS:N2}").SemiBold().FontSize(9).FontColor(Colors.Blue.Medium);
    });

    c.Item().PaddingTop(2).AlignRight().Text($"Tasa: {data.TasaBcv:N2} Bs/$").FontSize(7).Italic().FontColor(Colors.Grey.Medium);
});
```
- El contenedor `ConstantItem(205)` se ancla al extremo derecho del ancho de la página.
- El submódulo numérico `ConstantItem(120).AlignRight()` coincide con exactitud en el intervalo `[361.89 pt, 481.89 pt]`.
- **Resultado:** Tanto el encabezado `UNIDAD`, los precios unitarios, como los montos de `TOTAL USD` y `TOTAL Bs.` comparten la misma cota vertical derecha `X = 481.89 pt`, logrando una alineación contable continua y uniforme.

---

## 4. Verificación y Cobertura Automatizada

1. **Pruebas Unitarias de Capacidad Máxima y Estándar:**
   - Ubicación: `SistemaSatHospitalario.UnitTests/Infrastructure/PdfGenerationServiceTests.cs`.
   - `GenerarReciboPdf_ShouldGenerateValidPdf_WithStandardValues`: Valida la emisión normal con servicios clínicos hospitalarios.
   - `GenerarReciboPdf_ShouldAccommodateMaxCapacities_999MillionUnidad_And_999BillionTotal`: Valida la resistencia con importes de $999.999.999,99 en unidades y $999.999.999.999,99 en totales sin desbordamiento ni saltos de línea.
2. **Terna Mandatoria:**
   - .NET 9 WebAPI Release Build: 0 errores, 0 advertencias.
   - Frontend TypeScript (`tsc --noEmit`): 0 errores.
   - Frontend Production Bundle (`npm run build`): 0 errores.

