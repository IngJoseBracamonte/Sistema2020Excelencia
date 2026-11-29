# Arquitectura de Anulación Reversible de Pagos Duplicados (Caja / CxC y Proveedores / CxP)

## 1. Executive Summary
Este documento define la arquitectura e invariantes de dominio implementados para la detección, anulación reversible (Soft Delete en 3FN) y restauración controlada de **cobros duplicados de pacientes (`DetallePago`)** y **abonos duplicados a proveedores (`PagoProveedor`)** desde el módulo administrativo unificado en **Configuración > Anulaciones** (`/settings?tab=anulaciones`). El diseño garantiza cero pérdida de trazabilidad histórica, exclusión automática de arqueos de caja, comprobantes PDF y reportes financieros mediante filtros globales de Entity Framework Core (`HasQueryFilter`), y reconciliación en tiempo real de los saldos pendientes en `CuentaPorCobrar` y `OrdenCompraInventario`. Adicionalmente, incorpora guardias `[Idempotent]` en los endpoints de registro de cobros y abonos para mitigar dobles envíos accidentales en taquilla.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    actor Admin as Administrador
    participant UI as Configuración > Anulaciones
    participant API as ReciboFactura / CuentasPorPagar API
    participant Handler as Anular / Restaurar CommandHandler
    participant DB as SatHospitalarioDbContext (MySQL)
    participant Hub as SignalR NotificationHub

    Note over Admin,DB: Flujo 1: Detección y Anulación Reversible de Pago Duplicado (Paciente)
    Admin->>UI: Filtra "Solo Duplicados" y pulsa "Borrar Pago" (Ingresa motivo)
    UI->>API: POST /api/ReciboFactura/Pagos/{id}/Anular
    API->>Handler: Send(AnularDetallePagoCommand)
    Handler->>DB: Carga DetallePago (.IgnoreQueryFilters), ReciboFactura y CajaDiaria
    Handler->>Handler: Valida EstadoFiscalId != EmitidaId (SENIAT)
    Handler->>DB: DetallePago.Anular(usuarioId, motivo)
    Handler->>DB: Recalcula MontoVueltoUSD y CuentaPorCobrar.SincronizarMontos()
    Handler->>DB: Registra traza en IUserAuditLogger (incluyendo marca [CAJA CERRADA] si aplica)
    DB-->>Handler: SaveChangesAsync()
    Handler->>Hub: BroadcastARBalanceUpdateAsync()
    API-->>UI: 200 OK (NuevoSaldoPendienteUSD, EstadoCuentaPorCobrar)

    Note over Admin,DB: Flujo 2: Anulación / Restauración de Abono a Proveedor (CxP)
    Admin->>UI: Selecciona "Abonos Proveedores" y pulsa "Borrar Abono"
    UI->>API: POST /api/CuentasPorPagar/pagos/{id}/anular
    API->>Handler: Send(AnularPagoProveedorCommand)
    Handler->>DB: PagoProveedor.Anular(usuarioId, motivo)
    Handler->>DB: OrdenCompraInventario.RecalcularEstadoSegunPagos() (Pagado -> PorPagar)
    Handler->>DB: LogActionAsync("ANULACION_PAGO_PROVEEDOR") + SaveChangesAsync()
    API-->>UI: 200 OK
```

### Descripción de Capas
- **Core.Domain (`DetallePago`, `ReciboFactura`, `PagoProveedor`, `OrdenCompraInventario`)**: Encapsula los campos de auditoría normalizados en 3FN (`Anulado`, `FechaAnulacion`, `UsuarioAnulacionId` como FK `Guid?` a `Identity`, `MotivoAnulacion`), sin duplicar nombres de usuario en texto plano.
- **Core.Application (CQRS MediatR)**:
  - `GetPagosPacientesQuery` y `GetHistorialPagosQuery`: Consultan pagos activos o anulados (`.IgnoreQueryFilters()`) e identifican heurísticamente `EsPosibleDuplicado` cuando coinciden cuenta/orden, fecha local (VET), monto redondeado y método/referencia bancaria.
  - `AnularDetallePagoCommand` / `RestaurarDetallePagoCommand`: Reconcilian el recibo, recalculan o crean `CuentaPorCobrar` respetando la tolerancia de redondeo $\le 0.005\text{ USD}$ (Regla 16), y notifican por SignalR.
  - `AnularPagoProveedorCommand` / `RestaurarPagoProveedorCommand`: Revierten o restauran abonos validando que una restauración nunca supere el `SaldoPendienteUSD` actual.
- **Infrastructure (`SatHospitalarioDbContext` & `SystemDbInitializer`)**: Configura `HasQueryFilter(p => !p.Anulado)` en `DetallesPago` y `PagosProveedores`, migración `20261129001804_AddAnulacionPagosDuplicados3FN` y DDL auto-curativo whitelisteado.
- **Frontend (`GestionAnulacionPagosComponent` & `ModalAnularPagoComponent`)**: Componentes standalone Angular 19+ con Signals, `ChangeDetectionStrategy.OnPush`, accesibilidad WCAG 2.1 AA y alertas contextuales internas en el modal.

## 3. Core Technical Implementation

### 3.1. Exclusión Transversal por `HasQueryFilter` y Dominio
Al aplicar `entity.HasQueryFilter(d => !d.Anulado)` en `SatHospitalarioDbContext` junto con el filtrado en memoria `_detallesPago.Where(p => !p.Anulado)` y `CajaCalculationHelper`:
- Los arqueos de `CajaDiaria`, reportes Excel, `GetExpedienteFacturacionQuery`, `GetCorteCuentaPdfQuery` y `GetReciboPdfQuery` excluyen automáticamente cualquier pago anulado.
- Si todos los `DetallePago` de un `ReciboFactura` en borrador quedan anulados, el recibo transiciona a `EstadoFiscalConstants.AnuladaId` para evitar comprobantes vacíos en `$0.00`, reactivándose con `RestaurarBorrador()` si un pago se restaura desde la papelera.

### 3.2. Reconciliación Contable ante Sobrepagos vs. Deuda Descubierta
1. **Caso Pago Duplicado Real (Sobrepago):** Si una cuenta de `$100.00` tenía dos cobros de `$100.00`, al anular el duplicado `totalPagadoCuentaRestante` queda en `$100.00`, `MontoVueltoUSD` baja a `$0.00` y `CuentaPorCobrar` permanece en estado `Cobrada`.
2. **Caso Reapertura de Saldo:** Si al anular el pago `totalPagadoCuentaRestante < totalCuentaUSD - 0.005m`, `CuentaPorCobrar.SincronizarMontos(...)` transiciona automáticamente a `Parcial` o `Pendiente` (o instancia la `CuentaPorCobrar` si la cuenta se había cerrado originalmente de contado).

## 4. Security & Reliability Analysis
- **RBAC Administrativo Alineado:** Los endpoints de consulta administrativa, bitácora de logs, anulación y restauración de pagos exigen `[Authorize(Roles = AuthorizationConstants.AdminAndSupervisorRoles)]` (`Admin`, `Administrador`, `Supervisor`), alineado con `RoleGroups.Administrative` del Frontend.
- **Protección Fiscal SENIAT Estricta (`EsFacturaFiscalSeniat`):** `AnularDetallePagoCommandHandler` y `GetPagosPacientesQueryHandler` bloquean únicamente cuando el recibo posee simultáneamente `EstadoFiscalId == EmitidaId` **y** un `NroControlFiscal` no vacío emitido ante el SENIAT, evitando falsos bloqueos sobre comprobantes administrativos cerrados sin máquina fiscal.
- **Ajustes y Recálculo Automático en Cajas Cerradas:** Cuando un cobro pertenece a una `CajaDiaria` ya cerrada o consolidada (`!EstaAbierta`), tanto la anulación como la restauración ejecutan `CajaCalculationHelper.SincronizarDeclaracionesCajaCerradaAsync(...)`, recalculando los montos esperados y diferencias de arqueo en `CajaDeclaracionesMetodos` y reflejándolos en `GetCajaSummariesQuery` y `ConsolidarCajasCommand`.
- **Trazabilidad Dual e Inmutable (`AuditLogs` + `IUserAuditLogger`):** `AnulacionAuditLogHelper` persiste cada evento (`ANULACION_PAGO_PACIENTE`, `RESTAURACION_PAGO_PACIENTE`, `ANULACION_PAGO_PROVEEDOR`, `RESTAURACION_PAGO_PROVEEDOR`, `ANULACION_ORDEN_COMPRA`, `RESTAURACION_ORDEN_COMPRA`) en la tabla `AuditLogs` de la base de datos (consultable en vivo desde la pestaña **Logs de Anulación** vía `GET /api/ReciboFactura/LogsAnulaciones`) además del archivo local de auditoría, incluyendo la bandera `[CAJA CERRADA - AJUSTE POST-CIERRE]` cuando aplica.
- **Prevención Proactiva (`[Idempotent]`):** Se decoraron `POST api/ReciboFactura/RegistrarPagoMultidivisa`, `POST api/Receivables/Settle` y `POST api/CuentasPorPagar/registrar-pago` con `[Idempotent]` para evitar duplicados por doble clic de red.

## 5. Senior Recommendations
- Para auditorías contables mensuales, consultar directamente la pestaña **Configuración > Anulaciones > Logs de Anulación** filtrando por `POST-CIERRE` para conciliar ajustes posteriores al cierre de caja.
