# Remediación Integral: Error al Consolidar / Liquidar Cuenta en Cuentas por Cobrar

**Fecha:** 2026-10-07  
**Módulo:** Admisión / Facturación / Cuentas por Cobrar (`ReceivablesComponent` & `SettleARCommandHandler`)  
**Versión:** 4.0.14  
**Impacto:** Crítico - Operación Financiera / Liquidación de Saldos Multidivisa  

---

## 1. Contexto y Causa Raíz (RCA)

### 1.1 Síntoma
Al intentar consolidar y liquidar una cuenta por cobrar (caso del paciente: JULIO GONZALEZ • PARTICULAR por un monto de $522.00 cancelado mediante Pago Móvil por Bs. 444.958,02 con tasa de cambio oficial), la aplicación mostraba un `alert()` nativo del navegador:
> *"servidorex dice: Fallo en la liquidación: Error al procesar el cobro."*

### 1.2 Diagnóstico Técnico

1. **Desconexión Antipatrón en Backend (`SettleARCommandHandler.cs`):**
   - El handler previo ejecutaba `_context.ChangeTracker.Clear()` y consultaba `CuentaPorCobrar` con `.AsNoTracking()`.
   - Luego, insertaba `ReciboFactura` y `DetallePago`, ejecutaba `SaveChangesAsync()`, y posteriormente intentaba actualizar `CuentaPorCobrar` mediante `ExecuteUpdateAsync()` con la condición:
     ```csharp
     if (rowsAffected == 0)
     {
         if (checkAr?.Estado != EstadoConstants.Cobrada && checkAr?.Estado != EstadoConstants.Parcial)
             throw new DbUpdateConcurrencyException("No se pudo actualizar el saldo...");
     }
     ```
   - Al estar `ar.Estado == EstadoConstants.Pendiente`, si `ExecuteUpdateAsync()` retornaba 0 (debido al comportamiento de MySQL Pomelo donde `UseAffectedRows` puede reportar 0 si no hay delta o en contextos de transacciones aisladas), se disparaba `DbUpdateConcurrencyException`, abortando la operación.
   - Además, si la llamada a `_notificationService.CreatePersistentNotificationAsync()` fallaba (por conexión de SignalR o timeout), la excepción no estaba protegida y arruinaba la liquidación contable.
   - `DetallePago` persistía `MetodoPagoId = null` en lugar del GUID del catálogo (`3FN`).
   - La búsqueda del recibo borrador evaluaba `r.EstadoFiscalNav.Nombre == EstadoConstants.Borrador` realizando un `INNER JOIN` innecesario con texto plano en lugar de la clave primaria normalizada `r.EstadoFiscalId == EstadoFiscalConstants.BorradorId`.

2. **Enmascaramiento de Errores y Violación de UI (Frontend - `receivables.component.ts`):**
   - La captura del error en frontend buscaba únicamente `err.error?.Error || err.error?.error`.
   - Cuando ASP.NET Core devolvía respuestas estructuradas (`err.error.message`, `err.error.detail`, o texto plano), estas quedaban en `undefined`, cayendo en el fallback genérico estático `"Error al procesar el cobro."`.
   - El error se desplegaba mediante `alert(...)` de JavaScript, violando la **Regla 16** del sistema (*Feedback Contextual Dentro del Modal*).
   - No existía banner visual dentro del modal de liquidación para informar al usuario de cualquier eventualidad sin bloquear el navegador.

---

## 2. Solución Aplicada

### 2.1 Backend: Atomicidad DDD y Normalización 3FN (`SettleARCommandHandler.cs`)
- **Seguimiento Nativo (Change Tracking):** Se eliminó el uso de `ChangeTracker.Clear()` y `ExecuteUpdateAsync()`. La entidad `CuentaPorCobrar` se carga con tracking y relaciones:
  ```csharp
  var ar = await _context.CuentasPorCobrar
      .Include(a => a.Cuenta)
          .ThenInclude(c => c.Paciente)
      .FirstOrDefaultAsync(a => a.Id == request.ArId, cancellationToken);
  ```
- **Normalización 3FN en Recibos y Catálogos:**
  - Búsqueda directa por `r.EstadoFiscalId == EstadoFiscalConstants.BorradorId`.
  - Vinculación del `MetodoPagoId` desde `CatalogoMetodosPago`.
- **Regla de Dominio y Tolerancia a Centavos ($\le 0.005$ USD):**
  - Se utiliza el método de dominio `ar.SincronizarMontos(ar.MontoTotalBase, nuevoMontoPagado)`, que aplica la tolerancia oficial para saldos residuales provocados por conversiones Bs/$.
- **Transacción Atómica Única:** Todo el conjunto (Recibo + Detalles + CuentaPorCobrar) se persiste en una sola llamada a `await _context.SaveChangesAsync(cancellationToken)`.
- **Resiliencia en Notificaciones:** La emisión de notificación push SignalR se encapsuló en un bloque try/catch con `_logger?.LogWarning` para evitar que un problema de red SignalR afecte una transacción financiera exitosa.

### 2.2 Frontend: Feedback Contextual sin Bloqueos (`ReceivablesComponent`)
- **Signal Dedicado:** Se incorporó `settlementErrorMessage = signal<string | null>(null)`.
- **Extracción Resiliente:** Se extrae el mensaje de error considerando `err.error?.message`, `err.error?.error`, `err.error?.detail`, `err.error?.title` o cadenas planas.
- **Eliminación Total de `alert()`:** Se erradicó el alert nativo.
- **Banner Neón Dentro del Modal (Regla 16):**
  - Diseñado con estilos `bg-rose-500/10 border-rose-500/30 text-rose-400` y efecto glassmorphic neón visible dentro del modal activo.
  - Limpieza automática al abrir el cobro o agregar un nuevo abono.

---

## 3. Pruebas Unitarias y Cobertura (TDD)

### 3.1 Backend (`SettleARCommandHandlerTests.cs`)
1. `Handle_Should_SettleAR_Completely_When_PaidWithPagoMovilInBolivares`: Simula el caso exacto de $522.00 con Pago Móvil en Bs. 444,958.02 a tasa 852.41, verificando el detalle de pago, el método de pago 3FN y el estado `Cobrada`.
2. `Handle_Should_SettleAR_WithToleranciaCentavos_When_RoundingDifferenceLessThan0005`: Valida la tolerancia residual ($\le 0.005$ USD).
3. `Handle_Should_SettleAR_Partially_When_PaymentIsLessThanTotal`: Valida amortizaciones parciales.
4. `Handle_Should_ThrowKeyNotFoundException_When_ARDoesNotExist`: Valida excepción cuando el registro no existe.
5. `Handle_Should_ThrowInvalidOperationException_When_TasaCambioIsMissingOrZero`: Valida que la tasa de cambio sea estrictamente positiva.

### 3.2 Frontend (`receivables.component.spec.ts`)
1. Validación de inicialización de cuentas y tasa.
2. Limpieza de `settlementErrorMessage` al abrir el cobro.
3. Captura contextual de errores del backend dentro del signal sin invocar `window.alert`.
4. Cierre exitoso y reseteo reactivo del modal tras liquidar.

---

## 4. Terna de Verificación Obligatoria
- **.NET 9 WebAPI (Release):** 0 errores, 0 warnings.
- **Suite de Pruebas Unitarias C#:** 234/234 superadas.
- **Frontend TypeScript (`tsc --noEmit`):** 0 errores de tipado.
- **Frontend Build (`npm run build`):** 0 errores, empaquetado de producción generado correctamente.
