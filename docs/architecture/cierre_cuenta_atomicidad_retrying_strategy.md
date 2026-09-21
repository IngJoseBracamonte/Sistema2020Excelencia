# Arquitectura: Atomicidad en Cierre de Cuenta, Compatibilidad con MySqlRetryingExecutionStrategy y Persistencia de Metadatos CxC

## 1. Diagnóstico y Contexto
Al procesar el cierre de una cuenta médica o emitir un comprobante con saldo pendiente (Compromiso de Pago / CxC), el sistema arrojaba la excepción crítica:
> `Error crítico en el cierre de cuenta (V10.9): The configured execution strategy 'MySqlRetryingExecutionStrategy' does not support user-initiated transactions. Use the execution strategy returned by 'DbContext.Database.CreateExecutionStrategy()' to execute all the operations in the transaction as a retriable unit.`

### Causas Raíz:
1. **Transacciones Manuales vs. `MySqlRetryingExecutionStrategy`**:
   - Con `b.EnableRetryOnFailure(...)` activo en `MySqlDatabaseProvider.cs`, EF Core activa la estrategia de reintentos por fallos transitorios (`MySqlRetryingExecutionStrategy`).
   - Esta estrategia prohíbe llamadas directas a `_context.BeginTransactionAsync(cancellationToken)`.
   - En `CloseAccountCommandHandler.cs` (así como en `SettleARCommandHandler.cs` y `UpdateCuentaAdministrativaCommand.cs`), existían llamadas manuales redundantes a `BeginTransactionAsync`, `CommitAsync` y `RollbackAsync`.
2. **Atomicidad Inherente en EF Core**:
   - `_context.SaveChangesAsync()` en EF Core ya envuelve de manera nativa e interna todas las mutaciones pendientes en el `ChangeTracker` (cuentas, recibos, cuentas por cobrar, auditorías) dentro de una única transacción en MySQL.
   - Si alguna operación falla, EF Core revierte todos los cambios de forma automática, sin requerir transacciones manuales.
3. **Pérdida de Metadatos de Autorización y Médicos**:
   - `CloseAccountCommand` no recibía `QuienAutorizo`, `DoctorProcedimiento` ni `InformacionAdicional`.
   - Al generarse la entidad `CuentaPorCobrar`, estos campos permanecían `null`, provocando que cualquier reimpresión o consulta posterior de CxC no tuviera la información del médico tratante ni de la persona que autorizó el crédito/compromiso.

---

## 2. Remediación Aplicada

### 2.1 Backend (`CloseAccountCommandHandler.cs`, `CloseAccountCommand.cs`)
- **Propagación de Metadatos**:
  Se añadieron las propiedades en `CloseAccountCommand`:
  ```csharp
  public string? QuienAutorizo { get; set; }
  public string? DoctorProcedimiento { get; set; }
  public string? InformacionAdicional { get; set; }
  ```
  Al crear `CuentaPorCobrar`:
  ```csharp
  ar.ActualizarMetadataDocumentos(request.QuienAutorizo, request.DoctorProcedimiento, request.InformacionAdicional);
  ```
- **Remediación de Transacción**:
  Se eliminó `_context.BeginTransactionAsync()`, `transaction.CommitAsync()` y `transaction.RollbackAsync()`.
  Se confía en la persistencia atómica de `_context.SaveChangesAsync(cancellationToken)`, 100% compatible con `MySqlRetryingExecutionStrategy`.

### 2.2 Remediación Preventiva en otros Handlers
- En `SettleARCommandHandler.cs` y `UpdateCuentaAdministrativaCommand.cs` se eliminaron igualmente las transacciones manuales redundantes para evitar que se reproduzca el mismo error.

### 2.3 Frontend (`facturacion.service.ts`, `facturacion.component.ts`, `facturacion.component.html`)
- Se extendió `CloseAccountRequest` para incluir `quienAutorizo`, `doctorProcedimiento` e `informacionAdicional`.
- Se enlazaron los campos de `docMetadata()` en las llamadas a `closeAccount`.
- **UI/UX Opción A (Modal Contextual de Formalización de Compromiso de Pago)**:
  1. **Elevación en Paso 3**:
     - Se ubicó una tarjeta compacta y visible de `Información Médica y Autorización` directamente entre `app-patient-selector` y `app-payment-module`. Los campos `Doctor Realizó / Tratante` y `¿Quién Autorizó?` quedan inmediatamente visibles para el usuario sin scroll.
     - Se mantuvieron los datos de beneficiario de trabajador para convenios/seguros (PDVSA / otros).
     - Se eliminó del cuerpo de la página el bloque enterrado de plazos, garantes y garantías prendarias.
  2. **Modal Contextual (`showCompromisoModal`)**:
     - Al presionar el botón `[ 🛡️ COMPROMISO DE PAGO ]` en el carrito, se abre un modal flotante con estética dark glassmorphism.
     - **Resumen Financiero**: Muestra Total, Abonado y Saldo a Financiar (USD y Bs.).
     - **Términos de Financiamiento**: Chips de selección rápida de plazos (`7 Días`, `15 Días`, `30 Días`, `45 Días` o personalizado), cuotas y cálculo en tiempo real de la fecha de vencimiento.
     - **Médico y Autorización**: Prellenados desde el Paso 3 y editables antes de confirmar.
     - **Garante y Garantía Prendaria**: Secciones opcionales con switches/toggles que solo se expanden si se requieren, permitiendo agregar objetos valorados con totalizador en tiempo real.
     - **Acción Inmediata**: Al presionar `Confirmar y Emitir Compromiso`, se cierra la cuenta con sus metadatos en backend y se genera e imprime el PDF automáticamente.

---

## 3. Pruebas Unitarias (TDD)
- Archivo: `SistemaSatHospitalario.UnitTests/Application/CloseAccountCommandHandlerTests.cs`.
- Valida:
  1. Cierre exitoso y persistencia con `SaveChangesAsync`.
  2. Ausencia total de llamadas a `BeginTransactionAsync`.
  3. Persistencia fidedigna de `QuienAutorizo`, `DoctorProcedimiento` e `InformacionAdicional` en `CuentaPorCobrar`.

