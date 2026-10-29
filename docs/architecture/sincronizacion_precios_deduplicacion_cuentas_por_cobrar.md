# Arquitectura de Sincronización Reactiva de Precios y Deduplicación de Cuentas por Cobrar (CxC)

## 1. Contexto y Diagnóstico del Problema

### 1.1 Duplicación de Registros en Cuentas por Cobrar
Se identificaron dos causas raíces concurrentes:
1. **Creación Incondicional en Abonos Parciales:** En `CloseAccountCommandHandler` y `RegistrarReciboFacturaCommand`, ante cualquier pago parcial (`totalPagado < totalCuenta`), el sistema ejecutaba incondicionalmente `_context.CuentasPorCobrar.Add(new CuentaPorCobrar(...))`, originando una nueva fila en base de datos cada vez que se registraba un abono sobre la misma cuenta clínica.
2. **Producto Cartesiano en la Consulta:** En `GetPendingARQueryHandler`, la consulta base realizaba un `join` directo con `RecibosFactura` (`join rf in _context.RecibosFactura on c.Id equals rf.CuentaServicioId into rfJoin from rf in rfJoin.DefaultIfEmpty()`). Si la cuenta poseía múltiples recibos fiscales o de abono, cada fila de `CuentaPorCobrar` se multiplicaba por el número de recibos en la respuesta HTTP.

### 1.2 Desfase de Precios entre Cierre de Cuenta (Hospitalaria / Emergencia) y CxC
1. **Estancamiento del Saldo Base:** Cuando una cuenta de Hospitalización o Emergencia se abría inicialmente (ej. cargo de habitación de $450.00), se registraba una `CuentaPorCobrar` con dicho valor. Posteriormente, al cargar servicios clínicos adicionales en `cierre-cuenta` (consultas médicas, medicamentos, insumos) que elevaban el total a $522.00, la entidad `CuentaPorCobrar` no era notificada ni sincronizada, reteniendo el saldo obsoleto de $450.00.
2. **Duplicación de Honorarios en el Cálculo Local de Frontend:** En `cierre-cuenta.component.ts`, la señal reactiva computada `subtotalServicios` ejecutaba `accSum + ((p + h) * q)`. Debido a que el backend ya consolida el honorario en `d.precio`, esta fórmula sumaba el honorario una segunda vez y además omitía validar el flag de cortesía `d.incluidoEnTarifaBase`.

---

## 2. Solución Arquitectónica Implementada

### 2.1 Modelo de Dominio (`CuentaPorCobrar.cs`)
Se reforzó la entidad con métodos de negocio que respetan la tolerancia de redondeo flotante de centavos ($\le 0.005$ USD):
- `SincronizarMontos(decimal nuevoTotal, decimal nuevoMontoPagado)`: Recalcula `MontoTotalBase`, `MontoPagadoBase` y `SaldoPendienteBase`. Si el saldo residual es $\le 0.005$ USD, conmuta el estado automáticamente a `Cobrada`.
- `ActualizarMontoTotalAdministrativo(decimal nuevoTotal)`: Ajusta el monto total de la deuda manteniendo la integridad con el total dinámico de la cuenta clínica.

### 2.2 Sincronización Continua en Comandos de Aplicación (CQRS)
Se integró la sincronización automática de `CuentaPorCobrar` en todos los comandos de mutación de cuentas:
- **`CloseAccountCommandHandler` & `RegistrarReciboFacturaCommand`:** Calculan el total acumulado de pagos de todos los recibos no anulados de la cuenta (`SelectMany(r => r.DetallesPago).Sum(dp => dp.EquivalenteAbonadoBase)`). Si ya existe una `CuentaPorCobrar` para la cuenta, se actualizan sus montos mediante `SincronizarMontos`; solo se inserta una nueva si no existía previamente.
- **`CargarServicioACuentaCommand` & `CargarServiciosMasivoCommand`:** Tras persistir cada servicio, actualizan `arExistente.ActualizarMontoTotalAdministrativo(cuenta.CalcularTotal())`.
- **`SyncCarritoCommand`:** Al procesar un carrito de servicios, sincroniza la cuenta por cobrar activa existente.
- **`RemoveServicioDeCuentaCommand` & `ActualizarCortesiaDetalleCommand`:** Ajustan el monto en CxC al remover un ítem o activar/desactivar cortesía.
- **`RegistrarTrasladoAreaCommandHandler`:** Sincroniza la cuenta por cobrar al aplicar cargos por cambio de cama/área.

### 2.3 Proyección Dinámica y Eliminación de Duplicados en Consultas (`GetPendingARQueryHandler.cs`)
- Se desacopló la consulta de `CuentasPorCobrar` de la tabla de `RecibosFactura`, eliminando el producto cartesiano.
- Se agregó deduplicación defensiva en memoria por `CuentaServicioId`.
- El total facturado y el saldo pendiente se calculan dinámicamente sumando en vivo los conceptos activos (`conceptos.Sum(c => c.MontoBase)`) y los pagos efectivos de los recibos, garantizando que el monto proyectado en CxC sea 100% idéntico y complementario al mostrado en Hospitalaria y Emergencia.
- En `GetCuentasAdministrativasQuery.cs`, se sincronizó el total pagado con la suma real de `DetallesPago` en lugar de proyectar `TotalFacturadoUSD`.

### 2.4 Saneamiento y Consolidación de BD Histórica (`SystemDbInitializer.cs`)
Se implementó `ConsolidarCuentasPorCobrarDuplicadasAsync`:
- Detecta agrupaciones históricas de `CuentasPorCobrar` con el mismo `CuentaServicioId`.
- Mantiene el registro principal más reciente, sincroniza el acumulado máximo pagado y elimina las filas duplicadas redundantes sin pérdida de información contable.

### 2.5 Reactividad, Clasificación por Área y Sincronización Bidireccional en Tiempo Real
- **Auto-Hidratación de Cuentas Activas/Huérfanas (`SincronizarCuentasHuerfanasAsync`):**
  - Tanto `AbrirCuentaClinicaCommandHandler` como `CargarServicioACuentaCommand` y `GetPendingARQueryHandler` garantizan de forma idempotente (verificando `CuentaServicioId`) que toda `CuentaServicios` con saldo $> 0.005\text{ USD}$ posea su registro espejo en `CuentasPorCobrar` desde la apertura de la cuenta.
  - En `DeduplicarCuentas` de `GetPendingARQueryHandler`, se utiliza `g.Max(x => x.MontoPagadoBase)` en lugar de `Sum` para evitar inflación de pagos acumulados ante cabeceras duplicadas históricas.
- **Clasificación por Área y Trazabilidad de `AreaOrigen` por Cada Cobro:**
  - Cada `DetalleServicioCuenta` conserva su `AreaClinicaId` de origen. Aunque un paciente sea trasladado entre áreas (ej. de Emergencia a Hospitalización o UCI), tanto `GetPendingARQueryHandler` (`ConceptoFacturadoDto.AreaOrigen`) como `GetCuentasAdministrativasQueryHandler` (`CuentaAdministrativaDetailDto.AreaOrigen`) proyectan el nombre del área/sede donde se originó cada cobro individual.
  - En `ReceivablesComponent` (`Cuentas por Cobrar`), se incorporó filtrado reactivo por Área (`Todas las Áreas`, `Hospitalización`, `Emergencia`, etc.), fechas abiertas por defecto para no ocultar cuentas de meses previos y visualización de badges de `areaOrigen` por renglón facturado.
- **Lista Compartida de Pagos Procesados, Carrito Borrador y Sincronización SignalR (`ReceiveARUpdate`):**
  - Ambas pantallas administrativas (`Cierre de Cuenta` y `Cuentas por Cobrar`) conservan el patrón de **Carrito Borrador** antes de confirmar y comparten exactamente la misma lista de **Abonos Ya Procesados (`pagos`)** persistida en la base de datos.
  - Al registrar un abono desde cualquiera de las dos pantallas (`CloseAccountCommandHandler` o `SettleARCommandHandler`), se reconcilian los montos reales y se emite `BroadcastARBalanceUpdateAsync` vía SignalR (`incomingARUpdates`).
  - Ambas vistas escuchan reactivamente `incomingARUpdates`, actualizan el saldo pendiente al instante y muestran un **Aviso de Sobrepaso** (`> 0.005 USD`) si los montos en el carrito borrador superan el saldo restante tras un pago simultáneo en la otra estación.

---

## 3. Matriz de Validación y Cobertura de Pruebas

1. **Pruebas Unitarias de Backend (.NET 9):**
   - `CuentaPorCobrarSyncAndDeduplicationTests.cs`:
     - `Handle_Should_Not_Create_Duplicate_AR_When_Closing_Account_Multiple_Times`
     - `Handle_Should_Sync_Account_Total_Dynamically_When_Services_Are_Added`
     - `GetPendingAR_Should_Deduplicate_Multiple_AR_Records_And_Calculate_Dynamic_Total`
     - `GetPendingARQueryHandler_Should_AutoHydrate_OpenAccountFromCierreCuenta_When_No_CuentaPorCobrar_Exists`
     - `GetPendingARQueryHandler_Should_Include_Partial_Accounts_When_Filtering_By_Pendiente_And_Support_Saldada_And_Todos`
     - `GetPendingARQueryHandler_Should_Not_DoubleCount_MontoPagadoBase_When_Duplicate_AR_Headers_Exist`
     - `GetPendingARQueryHandler_Should_Project_AreaOrigen_Per_Concepto_Even_When_Patient_Changes_Area`
   - `SystemDbInitializerTests.cs`:
     - `InitializeAsync_Should_Consolidate_Duplicate_CuentasPorCobrar`

2. **Pruebas Unitarias de Frontend (Angular / Jasmine):**
   - `receivables.component.spec.ts`: Filtrado reactivo por Área, fechas vacías por defecto y alerta de sobrepaso ($> 0.005\text{ USD}$).
   - `cierre-cuenta.component.spec.ts`: Cálculo de `avisoSobrepasoPago()` con tolerancia de $0.005\text{ USD}$ y actualización reactiva de saldos ante eventos SignalR `incomingARUpdates`.

3. **Terna de Verificación Obligatoria:**
   - `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`: **0 Errores, 0 Advertencias**.
   - `node node_modules/typescript/lib/tsc.js --noEmit`: **0 Errores de Tipos**.
   - `node node_modules/typescript/lib/tsc.js --project tsconfig.spec.json --noEmit`: **0 Errores en Tests**.
   - `npm run build`: **0 Errores de Compilación de Bundle**.
