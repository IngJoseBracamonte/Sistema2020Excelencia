# Emisión de Facturación y Comprobantes Exclusivamente en Bolívares (Bs.) - Regla 21

## 1. Contexto y Marco Legal
En el sistema tributario y mercantil venezolano, las facturas fiscales y los comprobantes de facturación amparan transacciones legalmente denominadas y exigibles en **Bolívares (Bs.)**.
Anteriormente, el servicio generador de comprobantes impresos (`PdfGenerationService`) mostraba referencias secundarias en divisas (`Ref. $ USD`), leyendas mixtas en los métodos de pago y totales proyectados en dólares, lo cual contravenía el formato legal de facturación venezolano e introducía confusión visual sobre el importe del documento.

## 2. Nueva Regla 21 del Proyecto
Se incorpora la **Regla 21** en las directrices globales del sistema (`.agents/AGENTS.md`):
- **Exclusividad en Bolívares**: Todo reporte de facturación, comprobante de factura y recibo fiscal emitido para el paciente/cliente debe expresarse de forma estricta y ÚNICAMENTE en Bolívares (Bs.).
- **Prohibición de Divisas en Comprobantes**: Queda terminantemente prohibido mostrar referencias en Dólares (USD), leyendas secundarias de equivalencia en divisas (`Ref. $ USD`), o montos en USD en los renglones de servicios, métodos de pago o bloque de totales.
- **Transparencia Cambiaria Legal**: La única mención cambiaria admitida como pie informativo fiscal es la tasa oficial de cambio en Bs/$.

## 3. Arquitectura DB-Driven de Métodos de Pago
Siguiendo la **Regla 12** del proyecto:
- Se eliminaron todas las comprobaciones de nombres de cadenas (`ToUpperInvariant().Contains("BS")`, `"PAGO MÓVIL"`, etc.).
- La identificación del tipo de moneda de cada método de pago es 100% relacional mediante la entidad `CatalogoMetodoPago` (`EsUSD`, `GrupoMoneda`) y `Moneda` (`EsBaseUsd`), transferida a través de `PagoDetallePdfDto.EsUSD`.
- Todo pago registrado en divisas (USD) o moneda local (Bs.) se proyecta inmediatamente a Bolívares según la tasa cambiaria aplicable (`p.EquivalenteBase * TasaBcv`), garantizando que la cifra visible en `MONTO BS.` cuadre exactamente con la factura.

## 4. Alineación y Cuadre Visual
- **Encabezado `MONTO` y Fuente de Ítems Compacta**:
  - En el encabezado de la columna de importes se sustituyó `TOTAL BS.` por **`MONTO`**.
  - La tipografía de los renglones se redujo a **`7.0pt`** con espaciado vertical de `3pt`, garantizando una lectura nítida y estilizada de las descripciones médicas sin desbordamiento ni saltos de línea forzados.
- **Alineación Vertical Milimétrica con la Línea Final**:
  - Se implementó la alineación mediante `Text(t => { t.AlignRight(); t.Span(...); })` tanto en la cabecera `MONTO`, como en los subtotales de cada ítem y en el total final acumulado `${data.TotalBS:N2}`.
  - Esto garantiza que todos los números terminen exactamente en la misma cota derecha ($X = 2147\text{ px}$), coincidiendo milimétricamente con el final de la línea horizontal negra continua ($X = 2150\text{ px}$).
- **Fila de Total Continua (Línea Negra de Borde a Borde)**: Se integró la fila de `TOTAL BS.` directamente como pie de la tabla de renglones con bordes negros sólidos (`BorderTop(1)` y `BorderBottom(1)` en negro), extendiéndose de extremo a extremo continuo (de $X=227$ a $X=2150\text{ px}$).
- **Alineación de Derecha a Izquierda**: La celda 1 (CANT) se mantiene limpia con la línea continua, la celda 2 (DESCRIPCIÓN) alinea `TOTAL BS.` a la derecha, y la celda 3 (MONTO) alinea el monto `${data.TotalBS:N2}` a la derecha, posicionando ambos elementos de forma contigua en el margen derecho.
- **Supresión de Abonos en Facturación**: Se removió completamente la sección de *"Métodos de Pago"* / *"Abonos"* del Comprobante de Facturación. Como documento comercial/tributario, refleja exclusivamente los conceptos facturados y el importe total exigible en Bolívares.
- **Exclusión Total de Tasa Referencial**: Por instrucción directa de diseño y cumplimiento de la **Regla 21**, se retiró la leyenda de tasa cambiaria (`Tasa Ref: ... Bs/$`) del bloque superior de paciente/ingreso, garantizando una factura limpia y 100% expresada en Bolívares (Bs.).

## 5. Sistema de Verificación Bajo Demanda
Se proveen artefactos ejecutables para validar el cuadre matemático y la apariencia del documento:
1. **Script PowerShell**: `scripts/Verificar-CuadreRecibo.ps1`
2. **Suite de Pruebas Unitarias xUnit**: `SistemaSatHospitalario.UnitTests.Infrastructure.ReciboFacturacionCuadreTests`
3. **Generación Automática de Artefactos**: Renderizado inmediato a PDF y PNG (`recibo_neidy_serrano_cuadrado.png`) en el directorio de artefactos para inspección directa por parte del usuario.
