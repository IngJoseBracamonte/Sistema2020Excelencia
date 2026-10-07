# Arquitectura de Saldos Reactivos, Patrón State (GoF) y Prevención de Doble Cobro Concurrente

**Fecha:** 2026-10-07  
**Módulo:** Admisión / Facturación / Cuentas por Cobrar (`ReceivablesComponent`, `SettleARCommandHandler`, `CuentaPorCobrar`)  
**Versión:** 4.0.15  
**Impacto:** Crítico - Integridad Financiera y Concurrencia de Pagos  

---

## 1. Executive Summary
Esta implementación erradica el riesgo de sobrecobros y cobros duplicados que ocurren cuando múltiples cajeros o administradores interactúan simultáneamente sobre la misma cuenta hospitalaria. Mediante la adopción del Patrón State (GoF) en el núcleo de dominio, las transacciones financieras ahora aplican guardas invariantes estrictas que rechazan abonos que excedan el saldo pendiente o intenten liquidar cuentas ya cerradas. Paralelamente, la transmisión en tiempo real vía WebSockets (SignalR) sincroniza de forma reactiva los saldos y estados en todas las terminales activas, bloqueando los modales de cobro en milisegundos cuando una cuenta ha sido liquidada en otra ventanilla.

---

## 2. Architectural Blueprint

### 2.1 Diagrama de Secuencia Concurrente

```mermaid
sequenceDiagram
    autonumber
    actor C1 as Cajero 1 (Taquilla A)
    actor C2 as Administrador (Taquilla B)
    participant FE as Frontend (Angular Signals)
    participant API as WebAPI (MediatR)
    participant Dom as Dominio (Patrón State)
    participant DB as MySQL (ACID)
    participant Hub as SignalR (NotificationHub / DashboardHub)

    Note over C1,C2: Ambos tienen abierta la cuenta de Julio González ($522.00)
    C1->>API: POST /api/Receivables/Settle ($522.00)
    API->>Dom: ar.RegistrarAbono($522.00)
    Dom->>Dom: Valida: SaldoPendiente >= Abono (OK)
    Dom->>Dom: Transiciona a CobradaARState
    Dom->>DB: SaveChangesAsync() (Atómico: Recibo + Pagos + AR)
    API->>Hub: BroadcastARBalanceUpdateAsync (arId, Saldo=0, Estado=Cobrada)
    
    par Notificación Reactiva en Tiempo Real (< 50ms)
        Hub-->>FE: Evento 'ReceiveARUpdate'
        FE-->>C2: UI actualiza reactivamente: Saldo = $0.00 | Badge "Saldada"
        FE-->>C2: Si modal de cobro estaba abierto, se deshabilita botón y muestra alerta
    end

    opt Intento Concurrente Casi Simultáneo de C2
        C2->>API: POST /api/Receivables/Settle ($522.00)
        API->>Dom: ar.RegistrarAbono($522.00)
        Dom-->>API: InvalidOperationException: "La cuenta ya se encuentra saldada"
        API-->>C2: HTTP 400 con feedback contextual dentro del modal
    end
```

### 2.2 Diagrama de Clases del Patrón State (Dominio)

```mermaid
classDiagram
    class ICuentaPorCobrarState {
        <<interface>>
        +NombreEstado: string
        +RegistrarAbono(cuenta, montoUSD)
        +LiquidarTotal(cuenta)
        +Auditar(cuenta, usuarioId, alias)
        +Anular(cuenta, motivo, usuarioId)
        +ActualizarMontoTotal(cuenta, nuevoTotalUSD)
    }

    class BaseCuentaPorCobrarState {
        <<abstract>>
        #ToleranciaCentavosUSD = 0.005m
        #ValidarUsuarioAutenticado(usuarioId)
        +Auditar(cuenta, usuarioId, alias)
        +ActualizarMontoTotal(cuenta, nuevoTotalUSD)
    }

    class PendienteARState {
        +NombreEstado = "Pendiente"
        +RegistrarAbono(cuenta, montoUSD)
        +LiquidarTotal(cuenta)
        +Anular(cuenta, motivo, usuarioId)
    }

    class ParcialARState {
        +NombreEstado = "Parcial"
        +RegistrarAbono(cuenta, montoUSD)
        +LiquidarTotal(cuenta)
        +Anular(cuenta, motivo, usuarioId)
    }

    class CobradaARState {
        +NombreEstado = "Cobrada"
        +RegistrarAbono(cuenta, montoUSD)
        +LiquidarTotal(cuenta)
        +Anular(cuenta, motivo, usuarioId)
        +ActualizarMontoTotal(cuenta, nuevoTotalUSD)
    }

    class AnuladaARState {
        +NombreEstado = "Anulada"
        +RegistrarAbono(cuenta, montoUSD)
        +LiquidarTotal(cuenta)
        +Anular(cuenta, motivo, usuarioId)
        +ActualizarMontoTotal(cuenta, nuevoTotalUSD)
    }

    class CuentaPorCobrar {
        +Id: Guid
        +MontoTotalBase: decimal
        +MontoPagadoBase: decimal
        +SaldoPendienteBase: decimal
        +Estado: string
        +CurrentState: ICuentaPorCobrarState
        +RegistrarAbono(montoUSD)
        +MarcarComoCobrada()
        +SincronizarMontos(total, pagado)
    }

    ICuentaPorCobrarState <|.. BaseCuentaPorCobrarState
    BaseCuentaPorCobrarState <|-- PendienteARState
    BaseCuentaPorCobrarState <|-- ParcialARState
    BaseCuentaPorCobrarState <|-- CobradaARState
    BaseCuentaPorCobrarState <|-- AnuladaARState
    CuentaPorCobrar o-- ICuentaPorCobrarState
```

---

## 3. Core Technical Implementation

### 3.1 Dominio: Encapsulación Polimórfica y Tolerancia a Centavos
En `SistemaSatHospitalario.Core.Domain.State.ICuentaPorCobrarState.cs`:
- **`PendienteARState`:** Rechaza abonos $> (Saldo + 0.005m)$. Si el abono salda la cuenta ($\ge Total - 0.005m$), transiciona a `CobradaARState`. Si amortiza, transiciona a `ParcialARState`.
- **`ParcialARState`:** Protege el saldo remanente. Permite acumular pagos hasta alcanzar la liquidación total.
- **`CobradaARState`:** Estado terminal de cobro. Rechaza de forma categórica cualquier intento de abono posterior (`InvalidOperationException`), evitando que un segundo operador sobrecobre al paciente.

### 3.2 Backend: Transacción Atómica y Transmisión WebSockets
En `SettleARCommandHandler.cs`:
1. Verificación inicial de estado: si ya está `Cobrada`, rechaza la operación inmediatamente.
2. `ar.RegistrarAbono(totalAbonadoUSD)` ejecuta las invariantes del estado activo antes de persistir.
3. `await _context.SaveChangesAsync(cancellationToken)` garantiza atomicidad relacional (Recibo + DetallesPago + CuentaPorCobrar).
4. `_notificationService.BroadcastARBalanceUpdateAsync(...)` emite el evento `ReceiveARUpdate` a través de SignalR (`DashboardHub` y `NotificationHub`).

### 3.3 Frontend: Reactividad con Angular Signals y Prevención Visual
En `receivables.component.ts`:
- Suscripción reactiva mediante `effect()` sobre `signalrService.incomingARUpdates()`.
- Actualización inmediata en caliente de la lista de cuentas `receivables`.
- Detección contextual: Si la cuenta liquidada coincide con `selectedAR()` (modal de cobro abierto):
  - Actualiza el `saldoPendiente` a $0.00.
  - Despliega banner neón dentro del modal (Regla 16): *"¡Atención! Esta cuenta acaba de ser saldada en otra terminal por otro operador. Se ha bloqueado la liquidación para evitar cobro duplicado."*
  - Deshabilita el botón de confirmación en `receivables.component.html`.

---

## 4. Security & Reliability Analysis

1. **Defensa en Profundidad (Double-Check Pattern):**
   - **Capa 1 (Cliente):** El botón de cobro se bloquea y valida el saldo antes de enviar la petición.
   - **Capa 2 (Controlador / Handler):** El handler comprueba el estado actual en BD.
   - **Capa 3 (Dominio DDD):** La máquina de estados `CobradaARState` arroja excepción si el saldo ya fue cubierto.
   - **Capa 4 (Base de Datos):** Transacción relacional ACID de EF Core con aislamiento de conexión.
2. **Resiliencia ante Caídas de SignalR:**
   - Si la red WebSocket experimenta latencia o desconexión, la lógica de dominio en el servidor sigue siendo 100% infranqueable. La segunda petición recibirá HTTP 400 y el mensaje de error se desplegará dentro del modal del operador sin generar inconsistencias.

---

## 5. Senior Recommendations & Next Steps

1. **Idempotencia Distribuida (Fase Siguiente):**
   - Para conexiones móviles o micro-desconexiones, asociar un `Idempotency-Key` en el encabezado HTTP de liquidación aprovechando el contenedor Redis (`sat-redis:7-alpine`) para descartar reintentos accidentales de doble clic de red en menos de 2 segundos.
2. **Cierre de Cuentas Administrativas:**
   - La misma transmisión SignalR `ReceiveARUpdate` ya puede ser consumida por `CierreCuentaComponent` para mantener sincronizados los totales de hospitalización y camas.
