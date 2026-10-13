# Arquitectura de Alineación y Maquetación: Comprobante de Facturación PDF

## 1. Contexto y Diagnóstico
En la generación del Comprobante de Facturación PDF (`Recibo_*.pdf`) a través de QuestPDF en `PdfGenerationService.cs`, se identificaron dos requerimientos críticos:
1. **Resolución de Desbordamiento Horizontal:** La sobreasignación histórica de ancho fijo ($120\text{ pt}$) y el uso de `Row` no confinado causaban truncamiento en visores de tablets y móviles en el margen derecho.
2. **Expresión Legal Completa en Bolívares (Bs.):** De conformidad con la normativa de facturación venezolana (SENIAT) y las especificaciones operativas, todos los montos de la factura (precios unitarios, subtotales de renglones y total general de liquidación) deben expresarse formalmente en la moneda de curso legal (Bolívares, Bs.), manteniendo la tasa oficial BCV y el equivalente en USD como referencia contable.

---

## 2. Solución Arquitectónica Implementada

### 2.1 Tabla de Detalles Totalmente en Bolívares (Bs.)
- **Conversión de Renglones:** Cada detalle de la cuenta de servicios proyecta su subtotal y precio unitario en Bolívares multiplicando por la tasa BCV registrada en la emisión:
  ```csharp
  var tasa = data.TasaBcv > 0 ? data.TasaBcv : 1.0m;
  var subtotalBs = item.Subtotal * tasa;
  var precioUnitarioBs = item.PrecioUnitario * tasa;
  ```
- **Encabezado y Ancho Calibrado:**
  - Encabezado: `TOTAL BS.` (alineado a la derecha).
  - Ancho de columna: `ConstantColumn(90)`. Permite hasta $99.999.999,99\text{ Bs.}$ sin desbordamientos ni saltos de línea.
  - Multi-cantidad: Si `item.Cantidad > 1`, se formatea como `"{Descripcion} ({cantidad} x {precioUnitarioBs:N2} Bs.)"`.

### 2.2 Rejilla Balanceada con `Table` para Pagos y Totales
La sección inferior implementa una `Table` estricta de 3 columnas que garantiza que la suma de anchos nunca exceda el $100\%$ del área útil ($481.89\text{ pt}$):

```csharp
column.Item().PaddingTop(15).Table(table =>
{
    table.ColumnsDefinition(columns =>
    {
        columns.RelativeColumn();    // Métodos de Pago (izquierda)
        columns.ConstantColumn(15);  // Espaciador central
        columns.ConstantColumn(175); // Totales (derecha: 85 pt etiquetas + 90 pt montos)
    });
    ...
});
```

### 2.3 Jerarquía Visual de Totales y Referencia Cambiaria
- **Total Principal en Bolívares:** `TOTAL BS.: {TotalBS:N2}` destacado en fuente $10\text{ pt SemiBold}$ en azul institucional.
- **Referencia Multidivisa:** Fila sutil `Ref. USD: $ {TotalUSD:N2}` ($8\text{ pt}$) con borde separador superior.
- **Tasa Oficial BCV:** Fila estructurada `Tasa Oficial: {TasaBcv:N2} Bs/$` ($7\text{ pt Italic}$), alineada a la misma cota vertical derecha que los montos principales.
- **Cota vertical final:** Tanto la columna `TOTAL BS.` de la tabla de detalles como la columna de montos de `Totales` terminan exactamente en el plano vertical continuo $X = 481.89\text{ pt}$.

---

## 3. Cobertura y Verificación Automatizada

1. **Pruebas Unitarias Automatizadas:**
   - Ubicación: `SistemaSatHospitalario.UnitTests/Infrastructure/PdfGenerationServiceTests.cs`.
   - `GenerarReciboPdf_ShouldGenerateValidPdf_WithStandardValues`: Emisión estándar de servicios clínicos.
   - `GenerarReciboPdf_ShouldAccommodateMaxCapacities_999MillionUnidad_And_999BillionTotal`: Prueba de capacidad financiera extrema.
   - `GenerarReciboPdf_ReciboJulioGonzalez_InspectLayout`: Prueba con recibo `131026-01` ($20.00 USD / 17,048.20 Bs.).
   - `GenerarReciboPdf_ReciboHospitalizacionJulioGonzalez_TotalmenteEnBs`: Prueba con recibo `131026-02` (4 renglones de hospitalización: Compresa, Estancia, Emergencia, Cardiología; $485,873.70 Bs. / $570.00 USD), verificando que todos los renglones y totales se expresen en Bolívares con 0 recortes.
2. **Terna Mandatoria Obligatoria:**
   - .NET 9 WebAPI Release Build: 0 errores, 0 advertencias.
   - Frontend TypeScript (`tsc --noEmit`): 0 errores.
   - Frontend Production Bundle (`npm run build`): 0 errores.
   - Solución UnitTests: 267/267 pruebas aprobadas (100%).
