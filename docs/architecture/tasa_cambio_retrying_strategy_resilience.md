# Arquitectura: Resiliencia en Actualización de Tasa de Cambio y Compatibilidad con MySqlRetryingExecutionStrategy

## 1. Contexto y Diagnóstico
Al actualizar la tasa de cambio oficial (por ejemplo, a `849.56` Bs./$) desde los módulos de **Facturación** (`/facturacion`) o **Cierre de Cuenta** (`/cierre-cuenta`), la solicitud fallaba arrojando en pantalla:
> `ATENCIÓN / ERROR: Error al actualizar la tasa.`

### Causa Raíz Técnica:
1. **Incompatibilidad con `MySqlRetryingExecutionStrategy` en EF Core**:
   - En `MySqlDatabaseProvider.cs`, la configuración de la conexión MySQL incluye:
     ```csharp
     b.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null);
     ```
     lo que activa la estrategia de ejecución `MySqlRetryingExecutionStrategy` de Pomelo / EF Core.
   - En `UpdateTasaCambioCommandHandler.cs`, se ejecutaba:
     ```csharp
     using var transaction = await _context.BeginTransactionAsync(cancellationToken);
     ```
   - EF Core prohíbe explícitamente transacciones manuales iniciadas por el usuario cuando hay una estrategia de reintentos configurada, arrojando:
     `InvalidOperationException: The configured execution strategy 'MySqlRetryingExecutionStrategy' does not support user-initiated transactions. Use the execution strategy returned by 'DbContext.Database.CreateExecutionStrategy()' to execute all the operations in the transaction as a retriable unit.`
   - La transacción manual era además redundante: `_context.SaveChangesAsync(cancellationToken)` en EF Core ya envuelve de manera atómica todas las operaciones encoladas en el `ChangeTracker` (desactivación de tasas previas e inserción de la nueva tasa) dentro de una única transacción interna en MySQL.
2. **Enmascaramiento de Errores en Frontend**:
   - Los manejadores de error en `facturacion.component.ts` y `cierre-cuenta.component.ts` capturaban la respuesta HTTP fallida y asignaban una cadena estática genérica (`'Error al actualizar la tasa.'`), sin extraer el mensaje real devuelto por la API.

---

## 2. Solución Aplicada

### 2.1 Backend (`UpdateTasaCambioCommandHandler.cs`)
- Se eliminó la llamada manual a `BeginTransactionAsync`, `CommitAsync` y `RollbackAsync`.
- Se implementó la validación explícita de dominio para asegurar que el monto sea estrictamente positivo:
  ```csharp
  if (request.Monto <= 0)
  {
      throw new ArgumentException("El monto de la tasa de cambio debe ser mayor a cero.", nameof(request.Monto));
  }
  ```
- Se confió en la atomicidad inherente de `SaveChangesAsync(cancellationToken)`, completamente compatible con `MySqlRetryingExecutionStrategy`.
- Al persistir exitosamente, se notifica en tiempo real a los clientes vía SignalR:
  ```csharp
  await _notificationService.NotifyTasaUpdatedAsync(request.Monto, cancellationToken);
  ```

### 2.2 Frontend (`facturacion.component.ts` y `cierre-cuenta.component.ts`)
- Se implementó el patrón de **desenmascaramiento exhaustivo de errores HTTP**:
  ```typescript
  error: (err) => {
    let errorMsg = 'Error al actualizar la tasa.';
    if (err.error?.error) {
      errorMsg = err.error.error;
    } else if (err.error?.Error) {
      errorMsg = err.error.Error;
    } else if (err.error?.message) {
      errorMsg = err.error.message;
    } else if (err.error?.errors && typeof err.error.errors === 'object') {
      const errList = Object.values(err.error.errors).flat();
      errorMsg = errList.join(' | ');
    } else if (err.message) {
      errorMsg = err.message;
    }
    this.errorMessage.set(errorMsg);
  }
  ```

---

## 3. Pruebas y Validación (TDD)
- Se añadieron pruebas unitarias en `SistemaSatHospitalario.UnitTests/Application/UpdateTasaCambioCommandHandlerTests.cs`:
  - `Handle_Should_DeactivateExistingRates_And_AddNewRate_When_MontoIsValid`: Valida la desactivación de tasas previas, la adición de la nueva tasa, la persistencia atómica y el envío de notificación.
  - `Handle_Should_ThrowArgumentException_When_MontoIsZeroOrNegative`: Valida que valores `<= 0` sean rechazados sin tocar la base de datos.
  - `Handle_Should_WorkSuccessfully_When_NoPreviousRatesExist`: Valida la inserción exitosa cuando la tabla de tasas está vacía.
- Resultados: **5/5 pruebas superadas (100% de éxito)**.
