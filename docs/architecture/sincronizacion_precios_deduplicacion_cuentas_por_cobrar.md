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

### 2.5 Reactividad y Vinculación Bidireccional en Frontend
- **`cierre-cuenta.component.ts`:**
  - `subtotalServicios` corregido: evalúa `p * q` respetando `if (d.incluidoEnTarifaBase) return accSum;`.
- **`cierre-cuenta.component.html`:**
  - Se incorporó un widget reactivo de **Vinculación CxC** en el panel de información del paciente con los totales en tiempo real y un enlace directo a `/admision/receivables?search={cedula}`.
- **`receivables.component.html`:**
  - Se agregó navegación contextual directa hacia `/admision/cierre-cuenta/{tipo}?cedula={cedula}` en cada fila de cuenta por cobrar.

---

## 3. Matriz de Validación y Cobertura de Pruebas

1. **Pruebas Unitarias de Backend (.NET 9):**
   - `CuentaPorCobrarSyncAndDeduplicationTests.cs`:
     - `Handle_Should_Not_Create_Duplicate_AR_When_Closing_Account_Multiple_Times`
     - `Handle_Should_Sync_Account_Total_Dynamically_When_Services_Are_Added`
     - `GetPendingAR_Should_Deduplicate_Multiple_AR_Records_And_Calculate_Dynamic_Total`
   - `SystemDbInitializerTests.cs`:
     - `InitializeAsync_Should_Consolidate_Duplicate_CuentasPorCobrar`
   - **Resultado:** 221 pruebas ejecutadas exitosamente (0 errores, 0 omitidos).

2. **Terna de Verificación Obligatoria:**
   - `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`: **0 Errores, 0 Advertencias**.
   - `node node_modules/typescript/lib/tsc.js --noEmit`: **0 Errores de Tipos**.
   - `node node_modules/typescript/lib/tsc.js --project tsconfig.spec.json --noEmit`: **0 Errores en Tests**.
   - `npm run build`: **0 Errores de Compilación de Bundle**.
