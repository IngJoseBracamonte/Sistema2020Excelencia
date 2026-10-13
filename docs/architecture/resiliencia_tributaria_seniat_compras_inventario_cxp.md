# Arquitectura de Resiliencia Tributaria SENIAT en Compras e Integración Atómica CxP

**Versión:** 1.0.0  
**Fecha:** 2026-10-12  
**Contexto:** SistemaSatHospitalario v4.0.13 - Módulo de Inventario y Cuentas por Pagar (Compras)  

---

## 1. Executive Summary

En los entornos hospitalarios venezolanos, las droguerías y proveedores médicos (como DROCAR, Droguería Nena, etc.) emiten facturas mixtas bajo normativa del SENIAT donde conviven renglones gravados (IVA 16%) y renglones exentos (E), expresados en moneda nacional (Bs.) con una tasa de referencia oficial (BCV).

Anteriormente, el sistema realizaba la conversión renglón a renglón a USD truncando/redondeando prematuramente a 2 o 4 decimales en cada producto y luego sumando esos valores en dólares. Esto ocasionaba un desfase de 1 a 2 centavos de dólar entre la factura física y el valor persistido en el sistema, así como discrepancias entre lo mostrado en frontend y lo calculado por el backend. Adicionalmente, el stock y la cuenta por pagar se guardaban en dos llamadas separadas con `try-catch`, permitiendo inconsistencias ante fallos.

Esta arquitectura estandariza el cálculo tributario agrupado por alícuota, la paridad matemática de redondeo (`MidpointRounding.AwayFromZero`) entre cliente y servidor, la validación anti-duplicados y la persistencia atómica integral en una sola transacción de Entity Framework Core.

---

## 2. Blueprint Matemático: Cálculo Tributario SENIAT Sin Desfase

### El Problema del Redondeo Prematuro Bidireccional
Cuando una factura contiene $N$ renglones calculados en Bolívares:
$$\text{Total USD Renglón} = \text{round}_2\left(\frac{\text{Monto Bs}_i}{\text{Tasa}}\right)$$
Sumar dichos subtotales en USD provoca acumulación de error:
$$\sum_{i=1}^{N} \text{round}_2\left(\frac{\text{Monto Bs}_i}{\text{Tasa}}\right) \neq \text{round}_2\left(\frac{\sum_{i=1}^{N} \text{Monto Bs}_i}{\text{Tasa}}\right)$$

### Solución Implementada (Ley Tributaria SENIAT)
1. **Acumulación por Alícuota en Moneda Origen (Bs.):**
   - **Base Exenta (Bs.):** $\text{BaseExentaBs} = \sum \text{TotalBs}_{\text{exentos}}$
   - **Base Imponible Gravada (Bs.):** $\text{BaseImponibleBs} = \sum \text{TotalBs}_{\text{gravados } 16\%}$
   - **Impuesto IVA (Bs.):** $\text{TotalIvaBs} = \text{round}_2(\text{BaseImponibleBs} \times 0.16)$
   - **Total Factura (Bs.):** $\text{TotalFacturaBs} = \text{BaseExentaBs} + \text{BaseImponibleBs} + \text{TotalIvaBs}$

2. **Proyección Exacta a Moneda Base del Sistema (USD):**
   - $\text{BaseExentaUSD} = \text{round}_2\left(\frac{\text{BaseExentaBs}}{\text{Tasa}}\right)$
   - $\text{BaseImponibleUSD} = \text{round}_2\left(\frac{\text{BaseImponibleBs}}{\text{Tasa}}\right)$
   - $\text{TotalIvaUSD} = \text{round}_2\left(\frac{\text{TotalIvaBs}}{\text{Tasa}}\right)$
   - $\text{TotalFacturaUSD} = \text{BaseExentaUSD} + \text{BaseImponibleUSD} + \text{TotalIvaUSD}$
   - $\text{MontoIvaRetenidoUSD} = \text{round}_2\left(\text{TotalIvaUSD} \times \frac{\text{Retención}}{100}\right)$
   - $\text{NetoPagarProveedorUSD} = \text{TotalFacturaUSD} - \text{MontoIvaRetenidoUSD}$

### Unificación de Modos de Redondeo
- **Frontend (TypeScript):** `Math.round(val * 100) / 100` (Redondeo hacia arriba/lejos de cero).
- **Backend (.NET 9 C#):** `Math.Round(val, 2, MidpointRounding.AwayFromZero)`.
Esto elimina la discrepancia donde el modo por defecto de .NET (`MidpointRounding.ToEven` o Banker's Rounding) redondeaba `.5` al número par más cercano.

---

## 3. Matriz de Validación con Factura Real DROCAR N° 00019988

- **Proveedor:** ANGULO REPRESENTACIONES / DROCAR, FP (RIF: V15057787)
- **Tasa BCV:** 875.65 Bs/$ | **Retención SENIAT:** 75.00%
- **Detalle de Renglones:** 11 ítems (6 exentos, 5 gravados 16%).

| Concepto Fiscal | Factura Física DROCAR | SistemaSatHospitalario (Frontend & Backend) | Estado |
|---|---|---|---|
| **Base Exenta (Bs.)** | 128.256,60 Bs. | 128.256,60 Bs. | Exacto (0.00 diff) |
| **Base Imponible 16% (Bs.)** | 168.533,95 Bs. | 168.533,95 Bs. | Exacto (0.00 diff) |
| **Impuesto IVA 16% (Bs.)** | 26.965,43 Bs. | 26.965,43 Bs. | Exacto (0.00 diff) |
| **Total Factura (Bs.)** | 323.755,98 Bs. | 323.755,98 Bs. | Exacto (0.00 diff) |
| **Base Exenta ($ USD)** | 146,47 $ | 146,47 $ | Exacto (0.00 diff) |
| **Base Imponible 16% ($ USD)** | 192,47 $ | 192,47 $ | Exacto (0.00 diff) |
| **Impuesto IVA 16% ($ USD)** | 30,79 $ | 30,79 $ | Exacto (0.00 diff) |
| **Total Factura ($ USD)** | 369,73 $ | 369,73 $ | Exacto (0.00 diff) |
| **Retención IVA 75% ($ USD)** | 23,09 $ | 23,09 $ | Exacto (0.00 diff) |
| **Neto a Pagar ($ USD)** | 346,64 $ | 346,64 $ | Exacto (0.00 diff) |

---

## 4. Integridad Transaccional y Anti-Duplicidad

### Regla 1: Anti-Duplicidad Estricta
Antes de modificar cualquier saldo de inventario, el backend evalúa si ya existe una orden de compra registrada con el mismo `NumeroFactura` para el mismo `ProveedorId`. Si existe, rechaza la operación inmediatamente con HTTP 400 (`BadRequest`), evitando duplicaciones por reintentos o doble clic del usuario.

### Regla 2: Persistencia Atómica Única
El registro de compras ejecuta:
1. Actualización de costos base unitarios en `Insumo`.
2. Actualización / Creación de `StockSede` en Almacén Principal.
3. Inserción de auditoría en `MovimientoInsumo`.
4. Creación de `OrdenCompraInventario` vinculada con su `DesgloseTributario`.

Todas las entidades se registran en el mismo `SatHospitalarioDbContext` y se confirman con un **único `SaveChangesAsync(ct)`**. Si la inserción financiera o de inventario falla, ninguna entidad es persistida, garantizando consistencia ACID absoluta.

---

## 5. Matriz de Descuentos por Volumen (Caso Real Droguería JOSKAR N° 00072377)

Las droguerías farmacéuticas aplican descuentos globales comerciales a pie de factura (ej. "Descuento Volumen 1.00%"). En la legislación tributaria y normas contables venezolanas, este descuento afecta el valor neto gravable o exento antes de determinar el total de la venta a pagar:

- **Proveedor:** DROGUERÍA JOSKAR C.A. (RIF: J309997807)
- **Factura:** 00072377 | **N° Control:** 00-00079966
- **Tasa BCV:** 876.80 Bs/$ | **Retención SENIAT:** 0.00% (100% Exento)
- **Detalle de Renglones:** 5 ítems de Dosis Entera/Insumos (Azolina, Ceftriaxona, Flumacenil, Haloperidol, Meropenem).

| Concepto Fiscal | Factura Física JOSKAR | SistemaSatHospitalario (Frontend & Backend) | Estado |
|---|---|---|---|
| **Sub-Total Bruto (Bs.)** | 375.021,11 Bs. | 375.021,11 Bs. | Exacto (0.00 diff) |
| **Sub-Total Bruto ($ USD)** | 427,72 $ | 427,72 $ | Exacto (0.00 diff) |
| **Descuento Volumen 1.00% (Bs.)** | 3.750,21 Bs. | 3.750,21 Bs. | Exacto (0.00 diff) |
| **Descuento Volumen 1.00% ($ USD)** | 4,29 $ (o 4,28 $ exacto en tasa) | 4,28 $ | Exacto en moneda base |
| **Monto Total Exento Neto (Bs.)** | 371.270,90 Bs. | 371.270,90 Bs. | Exacto (0.00 diff) |
| **Monto Total Exento Neto ($ USD)** | 423,44 $ | 423,44 $ | Exacto (0.00 diff) |
| **Base Imponible 16% ($ USD)** | 0,00 $ | 0,00 $ | Exacto (0.00 diff) |
| **Impuesto IVA 16% ($ USD)** | 0,00 $ | 0,00 $ | Exacto (0.00 diff) |
| **Total Factura (Venta) (Bs.)** | 371.270,90 Bs. | 371.270,90 Bs. | Exacto (0.00 diff) |
| **Total Factura (Venta) ($ USD)** | 423,44 $ | 423,44 $ | Exacto (0.00 diff) |
| **Saldo Neto Proveedor CxP ($ USD)** | 423,44 $ | 423,44 $ | Exacto (0.00 diff) |

### Reglas de Persistencia y Modalidades de Descuento:
1. `OrdenCompraInventario.MontoDescuentoUSD` almacena el descuento comercial concedido por el proveedor.
2. `MontoExentoUSD` y `MontoBaseImponibleUSD` se almacenan netos del descuento conforme al Libro de Compras SENIAT.
3. El total de la factura y la cuenta por pagar reflejan el total real neto ($423,44), eliminando cobros indebidos al hospital.

### Modalidades de Entrada Soportadas en Frontend:
- **📊 Modo Porcentaje (`%`):** Calcula automáticamente el equivalente exacto en Bs. y USD ($) sobre el subtotal bruto.
- **🇻🇪 Modo Monto en Bolívares (`Bs.`):** Permite ingresar directamente el monto de descuento impreso en la factura en Bs. (ej. 3.750,21 Bs.), deduciéndolo de la base exenta/imponible y convirtiéndolo a USD por tasa vinculada.
- **💵 Modo Monto en Dólares (`$ USD`):** Permite ingresar el monto exacto en USD (ej. $4,28 o $4,29) garantizando correspondencia con el renglón impreso en la factura física de la droguería.
- **🏷️ Descuento por Renglón Opcional:** En el formulario de incorporación de insumos se incluye un campo opcional `% Desc. Renglón` que descuenta del costo unitario / total el porcentaje comercial (DC, PP, DP) sobre el PVP antes de agregarlo al carrito.

