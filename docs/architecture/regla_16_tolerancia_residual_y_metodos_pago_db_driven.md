# Regla 16: Tolerancia Residual a Centavos (≤ 0.005 USD) y Arquitectura DB-Driven de Métodos de Pago

## 1. Resumen Ejecutivo
Se implementó de extremo a extremo la **Regla 16** del sistema Sat Hospitalario, garantizando que ante diferencias residuales por conversión o redondeo flotante de Bolívares (Bs.) a Dólares (USD) menores o iguales a **0.005 USD** (incluyendo casos extremos de 0.001 USD), la cuenta quede considerada automáticamente como **Cobrada/Saldada** sin saldo residual fantasmas ($0.00 USD de deuda). Asimismo, se erradicó todo filtro por cadenas de texto (`includes('bs')`, `includes('Movil')`) en favor de una arquitectura 100% **DB-Driven** basada en la relación relacional con la entidad `Moneda` (`GrupoMoneda`, `MonedaCodigo`, `MonedaSimbolo`, `EsBaseUsd`).

---

## 2. Decisiones Técnicas y Arquitectura

### 2.1 Backend (.NET 9 + C#)
1. **Entidad de Dominio `CuentaPorCobrar`**:
   - `SaldoPendienteBase`: Si `Estado == EstadoConstants.Cobrada` o `(MontoTotalBase - MontoPagadoBase) <= 0.005m`, retorna exactamente `0m`.
   - **Constructor**: Si `total > 0 && pagado >= (total - 0.005m)`, fija `MontoPagadoBase = total` y el estado en `Cobrada`.
   - `SincronizarMontos`: Si `nuevoTotal > 0 && nuevoMontoPagado >= (nuevoTotal - 0.005m)`, fija `MontoPagadoBase = nuevoTotal` y transiciona el State Pattern GoF a `CobradaARState`.
2. **Patrón State (`ICuentaPorCobrarState`)**:
   - `ActualizarMontoTotal` y `AplicarAbonoGeneral`: Garantizan que cuando el acumulado pagado alcanza `total - ToleranciaCentavosUSD`, se iguala el pagado al total y se transiciona a `CobradaARState`.
3. **Proyecciones de Consultas (`GetPendingARQueryHandler`)**:
   - Si `(montoTotalEfectivo - montoPagadoEfectivo) <= 0.005m`, proyecta `SaldoPendiente = 0m`.
4. **Catálogo de Métodos de Pago (`GetPaymentMethodsQuery`)**:
   - Proyección enriquecida con `MonedaCodigo`, `MonedaSimbolo`, `MonedaNombre` y `EsBaseUsd` desde la relación relacional con `Moneda` (1 = USD, 2 = VES).

### 2.2 Frontend (Angular 19+ & Signals)
1. **`BillingFacadeService`**:
   - `saldoPendienteUSD`: Señal computada que aplica la tolerancia $\le 0.005$ USD retornando 0.
   - `isMethodBs`: Determinado por atributos relacionales de la BD (`grupoMoneda === 2` o `monedaCodigo === 'VES'`), eliminando dependencias de substrings.
   - `getMethodSymbol`: Retorna dinámicamente `$` o `Bs.` según la moneda de la BD.
2. **`ReceivablesComponent` (Cuentas por Cobrar & Liquidación)**:
   - `remainingBalanceUSD`: Retorna 0 cuando la deuda restante es $\le 0.005$ USD (habilitando el botón "CONFIRMAR LIQUIDACIÓN" ante residuos de 0.001 USD).
   - `requiresChange`: Requiere vuelto únicamente si el excedente supera los $0.005 USD.
   - `onMethodChange`: Preselecciona y recalcula automáticamente el saldo restante sugerido en la moneda seleccionada al cambiar de método.
   - `isPaymentBs`: 100% DB-driven sin `includes('BS')`.
   - Columna **"Abonado ($)"** y renombre a **"Por Cobrar ($)"** para máxima claridad operativa.
3. **`PaymentModuleComponent` (Módulo de Facturación)**:
   - Eliminado `p.metodoPago.toLowerCase().includes('bs')`.
   - Renderizado dinámico del símbolo y feedback en vivo con el equivalente en USD cuando se abona en Bolívares.
4. **`CierreCuentaComponent`**:
   - `totalAPagarPaciente` y `restanteTrasNuevoPago`: Aplican tolerancia $\le 0.005$ USD.
   - `mantenerAbierta`: Ajustado de `> 0.01` a `> 0.005`, cerrando la cuenta inmediatamente si el remanente es de milésimas de dólar.
5. **`AuditingComponent`**:
   - Incorporación de columna **"Abonado ($)"** y renombre de **"Saldo"** a **"Por Cobrar ($)"** para estricta consistencia visual de UI.

---

## 3. Pruebas Unitarias y Aseguramiento de Calidad (TDD)
- **Backend (.NET 9 / xUnit)**:
  - `CuentaPorCobrarStateTests`: Pruebas de residuo de 0.001 USD, rehidratación en constructor y `SincronizarMontos`.
  - `SettleARCommandHandlerTests`: Prueba de liquidación con tolerancia residual de 0.001 USD.
  - `GetPaymentMethodsQueryHandlerTests`: Prueba de metadatos de moneda proyectados desde la base de datos.
  - **Resultado**: 300 / 300 Pruebas Unitarias Superadas (0 fallos).
- **Frontend (Angular / TypeScript)**:
  - `billing-facade.service.spec.ts`: Pruebas de `saldoPendienteUSD` con 0.001 USD e `isMethodBs`.
  - `receivables.component.spec.ts`: Pruebas de `remainingBalanceUSD` con 0.001 USD, `onMethodChange` y montos de abono.
  - `cierre-cuenta.component.spec.ts`: Pruebas de saldado automático ante residuos $\le 0.005$ USD.
  - `payment-module.component.spec.ts`: Pruebas de clasificación de moneda y conversión en vivo.
  - `auditing.component.spec.ts`: Pruebas de cálculo de `montoAbonado`.
- **Validación de la Terna**:
  1. `dotnet build -c Release`: 0 errores, 0 advertencias.
  2. `tsc --noEmit` y `tsc --project tsconfig.spec.json`: 0 errores de tipos en todo el árbol de TypeScript y pruebas.
  3. `npm run build`: Bundle de producción generado con éxito en 23.6 segundos.
