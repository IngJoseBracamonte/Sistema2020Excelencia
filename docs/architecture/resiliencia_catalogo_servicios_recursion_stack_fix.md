# Resiliencia en Carga de Catálogo Unificado y Prevención de Recursión de Stack (RangeError Fix)

## 1. Resumen Ejecutivo (Executive Summary)
Este documento detalla el diagnóstico y la solución arquitectónica al error en el módulo de facturación: **"Atención / Error: No se pudo cargar el catálogo de servicios"**. 

A pesar de que el backend .NET 9 WebAPI retornaba exitosamente el catálogo con código HTTP 200 OK (132 servicios nativos + 222 perfiles legacy), la proyección y mapeo de las entidades en Angular (`map(items => items.map(i => new CatalogItem(i)))`) provocaba un fallo de ejecución en JavaScript debido a una **recursión infinita (`RangeError: Maximum call stack size exceeded`)** entre el getter `BasePricedItem.isConsultation` y la función evaluadora `isConsultationItem`.

---

## 2. Causa Raíz (Root Cause Analysis)

### 2.1 Cadena de Invocación Circular
1. Al invocar `getUnifiedCatalog()`, el servicio `CatalogService` transforma el array JSON recibido mediante:
   ```typescript
   map(items => items.map(i => new CatalogItem(i)))
   ```
2. En el constructor de `BasePricedItem` (clase base de `CatalogItem`), al inicializar los honorarios médicos (línea 143), se evaluaba:
   ```typescript
   if (this.isConsultation) { ... }
   ```
3. La propiedad `isConsultation` está definida como un getter en la clase:
   ```typescript
   get isConsultation(): boolean {
     return isConsultationItem(this);
   }
   ```
4. Dentro de la función libre `isConsultationItem(item: any)`:
   ```typescript
   // ANTES (Causa de Recursión Infinita):
   if (typeof item.isConsultation === 'function') {
     return item.isConsultation();
   }
   ```
5. En JavaScript/TypeScript, al evaluar la expresión `typeof item.isConsultation`, el motor evalúa el acceso a la propiedad `item.isConsultation`, lo que **vuelve a invocar el getter del prototipo**, el cual llama a `isConsultationItem(this)`, disparando una recursión sin fin que desborda el stack (`RangeError`).
6. RxJS intercepta esta excepción de tiempo de ejecución no controlada y enruta el flujo al callback `error: () => this.errorMessage.set("No se pudo cargar el catálogo de servicios.")`, manifestándose como una alerta en pantalla.

---

## 3. Solución Arquitectónica Implementada

### 3.1 Desacoplamiento y Prevención de Llamadas Circulares
Se eliminó la evaluación reflexiva `typeof item.isConsultation` que disparaba el getter del prototipo. La función `isConsultationItem` ahora evalúa de manera segura:
1. Comprueba si el objeto cuenta con una propiedad booleana **propia** (`Object.prototype.hasOwnProperty.call(item, 'isConsultation')`), evitando activar getters del prototipo.
2. Aplica directamente las reglas de clasificación DB-Driven y 3FN:
   - `tipoServicioId === TipoServicioEnum.Medico || categoryId === 1`
   - Exclusión de insumos o ítems inventariables (`requiereInventario || tipoServicioId === Insumo`)
   - Detección de asignación médica o especialidad (`medicoId || especialidadId`)
   - Categorías canónicas descriptivas (`honorariumCategory === 'CONSULTA' || tipo === 'MEDICO'`)

```typescript
export function isConsultationItem(item: any): boolean {
  if (!item) return false;

  // 1. Si el objeto plano tiene un valor booleano propio asignado (sin disparar getters del prototipo)
  if (Object.prototype.hasOwnProperty.call(item, 'isConsultation') && typeof item.isConsultation === 'boolean') {
    return item.isConsultation;
  }

  // 2. Clasificación canónica por Enum o Categoría de Dominio (3FN / DB-Driven)
  const tipoServicioId = item.tipoServicioId ?? item.TipoServicioId;
  const categoryId = item.categoryId ?? item.CategoryId;

  if (tipoServicioId === TipoServicioEnum.Medico || categoryId === 1) {
    return true;
  }

  // 3. Exclusión explícita de inventario o insumos
  if (item.requiereInventario || tipoServicioId === TipoServicioEnum.Insumo) {
    return false;
  }

  // 4. Atributos de dominio médico directo (asignación médica o especialidad)
  if (item.medicoId || item.especialidadId) {
    return true;
  }

  // 5. Categoría descriptiva canónica exacta (compatibilidad legacy sin prefijos)
  const honorariumCategory = (item.honorariumCategory || '').toString().trim().toUpperCase();
  const tipo = (item.tipo || item.Tipo || item.tipoServicio || '').toString().trim().toUpperCase();

  return honorariumCategory === 'CONSULTA' || tipo === 'MEDICO' || tipo === 'CONSULTA';
}
```

### 3.2 Trazabilidad de Errores en Facturación
Se modificó `FacturacionComponent.refreshCatalog` para imprimir en consola `console.error('[Facturacion] Error al cargar catálogo de servicios:', err)` con el detalle íntegro del objeto de error.

---

## 4. Pruebas Unitarias Agregadas (TDD First)
En `src/app/core/models/priced-item.model.spec.ts`:
- Validación de que la instanciación de `CatalogItem` sin `honorarioUsd` no produce `RangeError`.
- Validación de que la deserialización masiva de catálogos mixtos (médicos, insumos y laboratorios) completa sin errores de stack.
