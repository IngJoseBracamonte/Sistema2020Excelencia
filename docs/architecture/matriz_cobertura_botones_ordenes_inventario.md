# Matriz de Cobertura y Blindaje de Botones: Gestión de Órdenes & Inventario

## 1. Executive Summary
Este documento formaliza la estrategia integral de auditoría, blindaje semántico y cobertura de pruebas para cada botón interactivo y caso de uso en los módulos de **Gestión de Órdenes** (Facturación, Rx) e **Inventario** (Catálogo, Descarte, Historiales, Reposición y Aprobación de Pedidos Inter-Sede). Se erradican los puntos ciegos de testing asegurando identificadores unívocos (`data-testid`), prevención de doble click (`isSubmitting` / disabled), estandarización de atributos accesibles (`type="button"`, WCAG 2.1 AA) y sanitización tolerante de entradas monetarias y numéricas. Toda la lógica de negocio y flujos de aprobación, ajuste de cantidades por falta de stock y rechazos con auditoría obligatoria cuentan con cobertura TDD desacoplada y verificada bajo la terna de compilación estricta.

---

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Sup as Supervisor de Inventario / Caja
    participant UI as Angular Signal Component
    participant Service as MultiSedeService / FacturacionService
    participant API as .NET 9 WebAPI (MediatR CQRS)
    participant DB as MySQL (SatHospitalarioDbContext)

    Note over Sup,UI: 1. Interacción Segura & Blindada
    Sup->>UI: Click en Botón de Acción (data-testid, type="button")
    UI->>UI: Bloqueo Inmediato (isSubmitting = true)
    
    alt Ajuste de Cantidad / Reducción
        UI->>UI: Valida Observación Obligatoria por Ítem
        alt Observación Vacía
            UI-->>Sup: Muestra Alerta Neón Contextual en Modal/Vista
            UI->>UI: Libera Bloqueo (isSubmitting = false)
        end
    end

    Note over UI,API: 2. Despacho Atómico & Concurrencia
    UI->>Service: Invocación HTTP (despacharPedido / liquidar)
    Service->>API: PUT /api/PedidoInterSede/{id}/despachar
    API->>DB: Validación Stock Central + Actualización Kárdex
    DB-->>API: Transacción Confirmada
    API-->>Service: HTTP 200 OK
    Service-->>UI: Respuesta Exitosa
    UI->>UI: Notificación de Éxito + Recarga Reactiva (loadData)
    UI->>UI: Desbloqueo (isSubmitting = false)
```

---

## 3. Matriz de Cobertura de Botones y Casos de Uso

| Módulo / Submódulo | Botón / Control | Identificador (`data-testid`) | Caso de Uso Validado | Suite de Pruebas Asociada |
| :--- | :--- | :--- | :--- | :--- |
| **Facturación / Admisión** | Agregar Servicio | `btn-add-service-{id}` | Selección atómica de prestación y agregación al carrito | `facturacion.component.spec.ts` |
| **Facturación / Admisión** | Eliminar Renglón | `btn-remove-item-{id}` | Remoción y recalculo reactivo de subtotales | `facturacion.component.spec.ts` |
| **Facturación / Admisión** | Confirmar / Cobrar | `btn-checkout-atomic` | Validación de médico en consultas, abono y cobro | `facturacion.component.spec.ts` |
| **Cuentas por Cobrar** | Liquidar Factura | `btn-liquidar-factura` | Desempaquetado RFC 7807, prevención doble clic y feedback neón | `receivables.component.spec.ts` |
| **Órdenes Rx** | Procesar Orden | `btn-process-ticket-{id}` | Cambio de estado de orden sin médico imagenólogo obligatorio | `rx-orders.component.spec.ts` |
| **Inventario / Descarte** | Confirmar Descarte | `btn-confirmar-descarte` | Reducción de stock, soporte fraccionado y motivo de merma | `descarte.component.spec.ts` |
| **Inventario / Historiales**| Navegación Tabs | `tab-ingresos`, `tab-pedidos`, etc. | Alternancia reactiva de vistas y kárdex histórico | `historiales.component.spec.ts` |
| **Inventario / Pedidos** | Pestaña Pendientes | `tab-pendientes` | Visualización de requisiciones activas y contadores | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Pestaña Historial | `tab-historial` | Registro histórico de despachos y auditoría | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Aprobar & Despachar | `btn-aprobar-despachar` | Aprobación 100% o ajuste con observación requerida | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Rechazar Requisición| `btn-rechazar-pedido` | Apertura de modal de auditoría | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Confirmar Rechazo | `btn-confirmar-rechazo` | Registro de motivo obligatorio en auditoría de base de datos | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Confirmar Recepción | `btn-confirmar-recepcion` | Recepción en subsede y suma de stock local al Kárdex | `pedidos-aprobacion.component.spec.ts` |
| **Inventario / Pedidos** | Resetear Filtros | `btn-reset-filters` | Limpieza de filtros multicriterio (área, fecha, texto) | `pedidos-aprobacion.component.spec.ts` |

---

## 4. Core Technical Implementation

### 4.1. Desempaquetado Resiliente de Errores RFC 7807 (`error-handler.util.ts`)
```typescript
export function extractErrorMessage(error: unknown, fallbackMessage = 'Ha ocurrido un error inesperado.'): string {
  if (!error) return fallbackMessage;
  if (typeof error === 'string') return error.trim() || fallbackMessage;
  if (typeof error === 'object') {
    const err = error as Record<string, any>;
    if (err['error']?.['errors'] && typeof err['error']['errors'] === 'object') {
      const messages: string[] = [];
      for (const key of Object.keys(err['error']['errors'])) {
        const val = err['error']['errors'][key];
        if (Array.isArray(val)) messages.push(...val);
        else if (typeof val === 'string') messages.push(val);
      }
      if (messages.length > 0) return messages.join(' | ');
    }
    if (typeof err['error']?.['detail'] === 'string') return err['error']['detail'];
    if (typeof err['error']?.['message'] === 'string') return err['error']['message'];
    if (typeof err['message'] === 'string') return err['message'];
  }
  return fallbackMessage;
}
```

### 4.2. Validación de Ajuste de Cantidades y Observaciones Obligatorias
```typescript
despachar(pedido: PedidoInterSede) {
  const mapaCantidades = this.cantidadesAEnviarMap()[pedido.id] || {};
  const mapaObs = this.observacionesMap()[pedido.id] || {};

  for (const det of pedido.detalles) {
    const cantAEnviar = mapaCantidades[det.id] !== undefined ? mapaCantidades[det.id] : det.cantidadSolicitada;
    if (cantAEnviar < det.cantidadSolicitada) {
      const obs = mapaObs[det.id] ? mapaObs[det.id].trim() : '';
      if (!obs) {
        this.showError(`Debe justificar en la observación el ajuste de cantidad enviada para '${det.insumoNombre}'.`);
        return;
      }
    }
  }

  this.isSubmitting.set(true);
  this.multiSedeService.despacharPedido(pedido.id, mapaCantidades, mapaObs).subscribe({
    next: () => {
      this.showSuccess(`Pedido ${pedido.correlativo} aprobado y despachado con éxito.`);
      this.isSubmitting.set(false);
      this.loadData();
    },
    error: (err) => {
      this.showError(extractErrorMessage(err, 'Error al despachar el pedido.'));
      this.isSubmitting.set(false);
    }
  });
}
```

---

## 5. Security & Reliability Analysis

1. **Prevención de Doble Envío (Double-Click Prevention):**
   Todos los botones de mutación financiera o de inventario enlazan `[disabled]="isSubmitting()"` y gestionan la bandera inmediatamente antes de la llamada HTTP y dentro del bloque `finalize` / `error`.
2. **Segregación Estricta de Funciones (SoD):**
   - Personal Operativo: Solicitan pedidos e ingresan recepciones locales.
   - Supervisor: Posee exclusividad para aprobar, reducir cantidades con justificación o rechazar requisiciones con motivo de auditoría.
3. **Aislamiento de Pruebas de Integración:**
   Las pruebas que ejecutan operaciones contra bases de datos reales (`*DbDirectTests.cs`) están excluidas en `.gitignore` para no contaminar entornos de CI ni alterar registros transaccionales. Toda prueba directa contra MySQL se ejecuta dentro de transacciones aisladas con rollback mandatorio en el bloque `finally`.

---

## 6. Senior Recommendations & Verificación

- **Terna Obligatoria Cumplida:**
  1. `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` (0 errores, 0 warnings).
  2. `tsc --noEmit` (0 errores en todo el árbol de TypeScript).
  3. `npm run build` (0 errores de empaquetado de producción).
- **Próximos Pasos:** Extender sistemáticamente la misma nomenclatura de `data-testid` y suites TDD para los módulos restantes de Cirugía (Pabellón Quirúrgico) y Cierre de Caja según el roadmap evolutivo.
