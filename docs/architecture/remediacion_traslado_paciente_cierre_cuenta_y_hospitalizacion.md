# Remediación Arquitectónica: Integración de Traslado Inteligente en Monitoreo de Hospitalización y Cierre de Cuenta

## 1. Contexto y Diagnóstico del Problema

En las pantallas operativas de monitoreo clínico y facturación (`/cierre-cuenta/Hospitalizacion` y `/cierre-cuenta/Emergencia`), al seleccionar un paciente internado, la tarjeta de detalle del paciente (columna izquierda) mostraba de forma predeterminada:
1. Una insignia estática que asumía `"Alta Médica Aprobada"`, inclusive para pacientes activos internados en camas de piso o boxes de emergencia.
2. Controles de egreso clínico (`Fecha de Egreso`, `Hora de Egreso` y `Días de Estancia`), obligando al usuario a operar bajo el flujo de cierre definitivo.
3. Ausencia de visibilidad sobre la **Ubicación / Área actual** y la **Cama Asignada** en la tarjeta informativa.
4. Falta de acceso al flujo de **Traslado Inteligente** (Cambio de Cama en la misma área o Traslado Inter-Área a UCI, Quirófano o Piso), forzando al personal de enfermería y administración a alternar de módulo para ejecutar movimientos de camas.

## 2. Decisión de Diseño y Solución Implementada

Siguiendo el estándar DRY, SOLID y las directrices de `AGENTS.md`:
1. **Sustitución de Campos de Egreso por Estado y Cama Actual:**
   - Se reemplazaron los inputs `Fecha de Egreso`, `Hora de Egreso` y `Días de Estancia` por:
     - `Ubicación / Área`: Resuelta reactivamente a través de las camas de monitoreo activas (`allCamas`), cayendo en fallback hacia `subAreaClinica` o el tipo de atención.
     - `Cama Asignada`: Muestra la denominación y código físico de la cama actual (ej. `Habitación 101 (HAB-101)` o `SIN ASIGNAR`).
     - Botón de acción rápida: `Realizar Traslado` con icono `ArrowRight` y estilos glassmorphism (`bg-cyan-500/10 border-cyan-500/30 text-cyan-400`).
   - La insignia de cabecera ahora refleja dinámicamente si la cuenta está `Cuenta Facturada` o el área/estado actual del paciente (`subAreaClinica` / `Internado`).

2. **Reutilización del Componente Cohesivo `TrasladosDestinoComponent`:**
   - En lugar de duplicar lógica de selección de camas o peticiones HTTP, se integró como modal desacoplado (`<app-traslados-destino>`), alimentado por los catálogos en BD:
     - `selectedAccount`: Cuenta administrativa activa.
     - `camasDisponibles`: Camas libres filtradas.
     - `areasClinicas`: Sedes y áreas médico-asistenciales operativas.
     - `medicos`: Catálogo de médicos especialistas.
   - Dispara eventos `transferCompleted` y `dischargeCompleted` que actualizan el estado, emiten notificaciones toasts de éxito y refrescan en caliente las cuentas y camas sin recarga de página.

3. **Compatibilidad Inalterada con Reportes y Pruebas Previas:**
   - Las señales reactivas `fechaEgreso`, `horaEgreso` y el computed `diasEstancia` se mantienen en la lógica del componente para la generación del comprobante impreso de egreso (`PrintService.generateDischargeReportHtml`) y para la retrocompatibilidad con las pruebas unitarias existentes.

## 3. Pruebas Unitarias y Certificación TDD

Se añadieron pruebas unitarias en `cierre-cuenta.component.spec.ts`:
- Resolución de ubicación (`obtenerUbicacionActual`) y cama (`obtenerCamaActual`) a partir de la correlación con `allCamas`.
- Apertura (`abrirModalTraslado`), cierre (`cerrarModalTraslado`) y refresco de estado ante `onTrasladoFinalizado`.

### Terna de Validación Obligatoria Aprobada:
1. **Backend .NET 9 WebAPI (Release):** 0 errores, 0 warnings (278 pruebas unitarias superadas).
2. **Frontend TypeScript (`tsc --noEmit` & `tsconfig.spec.json`):** 0 errores de tipado.
3. **Frontend Bundle de Producción (`ng build --configuration docker`):** Empaquetado exitoso sin advertencias.
