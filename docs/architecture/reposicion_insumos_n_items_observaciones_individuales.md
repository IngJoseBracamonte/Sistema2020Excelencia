# Arquitectura de Reposición e Intercambio de Insumos: Procesamiento de N Ítems con Observaciones Individuales

## 1. Executive Summary
Este documento describe el diseño técnico, la normalización relacional (3FN) y la implementación de la operación de **Reposición e Intercambio de Insumos Multi-Sede** para soportar el despacho y transferencia por lotes de **N cantidad de insumos** en una única transacción atómica. Cada insumo en el lote cuenta con su propio registro de observación de auditoría individual y se encuentra correlacionado mediante un `GrupoOperacionId`, garantizando consistencia ACID sin desfase de stock.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Sup as Supervisor de Inventario
    participant UI as ReposicionInventarioComponent (Angular 19)
    participant Svc as InventoryService
    participant API as ReposicionController (WebAPI)
    participant Med as MediatR: ProcesarReposicionStockCommand
    participant DB as MySQL (SatHospitalarioDbContext)

    Sup->>UI: Selecciona Sede Origen, Destino y Motivo
    loop Para cada insumo (1..N)
        Sup->>UI: Busca insumo, define cantidad y observación individual
        UI->>UI: Agrega a itemsTransferencia() (Signal)
    end
    Sup->>UI: Clic en "Confirmar y Actualizar Stock (N insumos)"
    UI->>Svc: procesarReposicion(ProcesarReposicionRequest)
    Svc->>API: POST /api/Inventario/Reposicion
    API->>Med: Send(ProcesarReposicionStockCommand)
    Note over Med,DB: 1. Validación previa de stock para los N insumos en Origen
    alt Stock Insuficiente en algún insumo
        Med-->>API: InvalidOperationException (Transacción Abortada)
        API-->>UI: 400 Bad Request (Mensaje descriptivo)
        UI-->>Sup: Muestra alerta de error (Sin cambios en stock)
    else Stock Suficiente para todos los N insumos
        Note over Med,DB: 2. Generación de GrupoOperacionId
        Note over Med,DB: 3. Salida en Origen + Entrada en Destino
        Note over Med,DB: 4. Creación de N TransferenciaReposicionStock con notas individuales
        Med->>DB: SaveChangesAsync() (Commit Atómico)
        DB-->>Med: OK
        Med-->>API: true
        API-->>UI: 200 OK { success: true }
        UI->>UI: Limpia lista y recarga Historial
        UI-->>Sup: Notificación de éxito
    end
```

### Capas del Sistema:
1. **Frontend (Angular 19+)**:
   - Componente Standalone con `ChangeDetectionStrategy.OnPush`.
   - Manejo de estado reactivo mediante Signals (`itemsTransferencia`, `insumoSeleccionado`, `totalCantidad`).
   - Tabla interactiva con edición en línea de cantidades y observaciones individuales por ítem.
2. **Backend API (.NET 9 WebAPI)**:
   - `ReposicionController` decorado con autorización de roles (`AdminRoles`, `Supervisor`).
   - Extracción de identidad mediante `User.GetUserId()`.
3. **Application Layer (MediatR CQRS)**:
   - `ProcesarReposicionStockCommand` recibe `List<InsumoTransferenciaItemDto> Items`.
   - Soporte de compatibilidad hacia atrás para comandos con un solo insumo.
   - Validación integral atómica: si 1 insumo del lote no tiene stock, se aborta toda la operación.
4. **Domain & Infrastructure Layer (EF Core + MySQL)**:
   - Entidad `TransferenciaReposicionStock` normalizada en 3FN con propiedad `GrupoOperacionId` (`char(36)`).
   - Verificación y migración de esquema defensiva en `SystemDbInitializer`.

---

## 3. Core Technical Implementation

### Domain Entity: `TransferenciaReposicionStock`
```csharp
public class TransferenciaReposicionStock
{
    public Guid Id { get; private set; }
    public Guid InsumoId { get; private set; }
    public Guid SedeOrigenId { get; private set; }
    public Guid SedeDestinoId { get; private set; }
    public decimal Cantidad { get; private set; }
    public string Motivo { get; private set; }
    public string? Observaciones { get; private set; }
    public DateTime FechaTransferencia { get; private set; }
    public Guid? UsuarioIdentityId { get; private set; }
    public Guid? GrupoOperacionId { get; private set; }

    public TransferenciaReposicionStock(
        Guid insumoId,
        Guid sedeOrigenId,
        Guid sedeDestinoId,
        decimal cantidad,
        string motivo,
        string usuarioId,
        string? observaciones = null,
        Guid? grupoOperacionId = null)
    {
        // Validaciones invariantes y parseo seguro de UsuarioIdentityId
    }
}
```

### CQRS Handler: `ProcesarReposicionStockCommandHandler`
- Agrupa y valida cantidades totales solicitadas contra el stock disponible en la sede de origen.
- Aplica mutaciones de stock (`RegistrarSalida` y `RegistrarEntrada`) únicamente tras validar todo el lote.
- Persiste las N transferencias en `_context.SaveChangesAsync()` en una única transacción de base de datos.

### Angular Frontend Signals:
```typescript
itemsTransferencia = signal<ItemTransferenciaReposicion[]>([]);
insumoSeleccionado = signal<Insumo | null>(null);
cantidadActual = 1;
observacionActual = '';

totalItems = computed(() => this.itemsTransferencia().length);
totalCantidad = computed(() =>
  this.itemsTransferencia().reduce((acc, it) => acc + (Number(it.cantidad) || 0), 0)
);
```

---

## 4. Security & Reliability Analysis

1. **Atomicidad (ACID)**:
   - Si el supervisor añade 5 insumos a la lista y el 5to no cuenta con existencia suficiente en origen, la operación completa es rechazada sin alterar el stock de los primeros 4 insumos.
2. **Segregación de Funciones (SoD)**:
   - El endpoint requiere privilegios de Supervisor o Administrador.
   - El operador auditor queda vinculado de manera inmutable mediante `UsuarioIdentityId` (3FN) obtenido del JWT token.
3. **Trazabilidad por Lote**:
   - `GrupoOperacionId` permite consultar y auditar todos los insumos que formaron parte de la misma transferencia física o devolución.
4. **Compatibilidad Regresiva**:
   - Peticiones legadas con un solo insumo (`insumoId`, `cantidad`, `observaciones`) continúan funcionando sin requerir cambios de contrato para integraciones previas.

---

## 5. Senior Recommendations
1. **Exportación a PDF de Nota de Transferencia**:
   - Al contar con `GrupoOperacionId`, se puede generar un comprobante PDF consolidado de entrega/recepción con la firma del emisor y receptor para auditoría física de almacén.
2. **Alertas de Stock Mínimo**:
   - Si tras la reposición el stock de la sede origen cae por debajo del umbral mínimo, emitir una notificación proactiva en el panel del supervisor.
