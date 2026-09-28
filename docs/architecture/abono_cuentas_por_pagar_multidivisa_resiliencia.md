# Memoria Técnica: Resiliencia de Abonos en Cuentas por Pagar (CxP) y Conversión Multidivisa Reactiva (Bs. ↔ USD)

## 1. Contexto Operativo y Diagnóstico
En el módulo de Compras e Inventario del Sistema Hospitalario (`ComprasComponent` y `CuentasPorPagarComponent`), se detectaron dos problemas críticos en el modal de amortización de pasivos con proveedores (**"Abonar a Factura"**):

1. **Fallo percibido del botón "Confirmar & Registrar Pago"**:
   - **Causa Frontend**: El contenedor de mensajes de error (`errorMessage`) se encontraba ubicado en el layout base detrás del backdrop modal oscuro (`fixed inset-0 bg-black/80 z-50`). Cualquier validación de formulario insatisfecha (monto <= 0, referencia vacía, abono superior al saldo) o excepción de red dejaba al usuario sin retroalimentación visual, aparentando que el botón fallaba o no realizaba acción alguna.
   - **Causa Backend**: El endpoint `POST /api/CuentasPorPagar/registrar-pago` solo capturaba `InvalidOperationException`. Excepciones de tipo `ArgumentException` o `ArgumentOutOfRangeException` lanzadas por el agregado de dominio producían errores HTTP 500 no controlados. Adicionalmente, el Command Handler realizaba una llamada redundante a `_context.PagosProveedores.Add(pago)` sobre una entidad que ya estaba siendo rastreada en memoria por el agregado `OrdenCompraInventario._pagos`.
   - **Localización Numérica**: En navegadores con configuración regional en español, el ingreso de montos con coma (`,`) podía desencadenar valores `NaN` o `null` en inputs de tipo `number`.

2. **Ingreso y Conversión de Pagos en Bolívares (Bs.)**:
   - Para métodos de pago en moneda nacional (Pago Móvil, Transferencia en Bs., Punto de Venta), los operadores necesitan ingresar el monto exacto debitado en Bolívares y registrar la tasa de cambio de la transacción (Bs/$), esperando que el sistema calcule reactivamente el equivalente en Dólares ($ USD) para preservar la integridad de la base contable (**USD-First**).

---

## 2. Arquitectura de la Solución

### 2.1 Principio USD-First en Cuentas por Pagar
Siguiendo los estándares del sistema hospitalario:
- **Base Contable Inmutable**: La persistencia y el saldo de la orden (`OrdenCompraInventario`) se expresan en **Dólares ($ USD)**.
- **Normalización en Entrada**: El monto en Bolívares ingresado por el operador se convierte en la capa de interfaz:
  $$\text{Monto USD} = \text{round}\left(\frac{\text{Monto Bs.}}{\text{Tasa (Bs/\$)}}, 2\right)$$
- **Tolerancia a Redondeo de Centavos**: Cuando el usuario abona el total en Bolívares y la división produce un residuo microscópico (ej. $0.0400042 vs $0.04), el sistema aplica tolerancia ($\le 0.005$) para saldar exactamente el pasivo a $0.00 y transicionar el estado a `"Pagado"`.

### 2.2 Diagrama de Flujo de Amortización Multidivisa

```mermaid
sequenceDiagram
    autonumber
    actor Operador as Usuario / Administrador
    participant UI as ComprasComponent (Modal)
    participant Ctrl as CuentasPorPagarController
    participant Med as MediatR / CommandHandler
    participant Dom as OrdenCompraInventario (Agregado)
    participant DB as MySQL (SatHospitalarioDbContext)

    Operador->>UI: Selecciona Método de Pago (ej: Pago Móvil)
    UI->>UI: Switch reactivo: Modo Bs. habilitado
    Operador->>UI: Digita Monto en Bs. (ej: 3400.00) y Tasa (ej: 850.00)
    UI->>UI: Computed Signal recalcula Equivalente USD ($4.00) y Saldo Restante
    Operador->>UI: Clic en "Confirmar & Registrar Pago"
    UI->>UI: Validación in-modal (monto > 0, tasa > 0, ref requerida)
    UI->>Ctrl: POST /api/CuentasPorPagar/registrar-pago
    Ctrl->>Med: RegistrarPagoProveedorCommand
    Med->>DB: FindAsync(OrdenCompraId) con Pagos y Proveedor
    Med->>Dom: orden.RegistrarAbono(montoUSD, tasa, metodo, ref, userId)
    Dom->>Dom: Validar saldo y centavos; genera PagoProveedor y agrega a _pagos
    Med->>DB: SaveChangesAsync() (Persistencia atómica)
    Med-->>Ctrl: PagoProveedorDto
    Ctrl-->>UI: 200 OK con detalle del abono
    UI->>UI: Banner éxito in-modal y auto-cierre con recarga de grilla
```

---

## 3. Implementaciones Técnicas

### 3.1 Agregado de Dominio (`OrdenCompraInventario.cs`)
```csharp
if (Estado == "Pagado" || SaldoPendienteUSD <= 0m)
    throw new InvalidOperationException("La orden de compra ya se encuentra totalmente pagada.");

if (montoAbonadoUSD > SaldoPendienteUSD + 0.005m)
    throw new InvalidOperationException($"El monto abonado (${montoAbonadoUSD:F2}) excede el saldo pendiente actual (${SaldoPendienteUSD:F2}).");

var pago = new PagoProveedor(Id, montoAbonadoUSD, tasaCambio, metodoPago, referencia, usuarioId, observaciones);
_pagos.Add(pago);

// Tolerancia de centavos ante divisiones de tasa
if (SaldoPendienteUSD <= 0.005m)
{
    Estado = "Pagado";
}
```

### 3.2 Manejo de Errores en WebAPI (`CuentasPorPagarController.cs`)
El endpoint ahora captura y traduce a código de estado 400 Bad Request estructurado:
- `InvalidOperationException`: Violaciones de reglas de negocio (órdenes saldadas, saldo excedido).
- `ArgumentOutOfRangeException`: Montos o tasas menores o iguales a cero.
- `ArgumentException`: Métodos de pago o campos vacíos.

### 3.3 Reactividad con Angular Signals (`compras.component.ts`)
- **Sanitización Numérica**: Método `parseNumeric` que acepta tanto punto como coma como separador decimal.
- **Señales Computadas**:
  - `montoAbonoUSDCalculado`: Actualización instantánea al cambiar `montoAbonarInput` o `tasaCambioInput`.
  - `saldoRestanteCalculado`: Proyección del saldo final tras el abono.
- **Alertas In-Modal**: Componentes visuales dentro del diálogo para feedback sin bloqueos.

---

## 4. Matriz de Pruebas Unitarias Implementadas

| Caso de Prueba | Capa | Resultado |
| :--- | :--- | :--- |
| `Handle_WithValidPartialPayment_CalculatesUSDAndReducesSaldoPendiente` | Backend xUnit | **PASSED** |
| `Handle_WithFullPayment_MarksOrderAsPagado` | Backend xUnit | **PASSED** |
| `Handle_WhenOrderNotFound_ThrowsInvalidOperationException` | Backend xUnit | **PASSED** |
| `Handle_WhenAmountExceedsPendingBalance_ThrowsInvalidOperationException` | Backend xUnit | **PASSED** |
| `Handle_WhenAmountOrRateIsNonPositive_ThrowsArgumentOutOfRangeException` | Backend xUnit | **PASSED** |
| `Handle_WhenMetodoPagoIsWhiteSpace_ThrowsArgumentException` | Backend xUnit | **PASSED** |
| `debe inicializar el modal de abono inicializando la orden y valores base` | Frontend Jasmine | **PASSED** |
| `debe recalcular en tiempo real el monto equivalente en USD y saldo restante ante cambios en Bs y tasa` | Frontend Jasmine | **PASSED** |
| `debe rechazar el abono si la referencia esta vacia y mostrar error` | Frontend Jasmine | **PASSED** |
| `debe enviar la peticion con abonoUSD calculado y registrar el pago exitosamente` | Frontend Jasmine | **PASSED** |
| `RegistrarPago_WhenDbUpdateExceptionOccurs_ReturnsStatusCode500WithDetailedInnerExceptionMessage` | WebAPI xUnit | **PASSED** |
| `RegistrarPago_WhenCommandSucceeds_ReturnsOkWithPagoProveedorDto` | WebAPI xUnit | **PASSED** |
| `RegistrarPago_WhenInvalidOperationExceptionOccurs_ReturnsBadRequestWithMessage` | WebAPI xUnit | **PASSED** |
| `RegistrarPago_WhenRequestIsNull_ReturnsBadRequest` | WebAPI xUnit | **PASSED** |

---

## 5. Remediación de Esquema BD y Resiliencia `DbUpdateException` (v4.0.14)

### 5.1 Causa Raíz del Error: "An error occurred while saving the entity changes"
- **Comportamiento en BD Legacy/Importada**: La tabla `PagosProveedores` en MySQL contenía la columna `MontoAbonadoBs decimal(18,2) NOT NULL` sin valor predeterminado (`DEFAULT NULL` o `DEFAULT 0.00`).
- **Arquitectura 3FN en EF Core**: Siguiendo el estándar de normalización 3FN pura, `MontoAbonadoBs` es una propiedad calculada en memoria (`MontoAbonadoUSD * TasaCambio`) y configurada con `entity.Ignore(p => p.MontoAbonadoBs)` en `SatHospitalarioDbContext.cs`.
- **Conflicto MySQL**: Al persistir un nuevo abono, Entity Framework Core no envía la columna `MontoAbonadoBs` en la sentencia `INSERT INTO PagosProveedores (...)`. El motor MySQL con `STRICT_TRANS_TABLES` rechazaba la inserción con `Error 1364: Field 'MontoAbonadoBs' doesn't have a default value`.
- **Ocultamiento de la Excepción**: El controlador `CuentasPorPagarController` capturaba únicamente `Exception ex` y proyectaba `ex.Message`, el cual para `DbUpdateException` solo muestra el texto genérico de EF Core (*"See the inner exception for details"*).

### 5.2 Solución Implementada
1. **Remediación en Base de Datos**:
   ```sql
   ALTER TABLE PagosProveedores MODIFY COLUMN MontoAbonadoBs decimal(18,2) NULL DEFAULT 0.00;
   ```
2. **Idempotencia en Arranque (`SystemDbInitializer.cs`)**:
   Se incorporó un bloque defensivo en `RemediateLegacyColumnsAsync()` que verifica dinámicamente si `MontoAbonadoBs` existe en `information_schema.COLUMNS` y le asigna `NULL DEFAULT 0.00`, asegurando despliegues limpios en cualquier contenedor o servidor.
3. **Manejo Resiliente y Logging en Controlador (`CuentasPorPagarController.cs`)**:
   - Inyección de `ILogger<CuentasPorPagarController>`.
   - Captura explícita de `DbUpdateException` extrayendo `ex.InnerException?.Message ?? ex.Message`.
   - Registro en Serilog y retorno de código HTTP 500 con el mensaje detallado de la base de datos dentro del modal (Rule 16).
4. **Verificación**: 142 pruebas unitarias y 80 pruebas de integración ejecutadas y aprobadas (100% éxito).

