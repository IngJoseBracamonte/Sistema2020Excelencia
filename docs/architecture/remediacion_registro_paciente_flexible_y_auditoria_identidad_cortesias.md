# Memoria de Arquitectura: Flexibilización de Registro de Pacientes, Trazabilidad Estricta de Cortesías y Resiliencia en Pabellón / Triage

## 1. Contexto Operativo y Requerimientos

### 1.1. Alerta de Auditoría y Trazabilidad de Identidad (Prohibición de Autoría "Sistema")
- **Problema de Auditoría:** En entornos hospitalarios de misión crítica, las operaciones financieras de alto impacto (tales como la concesión de cortesías, exoneración de costos o reversión de check-out) nunca deben atribuirse genéricamente a `"Sistema"` como valor por defecto.
- **Riesgo Operativo:** Atribuir una exoneración o alteración de estado de cuenta a `"Sistema"` cuando una petición carece de usuario responsable equivale a simular que fue autorizada por la máxima autoridad clínica o administrativa, destruyendo la cadena de custodia y la auditoría forense.
- **Regla Arquitectónica:** Toda acción de cortesía o reversión de facturación DEBE extraer el usuario autenticado desde el contexto de seguridad JWT (`User.GetUserName() ?? User.Identity?.Name`). Si no hay un usuario autenticado válido en la sesión, el controlador debe retornar `HTTP 401 Unauthorized` de inmediato, y la capa de aplicación debe lanzar `UnauthorizedAccessException`. Queda terminantemente prohibido usar `"Sistema"` como fallback.

### 1.2. Flexibilización del Registro Clínico de Pacientes
- **Feedback Clínico:** El personal de enfermería y admisión en áreas críticas (Emergencia, Hospitalización, Facturación) reportaba bloqueos cuando pacientes inconscientes, indocumentados parciales o atendidos de urgencia no contaban con segundo nombre, segundo apellido o fecha de nacimiento exacta.
- **Solución:**
  - Cédula y Primer Nombre son los únicos campos mandatorios para la creación inicial.
  - Apellidos, fecha de nacimiento, celular y teléfono son opcionales con saneamiento defensivo (`trim()` y fallbacks seguros a la fecha actual o cadenas vacías).
  - Los formularios en `facturacion`, `enfermeria`, `cierre-cuenta` y `patient-history` se actualizaron eliminando asteriscos rojos engañosos y explicitando `(Opcional)`.

### 1.3. Enriquecimiento Temporal en Pabellón Quirúrgico
- **Feedback Clínico:** El calendario de cirugías solo mostraba la hora programada en el badge de las tarjetas de procedimiento, lo cual dificultaba la visualización de la fecha exacta al desplazarse por el cronograma semanal o mensual.
- **Solución:** Los badges de `app-pabellon-calendario` y `panel-detalle-cirugia` ahora renderizan de forma prominente tanto la fecha (`dd/MM/yyyy`) como la hora (`shortTime`) junto a un icono de calendario Lucide.

### 1.4. Resiliencia de Triage en Base de Datos (`GlasgowTotal`)
- **Fallo Detectado en Producción:** `Field 'GlasgowTotal' doesn't have a default value` durante el guardado de valoraciones físicas en Triage.
- **Causa Raíz:** En la entidad `ValoracionFisica`, `GlasgowTotal` es una propiedad calculada (`=> GlasgowOcular + GlasgowVerbal + GlasgowMotor`). En consecuencia, EF Core no incluye esta columna en las sentencias `INSERT`. Al estar configurada en MySQL como `NOT NULL` sin `DEFAULT`, el motor de base de datos rechazaba la inserción con error 500.
- **Remediación:** Sentencia DDL ejecutada en `SystemDbInitializer`:
  ```sql
  ALTER TABLE ValoracionesFisicas MODIFY COLUMN GlasgowTotal int NULL DEFAULT NULL;
  ```

---

## 2. Diagrama de Flujo y Trazabilidad de Seguridad (Cortesías)

```mermaid
sequenceDiagram
    autonumber
    actor Cajero as Cajero / Administrador
    participant Web as Frontend Angular
    participant API as BillingController (WebAPI)
    participant MediatR as ActualizarCortesiaDetalleCommand
    participant DB as MySQL (EF Core)

    Cajero->>Web: Clic en checkbox "Cortesía"
    Web->>API: POST /api/Billing/actualizar-cortesia-detalle { detalleId, incluidoEnTarifaBase } (con Bearer Token)
    Note over API: Extrae User.GetUserName()
    alt Usuario no autenticado / Token ausente
        API-->>Web: HTTP 401 Unauthorized ("Sesión inválida o usuario no autenticado")
    else Usuario autenticado ("jgonzalez")
        API->>MediatR: Send(ActualizarCortesiaDetalleCommand con Usuario="jgonzalez")
        Note over MediatR: Valida string.IsNullOrWhiteSpace(UsuarioModificacion)
        MediatR->>DB: Actualiza DetalleServicioCuenta y recalcula CuentaPorCobrar
        MediatR-->>API: true (Éxito auditado)
        API-->>Web: HTTP 200 OK
    end
```

---

## 3. Matriz de Verificación y Terna de Compilación

| Prueba / Verificación | Comando Ejecutado | Resultado |
|---|---|---|
| **Backend Release** | `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` | **0 Advertencias, 0 Errores** |
| **Frontend TypeScript** | `node node_modules/typescript/lib/tsc.js --noEmit` | **0 Errores (100% de archivos y specs válidos)** |
| **Frontend Bundle Prod** | `npm run build` | **Exitoso (bundle docker generado sin errores)** |
| **Unit Tests Backend** | `dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj` | **278/278 Tests Aprobados (0 fallos)** |
