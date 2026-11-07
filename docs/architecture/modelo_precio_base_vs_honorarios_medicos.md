# Modelo de Precios Clínicos: Precio Base vs. Honorarios Médicos y Remediación de Invariantes

## 1. Resumen Ejecutivo (Executive Summary)
Este documento aclara la arquitectura del modelo de precios de servicios clínicos en el Sistema Sat Hospitalario. Se eliminó la validación errónea que impedía configurar un **Precio Base** inferior al **Honorario Base** en servicios de informe médico o estudios clínicos. En el flujo transaccional y de facturación del sistema, el **Precio Base** corresponde a la porción de la clínica (costos de equipos, instalaciones, insumos) y el **Honorario Base** a la porción del especialista médico. Ambos importes se **suman** al facturar al paciente (`Total = Precio Base + Honorario Médico`), por lo que un precio base menor al honorario es un escenario de negocio perfectamente válido y habitual.

## 2. Flujo Financiero y Liquidación

### 2.1. Desglose del Servicio
$$\text{Precio Total Facturado al Paciente} = \text{Precio Base (Clínica)} + \text{Honorario Base (Médico)}$$

- **Precio Base USD**: Representa la tarifa percibida por la clínica para cubrir el uso de infraestructura, reactivos, equipos de imagenología (como ecógrafos, tomógrafos, equipos de rayos X) y costos operativos.
- **Honorario Base USD**: Representa la retribución profesional del médico especialista (ej. radiólogo, ecografista, médico tratante).

### 2.2. Ejemplo Práctico
- **Servicio**: "ECOGRAFIA ABDOMINAL"
- **Precio Base Clínica**: \$20.00
- **Honorario Médico**: \$30.00
- **Total Cobrado al Paciente**: \$50.00 (\$20.00 asignados a la clínica + \$30.00 asignados a la cuenta por pagar / liquidación del médico).

## 3. Causa Raíz del Error y Remediación Aplicada

### 3.1. Causa Raíz
Una implementación anterior asumió erróneamente que el `HonorarioBase` se descontaba del `PrecioBase`, deduciendo falsamente que si `PrecioBase < HonorarioBase` la clínica incurriría en saldo negativo. En consecuencia, se había introducido:
1. Una regla en `ServicioClinico.ValidarInvariantes()` que lanzaba `InvalidOperationException` si `PrecioBase < HonorarioBase`.
2. Una validación en `EditServicioComponent` (`isPriceLessThanHonorarium`) que bloqueaba el formulario con un banner de error.

### 3.2. Remediación Implementada
1. **Entidad de Dominio (`ServicioClinico.cs`)**:
   - Se removió la restricción `PrecioBase < HonorarioBase`.
   - Se conservó la validación estricta de no negatividad (`PrecioBase >= 0` y `HonorarioBase >= 0`).
2. **Frontend (`edit-servicio.component.ts` & `edit-servicio.component.html`)**:
   - Se eliminó el cómputo `isPriceLessThanHonorarium` y el banner de advertencia visual.
   - Se eliminó el bloqueo en el método `save()`, permitiendo guardar libremente cualquier combinación de importes válidos.
3. **Pruebas Unitarias TDD**:
   - Se incorporó la suite `ServicioClinicoPricingTests.cs` en `SistemaSatHospitalario.UnitTests` validando:
     - Que servicios con `PrecioBase < HonorarioBase` se validen y persistan correctamente (34/34 tests aprobados).
     - Que valores negativos sean rechazados adecuadamente.
   - Se añadió prueba unitaria en `edit-servicio.component.spec.ts` validando el guardado exitoso en el frontend.

