# Memoria de Arquitectura: Maestro de Servicios, Consejero de Armado de Kits y Reactividad de Stock por Sede en Enfermería

**Fecha:** 14 de Octubre de 2026  
**Sistema:** SistemaSatHospitalario v4.0.14 (.NET 9 + Angular 19 Signals + Clean Architecture)  
**Módulos Afectados:** 
- `Maestro de Servicios (Admin Catalog)` (`edit-medicamento`, `base-catalog-edit`, `catalog-bom.handler`)
- `Inventario & Kárdex` (`Insumos`, `StocksPorSede`, `MovimientosInsumo`, `InventoryService`)
- `Enfermería` (`Carga Rápida de Insumos/Medicamentos`, `StepQuantity`, `StepCatalogSearch`)
- `Catálogo Unificado / Billing` (`GetUnifiedCatalogQueryHandler.cs`, `CatalogController.cs`)

---

## 1. Contexto y Diagnóstico del Negocio

### 1.1 Maestro de Servicios vs. Inventario (Desconexión de Entidades)
- Al crear o configurar un Medicamento o Kit en el Maestro de Servicios (`/catalog` -> `edit-medicamento.component.ts`), el sistema persistía únicamente en `ServiciosClinicos` y `ServiciosInsumoRecetas`.
- **Falta de Trazabilidad en Inventario:** No se creaba la entidad espejo en la tabla `Insumos`, omitiendo el registro de existencias en `StockSede`. Como consecuencia, los medicamentos/kits creados en el catálogo maestro no figuraban en el inventario ni en el control de stock por sedes ni en el Kárdex.

### 1.2 El Dilema del Armado de Kits (Capacidad Máxima vs. Asignación Manual)
- Un Kit (ej. "Kit Raquídeo") está compuesto por múltiples insumos en su receta BOM (ej. 2 guantes estériles, 1 aguja raquídea, 1 frasco de alcohol).
- **No forzar configuración automática:** El personal médico y de farmacia **no siempre destina todo el stock de insumos sueltos a armar kits**, ya que se requiere retener insumos independientes para la atención general de emergencias.
- **Necesidad del Consejero Reactivo (Bottleneck Advisor):**
  - El sistema debe calcular reactivamente la **Capacidad Máxima Armable** en la sede seleccionada en base al insumo cuello de botella:  
    $$\text{MaxKitsArmables} = \min_{i \in \text{BOM}} \left( \lfloor \frac{\text{StockDisponible}_i}{\text{CantidadRequerida}_i} \rfloor \right)$$
  - Identificar visualmente el insumo limitante (ej. *"Limitado por: Aguja raquídea - 5 disponibles (req: 1/kit)"*).
  - Permitir al operador **asignar manualmente** la cantidad de kits que desea armar (ej. armar 3 de los 5 posibles, o 0 si solo se define la receta).
  - Al confirmar, descontar atómicamente de esa sede los insumos proporcionales consumidos (movimientos de Kárdex tipo `Consumo`) y dar de alta la cantidad de kits armados en `StockSede` (movimiento tipo `Ingreso`).

### 1.3 Reactividad de Stock por Sede en Enfermería
- Al ingresar medicamentos a la cuenta de un paciente hospitalizado o en emergencia, las existencias visibles y los límites de validación deben reflejar estrictamente el stock de la **sede seleccionada**:
  - Si el kit está armado en esa sede, toma su stock físico directo.
  - Al seleccionar o cambiar de paciente (`selectAccount`), se recarga el catálogo con `loadCatalogForSede(sedeId)`.
  - Si en el Paso 2 (`StepQuantityComponent`) se conmuta la sede, el servicio seleccionado se re-sincroniza en tiempo real para actualizar `selectedServiceStockDisponible()`.

---

## 2. Decisiones de Arquitectura y Principios SOLID

1. **Single Responsibility (SRP) & Sincronización Atómica:**
   - `CreateCatalogItemCommandHandler` & `UpdateCatalogItemCommandHandler`: Responsables de la transacción atómica que guarda el servicio clínico, sincroniza el ítem en `Insumos`, y si se solicitó armado de kits (`KitsAArmar > 0`), ejecuta la deducción de componentes y el incremento de kits armados en `StockSede`.
   - `CatalogBOMHandler` (Frontend): Administra las líneas BOM y expone señales calculadas (`computed`) para `maxKitsArmables` y `insumoCuelloDeBotella`.
2. **Open/Closed Principle (OCP) & Inversión de Dependencias (DIP):**
   - El consejero de armado de kits opera sobre cualquier servicio con receta BOM (medicamentos, cirugías, procedimientos o paquetes hospitalarios).
   - El frontend consume `MultiSedeService` e `InventoryService`, garantizando tipado relacional estricto con GUIDs y cero listas hardcodeadas (Regla 12 de `AGENTS.md`).
3. **Tercera Forma Normal (3FN):**
   - Los movimientos de Kárdex (`MovimientosInsumo`) y las existencias (`StockSede`) se enlazan mediante FK a `Insumos(Id)` y `Sedes(Id)`. Cero duplicación de nombres de sede o textos libres en transacciones.

---

## 3. Diagrama de Flujo del Asesor y Armado de Kits

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Farmacéutico
    participant UI as EditMedicamentoComponent (Angular)
    participant BOM as CatalogBOMHandler
    participant API as CatalogController (.NET 9)
    participant Handler as Create/UpdateCatalogItemCommandHandler
    participant DB as MySQL (SatHospitalario)

    Admin->>UI: Selecciona Sede (ej: Emergencia) y añade Insumos al BOM
    UI->>BOM: Actualiza líneas BOM y consulta stock en sede
    BOM-->>UI: Computed: MaxKitsArmables = 5 (Limitante: Aguja raquídea)
    UI-->>Admin: Muestra Consejo: "Hasta 5 kits armables. ¿Cuántos desea armar?"
    Admin->>UI: Ingresa Cantidad a Armar = 3 y presiona Guardar
    UI->>API: POST /api/Catalog (Payload: BOM + KitsAArmar=3 + SedeId)
    API->>Handler: CreateCatalogItemCommand
    Handler->>DB: Guarda/Actualiza ServicioClinico y Receta BOM
    Handler->>DB: Asegura Insumo del Kit en tabla Insumos
    Handler->>DB: Descuenta 6 Guantes, 3 Agujas, 3 Alcoholes en StockSede (Consumo)
    Handler->>DB: Incrementa +3 Kits Raquídeos en StockSede (Ingreso)
    Handler-->>API: 200 OK (Guid Id)
    API-->>UI: Éxito y feedback contextual en modal
```

---

## 4. Matriz de Cambios Técnicos

| Capa | Archivo | Modificación |
| :--- | :--- | :--- |
| **Backend Domain & Commands** | `CreateCatalogItemCommand.cs` & `UpdateCatalogItemCommand.cs` | Añadir `SedeId`, `StockInicial`, `KitsAArmar` al comando y procesar deducción de componentes y alta de kit armado en `StockSede`. |
| **Backend Queries** | `GetUnifiedCatalogQueryHandler.cs` | Proyectar `StockActual` y `EsInventariable = true` para medicamentos y kits en base al stock físico en la sede solicitada (`request.SedeId`). |
| **Frontend Handler** | `catalog-bom.handler.ts` | Señales reactivas computadas: `maxKitsArmables`, `insumoLimitanteNombre`, `insumoLimitanteStock`. |
| **Frontend Base Edit** | `base-catalog-edit.component.ts` | Integración de `selectedSedeId`, `kitsAArmar`, recarga de stock de insumos por sede vía `InventoryService.getInsumos(false, undefined, sedeId)`. |
| **Frontend UI Modal** | `edit-medicamento.component.html` | Selector de Sede, Tarjeta de Consejo de Armado de Kits y campo de asignación manual con previsualización de impacto. |
| **Frontend Enfermería** | `enfermeria.component.ts` & `step-quantity.component.ts` | Ejecución de `loadCatalogForSede` al seleccionar paciente y re-sincronización reactiva del ítem en `selectedServiceStockDisponible()`. |
