# Arquitectura de Servicios Clínicos: Flujo Tipo Consulta con Médico Opcional (Null-Tolerant)

## 1. Executive Summary
Se estandarizó el flujo modal de carga de servicios clínicos hospitalarios ("Cargar Servicio o Medicamento") en Enfermería y Cierre de Cuenta. Previamente, los servicios clínicos no inventariables se redirigían de forma inconsistente al panel de insumos (`app-step-quantity`) o exigían un médico obligatorio como si fuesen consultas. Ahora, los servicios clínicos adoptan la experiencia visual y operativa del panel de consulta (`StepDoctorSelectComponent`), permitiendo que la asignación del médico tratante sea estrictamente opcional (`medicoId: null`), con cálculo transparente de precio base y honorario médico, navegación reactiva y soporte de persistencia transaccional en .NET 9.

## 2. Architectural Blueprint

```mermaid
flowchart TD
    A[Búsqueda en Catálogo] --> B{classifyService}
    B -->|requiereMedico == true o 'CONSULTA'| C[Modo 'consulta']
    B -->|esInventariable o 'MEDICAMENTO'| D[Modo 'medicamento']
    B -->|'LABORATORIO' o 'RX'| E[Modo 'lab-rx']
    B -->|'SERVICIO' o 'PROCEDIMIENTO'| F[Modo 'servicio']

    C --> G[StepDoctorSelectComponent<br/>isDoctorRequired: true<br/>Total: 'Total Estimado de Consulta']
    F --> H[StepDoctorSelectComponent<br/>isDoctorRequired: false<br/>Total: 'Total Estimado de Servicio']
    D --> I[StepQuantityComponent<br/>Existencia en Sede, +/- Cantidad]
    E --> J[StepLabRxPriceComponent<br/>Precios y Sede]

    G --> K{Validación Paso 2}
    K -->|!selectedMedicoId| L[Botón Siguiente Deshabilitado]
    K -->|selectedMedicoId != null| M[Paso 3: Confirmación]

    H --> N{Validación Paso 2}
    N -->|selectedMedicoId == null| M
    N -->|selectedMedicoId != null| M

    M --> O[Confirmar y Agregar al Carro]
    O --> P[submitAllCartItems POST /api/Billing/CargarServiciosMasivo]
    P --> Q[Backend .NET 9 CargarServicioACuentaCommandHandler]
    Q --> R{Es Consulta?}
    R -->|No: FallbackLoadingStrategy| S[Asignar MedicoResponsable si no es null.<br/>No crea CitaMedica.<br/>Persiste detalle con basePrice + honorario]
```

## 3. Core Technical Implementation

### Frontend (Angular 19 Standalone + Signals)
1. **`StepDoctorSelectComponent`**:
   - Soporte para `@Input() isDoctorRequired = true;` y `@Input() totalLabel = 'Total Estimado de Consulta';`.
   - Renderizado dinámico de etiqueta: `{{ isDoctorRequired ? 'Médico Tratante (Obligatorio)' : 'Médico Tratante (Opcional)' }}`.
   - Atributos accesibles `id`, `<label for="...">` y `aria-label` en controles de selección y entradas monetarias.
2. **`ITEM_CLASSIFICATIONS` y `classifyService`**:
   - Inclusión de `ITEM_CLASSIFICATIONS.SERVICIO = 'Servicio'`.
   - Clasificación de servicios clínicos como `ITEM_CLASSIFICATIONS.SERVICIO` cuando no son inventariables ni consultas fijas.
   - `mapClassificationToMode` mapea `ITEM_CLASSIFICATIONS.SERVICIO` y `ITEM_CLASSIFICATIONS.PROCEDIMIENTO` a `stepperMode = 'servicio'`.
3. **Validación Reactiva de Selección y Navegación**:
   - `[disabled]="(activeStepperMode() === 'consulta' && !selectedMedicoId())"`: Permite avanzar al Paso 3 en modo `'servicio'` incluso cuando `selectedMedicoId()` es `null`.
   - `requiresMedico = classification === ITEM_CLASSIFICATIONS.CONSULTA`: La alerta y restricción de médico obligatorio se aplica únicamente a consultas.
   - Al agregar al carro: Si `selectedMedicoId()` es `null`, persiste `medicoId: null` y `medicoNombre: null` sin lanzar alertas al usuario.
4. **`DynamicStepperComponent`**:
   - Paso 2 muestra el label unificado `'Médico'` tanto para `'consulta'`, `'servicio'` como `'procedimiento'`.

### Backend (.NET 9 WebAPI & Core Application)
1. **`CargarServiciosMasivoCommand`**: Recibe `ServicioMasivoItemDto` con `MedicoId` nullable (`Guid?`).
2. **`CargarServicioACuentaCommandHandler`**:
   - Detecta si es consulta mediante `ResolveTipoServicioEfectivo`. Para `'Servicio'` o `'Procedimiento'`, `esConsulta` es `false`.
   - Si `request.MedicoId` tiene valor, autoasigna el honorario y el médico responsable mediante `AsignarMedicosYHonorariosAsync`.
   - Si `request.MedicoId` es `null`, el detalle se agrega a la cuenta sin requerir médico ni lanzar excepción de cita médica obligatoria.

## 4. Quality & Compliance
- **TDD First**: Pruebas unitarias completas implementadas en `step-doctor-select.component.spec.ts`, `dynamic-stepper.component.spec.ts`, `enfermeria.component.spec.ts` y `cierre-cuenta.component.spec.ts`.
- **Accesibilidad**: WCAG 2.1 AA cumplido con etiquetado explícito de controles.
- **Terna Obligatoria**:
  1. Compilación Release .NET: 0 errores, 0 warnings.
  2. Verificación TypeScript `tsc --noEmit`: 0 errores.
  3. Bundle Angular Producción: 0 errores de empaquetado.
