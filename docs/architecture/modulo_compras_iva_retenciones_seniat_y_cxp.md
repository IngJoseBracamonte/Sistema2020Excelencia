# Memoria de Arquitectura: Módulo de Compras con Desglose Tributario (IVA 16% / Exento), Retenciones SENIAT y Cuentas por Pagar (CxP)

## 1. Executive Summary & Contexto de Negocio
En el sistema hospitalario venezolano, la adquisición de insumos médicos y farmacéuticos está sujeta a normativas fiscales específicas (SENIAT - Contribuyentes Especiales). Determinados insumos gozan de exención tributaria (material médico-quirúrgico y medicamentos esenciales), mientras que otros están gravados con la alícuota general de IVA (16%).
Como agente de retención (Contribuyente Especial), la institución hospitalaria está obligada por ley a retener un porcentaje del IVA facturado (habitualmente el 75% o 100%), enterándolo directamente a la administración tributaria.

Por consiguiente, el monto líquido o neto adeudado al proveedor en **Cuentas por Pagar (CxP)** no equivale al total de la factura, sino al:
$$\text{Neto a Pagar (CxP)} = \text{Total Factura} - \text{IVA Retenido}$$

Esta memoria técnica documenta la arquitectura de dominio, persistencia EF Core, API REST y experiencia de usuario (Angular Signals) implementada en la versión v4.0.13.

---

## 2. Blueprint Arquitectónico y Modelo de Dominio

### 2.1 Principios Rectores
1. **USD-First**: Toda la persistencia y operaciones contables base se efectúan en Dólares ($ USD).
2. **Normalización 3FN y Desglose Atómico**:
   - Cada renglón de compra especifica explícitamente su tratamiento tributario (`AplicaIva: boolean`, con alícuota por defecto 16%).
   - La orden de compra (`OrdenCompraInventario`) persiste de forma inmutable el desglose:
     - `MontoBaseImponibleUSD`
     - `MontoExentoUSD`
     - `MontoIvaUSD`
     - `PorcentajeRetencionIva` (0%, 75%, 100%)
     - `MontoIvaRetenidoUSD`
     - `MontoTotalFacturaUSD`
     - `MontoTotalUSD` (Neto adeudado al proveedor para CxP)

### 2.2 Diagrama de Flujo y Secuencia

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Compras
    participant UI as ComprasComponent (Angular 19)
    participant Ctrl as InventoryController
    participant DB as MySQL (SatHospitalarioDbContext)
    participant CxP as CuentasPorPagarController / Handler

    Admin->>UI: Ingresa Renglones de Insumos (Marca Exento o Aplica IVA 16%)
    Admin->>UI: Selecciona % de Retención IVA SENIAT (75%, 100%, 0%)
    UI->>UI: Signals computan Base, Exento, IVA, Retención y Saldo Neto CxP
    Admin->>UI: Clic en "Confirmar e Ingresar a Inventario"
    UI->>Ctrl: POST /api/admin/inventory/record-purchase (con flags de IVA y Retención)
    Ctrl->>DB: Actualiza StockSede, Crea MovimientoInsumo por ítem
    Ctrl->>DB: Crea OrdenCompraInventario con Desglose Tributario Atómico
    DB-->>Ctrl: Commit exitoso
    Ctrl-->>UI: 200 OK

    Note over UI,CxP: Flujo de Amortización / Abono en Cuentas por Pagar
    Admin->>CxP: GET /api/CuentasPorPagar/ordenes-compra
    CxP-->>UI: Retorna OrdenCompraDto con desglose completo y SaldoPendienteUSD
    Admin->>UI: Registra Abono (Bs. con tasa o USD)
    UI->>CxP: POST /api/CuentasPorPagar/registrar-pago
    CxP->>DB: Registra PagoProveedor y evalúa tolerancia <= $0.005 para marcar 'Pagado'
```

---

## 3. Implementación Técnica en Código

### 3.1 Agregado de Dominio y Value Object (`OrdenCompraInventario.cs`)
El modelo encapsula los datos impositivos en el Value Object / Record inmutable `DesgloseTributario` (eliminando la sobrecarga de parámetros primitivos según la regla S107):
```csharp
public record DesgloseTributario(
    decimal MontoBaseImponibleUSD,
    decimal MontoExentoUSD,
    decimal MontoIvaUSD,
    decimal PorcentajeRetencionIva
);

public OrdenCompraInventario(
    string numeroFactura, 
    DateTime fechaEmision, 
    DesgloseTributario desglose,
    Guid? proveedorId = null, 
    string? observaciones = null)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura);
    ArgumentNullException.ThrowIfNull(desglose);

    if (desglose.MontoBaseImponibleUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "La base imponible no puede ser negativa.");
    if (desglose.MontoExentoUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto exento no puede ser negativo.");
    if (desglose.MontoIvaUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto de IVA no puede ser negativo.");
    if (desglose.PorcentajeRetencionIva < 0 || desglose.PorcentajeRetencionIva > 100) 
        throw new ArgumentOutOfRangeException(nameof(desglose), "El porcentaje de retención debe estar entre 0 y 100.");

    var totalFactura = Math.Round(desglose.MontoBaseImponibleUSD + desglose.MontoExentoUSD + desglose.MontoIvaUSD, 2);
    if (totalFactura <= 0) 
        throw new ArgumentOutOfRangeException(nameof(desglose), "El monto total de la factura debe ser mayor a cero.");

    Id = Guid.NewGuid();
    NumeroFactura = numeroFactura.Trim();
    ProveedorId = proveedorId;
    FechaEmision = fechaEmision;
    MontoBaseImponibleUSD = Math.Round(desglose.MontoBaseImponibleUSD, 2);
    MontoExentoUSD = Math.Round(desglose.MontoExentoUSD, 2);
    MontoIvaUSD = Math.Round(desglose.MontoIvaUSD, 2);
    PorcentajeRetencionIva = Math.Round(desglose.PorcentajeRetencionIva, 2);
    MontoIvaRetenidoUSD = Math.Round(MontoIvaUSD * (PorcentajeRetencionIva / 100m), 2);
    MontoTotalFacturaUSD = totalFactura;
    
    // El monto neto a pagar al proveedor es el total de la factura menos el IVA retenido
    MontoTotalUSD = Math.Round(MontoTotalFacturaUSD - MontoIvaRetenidoUSD, 2);
    Estado = "PorPagar";
    Observaciones = observaciones?.Trim();
}
```

### 3.2 Migración EF Core
Se incluyó la migración `20260925050343_AddIvaAndRetencionesToOrdenCompraInventario` con precisión `decimal(18,2)` para los nuevos campos tributarios:
- `MontoBaseImponibleUSD`
- `MontoExentoUSD`
- `MontoIvaUSD`
- `PorcentajeRetencionIva`
- `MontoIvaRetenidoUSD`
- `MontoTotalFacturaUSD`

### 3.4 Ingreso Multidivisa Resiliente (USD / Bs) y Tasa de Compra Vinculada (v4.0.14)
Para permitir que los operadores de compras ingresen montos en Bolívares (Bs.) con su respectiva tasa de compra pactada con el proveedor:
1. **Tasa de Compra Vinculada (`TasaCambio`)**:
   - Persistida en `OrdenesCompraInventario.TasaCambio decimal(18,4) NOT NULL DEFAULT 1.0000`.
   - Modificable en el encabezado de compra (inicializada por defecto con la tasa oficial del día).
2. **Propiedades Calculadas en Memoria (3FN Pura)**:
   - Siguiendo estrictamente la Tercera Forma Normal (3FN), no se duplican columnas estáticas en base de datos para los montos en Bs.
   - La entidad `OrdenCompraInventario` expone:
     - `MontoTotalFacturaBs => Math.Round(MontoTotalFacturaUSD * TasaCambio, 2)`
     - `MontoTotalBs => Math.Round(MontoTotalUSD * TasaCambio, 2)`
     - `SaldoPendienteBs => Math.Round(SaldoPendienteUSD * TasaCambio, 2)`
   - Estas propiedades están configuradas con `builder.Entity<OrdenCompraInventario>().Ignore(...)` en EF Core.
3. **Frontend Reactivo con Selector de Moneda y Live Badges**:
   - Selector interactivo `[ 💵 Dólares ($) ]` / `[ 🇻🇪 Bolívares (Bs.) ]` en `ComprasComponent`.
   - Conversión reactiva inmediata:
     - Ingreso en Bs: calcula costo en USD (`Monto Bs / Tasa`) con badge en tiempo real `≈ $ X.XXXX USD`.
     - Ingreso en USD: calcula costo en Bs (`Monto USD * Tasa`) con badge en tiempo real `≈ Bs. Y.YY`.
   - Sanitización decimal tolerante (`.` y `,`) mediante `parseNumeric`.
   - Muestreo dual en carrito de compras (Costo Unitario y Subtotal en USD y Bs.).
4. **Trazabilidad de Auditoría Completa**:
   - `MovimientoInsumo.Motivo` registra el costo unitario en USD, el costo equivalente en Bs y la tasa vinculada (`Bs. X @ Tasa: Y Bs/$`).
### 3.5 Alícuotas de IVA Abiertas y Flexibles por Renglón & Tasa de Compra Histórica (v4.0.15)
A partir de los requerimientos operativos de facturación de compras:
1. **Alícuota de IVA Abierta y Editable por Renglón**:
   - Se elimina la restricción de IVA fijado únicamente al 16%. El operador puede seleccionar alícuotas comunes (`16%`, `8%`) o escribir de forma totalmente libre cualquier alícuota numérica porcentual (`%`) directamente en el formulario.
   - En el backend (`InventoryController.RecordPurchase`), cada renglón de compra computa su IVA con `item.PorcentajeIva >= 0 ? item.PorcentajeIva : 16.00m` si `AplicaIva` es verdadero, permitiendo facturas mixtas con insumos a diferentes alícuotas y exentos en una misma orden de compra.
   - La trazabilidad del Kárdex (`MovimientoInsumo.Motivo`) refleja la alícuota específica aplicada: `[IVA 16%]`, `[IVA 8%]` o `[Exento]`.
2. **Reubicación Ergonómica y Desvinculación de Tasa Oficial**:
   - La tasa de compra se traslada a una tarjeta destacada directamente en la sección operativa de carga de renglones, mejorando su visibilidad y contraste.
   - Se remueve la etiqueta de "Tasa Oficial" para permitir el registro natural de compras de días anteriores o negociadas con tasas históricas diferentes a la tasa del día actual.

### 3.6 Modelo Híbrido de Retención de IVA SENIAT por Proveedor y en Compra (v4.0.16)
Siguiendo las mejores prácticas de sistemas ERP hospitalarios y la providencia administrativa del SENIAT:
1. **Configuración Predeterminada en Catálogo de Proveedores**:
   - La entidad `Proveedor` persiste `PorcentajeRetencionIva decimal(18,2) NOT NULL DEFAULT 75.00`.
   - El modal de creación de proveedores (`openNewProveedorModal`) permite asignar su régimen habitual (`75% General`, `0% Sin Retención`, `100% Total`).
2. **Precarga Reactiva en el Formulario de Compra**:
   - Al seleccionar un proveedor en el autocompletado (`selectProveedor`), el sistema precarga automáticamente su régimen predeterminado en `retencionIvaPorcentaje`.
3. **Ergonomía UI & Punto de Decisión Final**:
   - El formulario del panel izquierdo queda completamente despejado, enfocado únicamente en la carga de ítems (Insumo -> Tasa -> Costo -> Alícuota -> Agregar a lista).
   - El bloque completo de Retención SENIAT y explicación de liquidación fiscal se ubica en el **panel derecho, inmediatamente encima del botón `CONFIRMAR & PROCESAR INGRESO DE COMPRAS`**.
   - El operador puede verificar el cálculo de la factura y ajustar la retención con un solo clic si esa factura específica amerita una alícuota diferente, visualizando de inmediato el desglose didáctico antes de guardar.

### 3.7 Refinamiento Geométrico Rectangular, Alineación y Stacking Context (v4.0.17)
1. **Alineación Simétrica y Formas Rectangulares**:
   - Reemplazo de geometrías tipo cápsula/píldora por rectángulos nítidos (`rounded-lg`, `rounded-md`) y sombras interiores consistentes (`shadow-inner`).
   - Emparejamiento milimétrico de alturas entre la columna de Kárdex y la columna de Costo (`h-11`), integrando un indicador inferior de Unidad de Medida que alinea perfectamente con el badge reactivo de conversión multidivisa (`≈ $ USD` / `≈ Bs.`).
   - Reorganización de alícuotas y regímenes de IVA en cuadrícula simétrica de 2 columnas (`whitespace-nowrap`), garantizando legibilidad total sin quiebres de texto.
   - Limpieza del encabezado principal eliminando leyendas redundantes y despejando la cabecera de la lista de ítems a recibir.
2. **Jerarquía Visual de Capas (Stacking Context en CSS)**:
   - Se corrigió la precedencia visual en `user-layout.component.ts` asignando `relative z-30` a la barra superior `<header>` y normalizando el contenedor de contenido a `z-auto` (`relative`), eliminando el problema por el cual el panel de notificaciones quedaba atrapado detrás del cuerpo de la página.
   - En `notification-center.component.ts`, el overlay de captura de clics exteriores se ajustó a `z-[200]` y el dropdown a `z-[250]`, garantizando que flote siempre al frente en todos los módulos del sistema.

---

## 4. Matriz de Pruebas y Validación de Calidad

| Capa | Componente / Suite | Casos Validados | Resultado |
| :--- | :--- | :--- | :--- |
| **Backend (Domain)** | `ProveedorRetencionTests` | 4 pruebas (Valores por defecto 75%, Valores personalizados 0% y 100%, Validación de rango 0-100%, Actualización de porcentaje) | **PASSED (100%)** |
| **Backend (Domain)** | `OrdenCompraInventarioIvaRetencionTests` | 8 pruebas (Retención 75% caso DROCAR, Retención 100%, 0%, Facturas Exentas, Alícuota personalizada de IVA (8%), Abonos parciales y totales, Vinculación de `TasaCambio` y cálculos automáticos en Bs, Amortización con tasa) | **PASSED (100%)** |
| **Backend (Application)** | `RegistrarPagoProveedorCommandHandlerTests` | 6 pruebas (Abonos parciales, Abonos totales, Validación de saldo, Validación de argumentos, DTO mapping) | **PASSED (100%)** |
| **Backend (Integration)** | `InventoryAndReplenishmentIntegrationTests` | 3 pruebas E2E en MySQL (Compra con tasa vinculada, persistencia de `TasaCambio`, `MontoTotalBs`, `SaldoPendienteBs`, auditoría en kárdex) | **PASSED (100%)** |
| **Frontend (Testing)** | `compras.component.spec.ts` | 13 pruebas (Modelo híbrido de retención por proveedor, creación con retención, anulación contextual en compra, alícuotas abiertas, cálculo de IVA general y 8%, retención SENIAT, ingreso en Bs con conversión a USD, alternancia de selector de moneda, modal de abono y sanitización) | **PASSED (100%)** |
| **Verificación Terna** | CLI / Pipeline | 151 Unit Tests .NET (0 fallos), Pruebas de Integración (0 fallos), `tsc --noEmit` 0 errores, `npm run build` exitoso | **PASSED (100%)** |

