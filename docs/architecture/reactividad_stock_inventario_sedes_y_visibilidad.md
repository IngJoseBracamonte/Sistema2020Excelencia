# Memoria de Arquitectura: Reactividad Integral de Stock por Sede y Filtro Dinámico de Existencias

**Fecha**: 26 de Septiembre de 2026  
**Sistema**: SistemaSatHospitalario v4.0.9 (.NET 9 + Clean Architecture + Angular 19 Signals)  
**Módulos Afectados**: 
- `Enfermería` (`Carga Rápida de Insumos`, `Stock Local`, `Pedidos Inter-Sede`)
- `Admisión` (`Cierre de Cuenta`, `Pabellón Quirúrgico`)
- `Inventario & Admin` (`Inventory Dashboard`, `Reposición Multi-Sede`, `Stock Multi-Sede`, `Pedidos Inter-Sede`)

---

## 1. Diagnóstico del Problema Operativo

### 1.1 Contexto en Pantalla (Carga de Insumos de Enfermería)
Al registrar insumos y medicamentos para un paciente hospitalizado o en emergencia:
1. El buscador de catálogo (`app-step-catalog-search`) consulta `/api/Catalog/unified`, el cual devuelve la lista global de servicios clínicos e insumos sin discriminar la sede actual ni indicar existencias (`StockActual = 0` o no expuesto).
2. Como resultado, una búsqueda de material quirúrgico o descartable (ej. "LÁPIZ ELECTROBISTURÍ") muestra múltiples registros genéricos tipificados como `- SERVICIO` con precios en $0.00 o diferenciales, sin que la enfermera/o sepa cuál de ellos existe físicamente en el depósito del Área de Emergencia.
3. Se permite seleccionar y enviar ítems con stock cero o agotados, generando alertas tardías en el backend y descuadre de inventario físico versus lógico.
4. Al cambiar la "Sede Seleccionada" (ej. de Emergencia a Hospitalización o Almacén Principal), los valores en pantalla permanecen estáticos y no reaccionan al stock de la nueva sede.

---

## 2. Mapa de Sitios del Sistema con Visualización y Modificación de Stock

| Sitio / Módulo | Componente Frontend | Origen Actual de Datos | Deficiencia Detectada | Estrategia Reactiva Requerida |
| :--- | :--- | :--- | :--- | :--- |
| **1. Carga Rápida Enfermería** | `enfermeria.component.ts` + `step-catalog-search` + `step-quantity` | `/api/Catalog/unified` | No expone stock por sede ni filtra ítems agotados en la sede seleccionada. | Signal reactivo de `stockSedeMap`, filtro toggle "Solo con Existencia", badges de stock y límite dinámico `max` en cantidad. |
| **2. Cierre de Cuenta / Facturación** | `cierre-cuenta.component.ts` + `step-catalog-search` | `/api/Catalog/unified` | Mismo componente de búsqueda: permite facturar insumos sin validar existencias en la sede del paciente. | Integración con el mismo `InventoryStateService` para validar existencias de la sede antes de agregar al carrito. |
| **3. Reposición Multi-Sede** | `reposicion-inventario.component.ts` | `/api/inventory/insumos` (sin sedeId) | Carga siempre el stock del Almacén Principal, ignorando la `sedeOrigenId` seleccionada en el formulario. | `effect()` reactivo que ante cambios en `sedeOrigenId` recargue el stock específico de dicha sede y filtre agotados. |
| **4. Solicitudes Inter-Sede** | `pedidos-inter-sede.component.ts` | `/api/inventory/insumos` | Muestra stock principal estático. Al confirmar recepción o aprobar, no se refresca el stock local. | Emisión de evento o invalidación reactiva tras despacho o confirmación de recepción. |
| **5. Dashboard de Inventario** | `inventory-dashboard.component.ts` | `/api/inventory/stock-por-sede` + `/insumos` | Llamadas anidadas y sin filtro rápido de "Solo con Existencia". | Unificación con `/api/inventory/insumos?sedeId=...` y Signal `computed` para filtrar agotados. |
| **6. Stock Multi-Sede & Kárdex** | `stock-multisede.component.ts` | `/api/inventory/stock-sede/{id}` | Correctamente segmentado por sede, pero desconectado de eventos de consumo en vivo. | Sincronización mediante bus de eventos / servicio de estado compartido. |
| **7. Pabellón Quirúrgico** | `pabellon-gestion.component.ts` | Kits y Órdenes de Cirugía | Requiere validar que los insumos del kit existan en Quirófano/Tránsito o Almacén Principal. | Validación reactiva de disponibilidad previa al inicio del acto quirúrgico. |

---

## 3. Arquitectura de la Solución

### 3.1 Backend (.NET 9 + MediatR)
1. **Enriquecimiento de `CatalogItemDto`**:
   - `StockActual`: Cantidad disponible en la sede solicitada (o consolidada).
   - `EsInventariable`: Flag booleano (`true` para insumos y medicamentos, `false` para consultas y RX).
   - `UnidadMedida`: Unidad normalizada (UND, VIAL, AMPOLLA, etc.).
2. **Parámetros en `GetUnifiedCatalogQuery` y `CatalogController`**:
   - `[FromQuery] Guid? sedeId`: Sede de la cual se desea conocer el stock.
   - `[FromQuery] bool? soloConStock`: Si es `true`, excluye automáticamente insumos cuyo `StockActual <= 0` en esa sede (conservando servicios clínicos).
3. **Optimización con EF Core**:
   - Proyección directa mediante `StocksPorSede.Where(s => s.SedeId == targetSedeId).Select(s => s.StockActual).FirstOrDefault()`.

### 3.2 Frontend (Angular 19 Signals + OnPush)
1. **`InventoryStateService` (Core Service)**:
   - Administra el estado reactivo del stock por sede mediante Signals.
   - Provee métodos reactivos: `getStockForSede(sedeId)`, `decrementLocalStock(insumoId, qty)`, `refreshSedeStock(sedeId)`.
2. **`StepCatalogSearchComponent`**:
   - Nuevo `@Input() selectedSedeId = signal<string | null>(null)`.
   - Nuevo `@Input() soloConStock = signal<boolean>(true)`.
   - Renderizado condicional con `@if` y `@for` (sintaxis moderna Angular).
   - Badges visuales con código de color:
     - 🟢 `Stock: 15 UND` (> 5)
     - 🟡 `Stock: 2 UND` (1 a 5)
     - 🔴 `Agotado en Sede` (0 o negativo)
3. **`StepQuantityComponent`**:
   - Muestra el stock disponible de la sede seleccionada.
   - Limita reactivamente el input numérico con `[max]="stockDisponible"` e impide avanzar si `cantidad > stockDisponible`.
4. **Reconciliación Inmediata en Carrito**:
   - Al agregar al carrito temporal de enfermería, el stock visible se descuenta inmediatamente en memoria para evitar que se agregue dos veces más de lo existente.
   - Al ejecutar `CargarServiciosMasivo`, tras el `HTTP 200`, se refresca el stock de la sede y las cuentas abiertas.

---

## 4. Garantía de Calidad y Terna de Verificación
1. `dotnet test`: Pruebas unitarias para `GetUnifiedCatalogQueryHandler` con filtro de sede y stock (138/138 superadas).
2. `tsc --noEmit`: Tipado estricto sin errores en componentes y archivos `.spec.ts` (0 errores).
3. `npm run build`: Empaquetado limpio de producción (0 errores, 0 warnings).

---

## 5. Estándares de Calidad SonarCloud / Clean Code Incorporados
1. **Espacio de Nombres `Number` de ECMAScript**:
   - Se reemplazaron todas las invocaciones globales no calificadas `parseFloat(...)` e `isNaN(...)` por sus equivalentes modernos estáticos: `Number.parseFloat(...)` y `Number.isNaN(...)`.
   - Previene coerción de tipos indeseada y cumple las reglas de fiabilidad SonarCloud S1444/S2004.
2. **Encadenamiento Opcional Estricto (Optional Chaining)**:
   - Se refactorizaron evaluaciones redundantes de presencia como `if (!service || !service.esInventariable)` por la forma concisa y declarativa `if (!service?.esInventariable)`.
3. **Aserciones Semánticas en Jasmine**:
   - En pruebas unitarias (`*.spec.ts`), se estandarizó el uso de `expect(coleccion).toHaveSize(N)` sobre `expect(coleccion.length).toBe(N)` para reportes de falla con diagnóstico directo del contenido del arreglo.
4. **Resolución de Sintaxis de Clases Tailwind en Templates Angular**:
   - Prohibido el uso de barras diagonales en bindings directos de clase `[class.bg-emerald-500/20]`, sustituyéndolo siempre por `[ngClass]="condicion ? 'bg-emerald-500/20 ...' : '...'"` para evitar conflictos con el analizador léxico de Angular.
