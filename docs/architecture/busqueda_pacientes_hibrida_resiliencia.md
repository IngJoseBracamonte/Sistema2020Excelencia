# Arquitectura de Búsqueda Híbrida y Resiliente de Pacientes

## 1. Resumen Ejecutivo
Se resolvió la anomalía crítica de búsqueda de pacientes en el flujo de ingreso y admisión (`/api/Patient/search` y módulo de Enfermería/Admisión), donde pacientes previamente ingresados o registrados en el sistema hospitalario moderno (`PacientesAdmision`) no eran devueltos por el buscador, arrojando el mensaje *"No se encontró ningún paciente con la cédula o nombre ingresado"*.

## 2. Causa Raíz Identificada
1. **Exclusividad Legacy Inflexible**: `SearchPatientQueryHandler` ejecutaba consultas únicamente contra la base de datos MySQL Legacy (`sistema2020` / `datospersonales`). Pacientes creados o admitidos en el sistema moderno (`PacientesAdmision`) que no estuviesen replicados en la base histórica legacy quedaban completamente invisibles para los buscadores de Enfermería, Admisión, Cierre de Cuentas y Facturación.
2. **Negative Caching Indebido**: En `CachedLegacyLabRepository.SearchPatientsLimitedAsync`, cuando una búsqueda devolvía una lista vacía `[]` (por ejemplo, antes de registrar o sincronizar al paciente), el resultado vacío se guardaba en caché en memoria (`IMemoryCache`) durante 10 minutos. Cualquier búsqueda posterior con el mismo término (incluso después de crearlo) devolvía inmediatamente `[]`.

## 3. Solución Arquitectónica Implementada

```mermaid
flowchart TD
    A[Búsqueda: Término Cédula o Nombre] --> B[SearchPatientQueryHandler]
    B --> C[1. Consulta Legacy: ILegacyLabRepository]
    C --> D{¿Existe en Legacy?}
    D -- Sí --> E[Auto-Onboarding a PacientesAdmision y obtención de GUID]
    D -- No / Error --> F[Continuar sin bloquear]
    E --> G[Agregar a Lista de Resultados]
    F --> H[2. Consulta Nativa: PacientesAdmision]
    G --> H
    H --> I[Filtrar por Cédula / Nombre / Cédula Limpia sin puntos/guiones]
    I --> J{¿Ya existe en Resultados?}
    J -- No --> K[Agregar Paciente Nativo a Resultados]
    J -- Sí --> L[Ignorar para evitar colisión / duplicados]
    K --> M[Retornar Listado Unificado y Deduplicado]
    L --> M
```

### Principales Mejoras Técnicas:
1. **Búsqueda Híbrida Unificada**:
   - Primero se consulta la base de datos Legacy para mantener la compatibilidad y el auto-onboarding automático con generación de GUID.
   - Seguidamente se consulta `_context.PacientesAdmision` para capturar cualquier paciente registrado nativamente o con cuenta clínica abierta.
2. **Deduplicación Estricta en Memoria**:
   - Se crea un conjunto `HashSet<string>` (insensible a mayúsculas/minúsculas) de cédulas y `HashSet<Guid>` de identificadores para garantizar que ningún paciente aparezca duplicado en los listados.
3. **Resiliencia de Formato de Cédula**:
   - El término de búsqueda es normalizado eliminando puntos (`.`) y guiones (`-`), permitiendo encontrar al paciente tanto si se busca con `24556681` como si se ingresa `24.556.681` o `V-24556681`.
4. **Eliminación de Negative Caching**:
   - `CachedLegacyLabRepository.SearchPatientsLimitedAsync` almacena en caché **únicamente** cuando `results != null && results.Count > 0`. Las búsquedas vacías ya no congelan el estado por 10 minutos, garantizando que el paciente sea visible inmediatamente tras ser creado.

## 4. Cobertura de Pruebas (TDD)
- `SearchPatientQueryHandlerTests.cs`:
  - `Handle_ShouldReturnNativePatient_When_PatientExistsInNativeDb_And_NotInLegacy`: Superado.
  - `Handle_ShouldDeduplicate_When_PatientExistsInBothLegacyAndNative`: Superado.
  - `Handle_ShouldReturnLegacyPatientWithOnboarding_When_PatientOnlyInLegacy`: Superado.
  - `Handle_ShouldFindPatient_When_SearchTermContainsDotsOrDashes`: Superado.
- `PatientsAndAppointmentsIntegrationTests.cs`: 6/6 pruebas de integración superadas con éxito.
