# Arquitectura de Alineación y Maquetación: Comprobante de Facturación PDF

## 1. Contexto y Diagnóstico
En la generación del Comprobante de Facturación PDF (`Recibo_*.pdf`) a través de QuestPDF en `PdfGenerationService.cs`, se identificaron dos requerimientos críticos:
1. **Resolución de Desbordamiento Horizontal:** La sobreasignación histórica de ancho fijo ($120\text{ pt}$) y el uso de `Row` no confinado causaban truncamiento en visores de tablets y móviles en el margen derecho.
2. **Expresión Legal Completa en Bolívares (Bs.):** De conformidad con la normativa de facturación venezolana (SENIAT) y las especificaciones operativas, todos los montos de la factura (precios unitarios, subtotales de renglones y total general de liquidación) deben expresarse formalmente en la moneda de curso legal (Bolívares, Bs.), manteniendo la tasa oficial BCV y el equivalente en USD como referencia contable.

---

## 2. Solución Arquitectónica Implementada

### 2.1 Tabla de Detalles y Alineación Estricta en Bolívares (Bs.)
- **Conversión de Renglones:** Cada detalle de la cuenta de servicios proyecta su subtotal y precio unitario en Bolívares multiplicando por la tasa BCV registrada en la emisión:
  ```csharp
  var tasa = data.TasaBcv > 0 ? data.TasaBcv : 1.0m;
  var subtotalBs = item.Subtotal * tasa;
  var precioUnitarioBs = item.PrecioUnitario * tasa;
  ```
- **Dimensionamiento de Columnas Constantes (Total = 481 pt):**
  - Columna 1 (CANT): `ConstantColumn(35)` para separación holgada con la descripción.
  - Columna 2 (DESCRIPCIÓN): `ConstantColumn(345)`.
  - Columna 3 (MONTO): `ConstantColumn(101)` para soporte de cifras mayores sin desbordamiento.
- **Tipografía y Estilo de Ítems:**
  - Encabezado Columna 3: **`MONTO`** en $8.5\text{ pt SemiBold}$.
  - Fuente de renglones: $7.0\text{ pt}$ con `PaddingVertical(3)` para óptima compacidad y estética profesional.
- **Alineación de Texto con `Text(t => t.AlignRight())`:**
  - Para evitar que `.AlignRight()` a nivel de contenedor de celda desborde el margen derecho de la tabla, se utiliza `Text(t => { t.AlignRight(); t.Span(...); })`. Esto restringe el bloque de texto estrictamente a la coordenada derecha de la celda ($X = 2147\text{ px}$), alineándose milimétricamente con el término de la línea negra continua del total final ($X = 2150\text{ px}$).

### 2.2 Fila de Total Final y Regla 21
- **Cumplimiento Estricto de la Regla 21:** No se muestran leyendas de tasas ni referencias en USD en la cabecera del comprobante; toda la transacción se proyecta y expresa íntegramente en Bolívares (Bs.).
- **Línea Continua del Total:** Línea horizontal superior e inferior de borde a borde ($1\text{ pt}$ en `Colors.Black`) enmarcando la etiqueta `TOTAL BS.` y el monto numérico final acumulado.

---

## 3. Cobertura y Verificación Automatizada

1. **Pruebas Unitarias Automatizadas:**
   - Ubicación: `SistemaSatHospitalario.UnitTests/Infrastructure/ReciboFacturacionCuadreTests.cs`.
   - `CasoPartoCesarea_GeneraDocumentoVisual`: Validación visual de 4 renglones de maternidad/quirófano con cuadre exacto de pagos.
   - `CasoEjemploMultiRenglones_GeneraDocumentoVisual`: Caso multi-renglón.
   - `CasoUsuario_NeidySerrano_VerificaCuadreEnBsYGeneraDocumentoVisual`: Caso de facturación clínica real reportada.
2. **Terna Mandatoria Obligatoria:**
   - .NET 9 WebAPI Release Build: 0 errores, 0 advertencias.
   - Frontend TypeScript (`tsc --noEmit`): 0 errores.
   - Frontend Production Bundle (`npm run build`): 0 errores.
   - Solución UnitTests: 7/7 pruebas de facturación aprobadas (100%).
