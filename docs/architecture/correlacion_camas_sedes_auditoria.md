# Correlación Arquitectónica: Camas / Habitaciones vs Áreas / Sedes

## 1. Definición Semántica del Modelo

En el Sistema Sat Hospitalario, la estructura física y organizacional de la atención al paciente se rige bajo el siguiente esquema relacional normalizado:

### A. Camas / Habitaciones (`AreaClinica`)
- **Naturaleza**: Representa el espacio o unidad física individual donde reposa el paciente.
- **Identificador**: `Id` (GUID único).
- **Nombre (`Nombre`)**: Etiqueta legible de la habitación/cama (ej. `"Box Emergencia 1"`, `"Habitación 101"`, `"Cama UCI 1"`).
- **Código (`Codigo`)**: Nomenclatura técnica (ej. `"BOX-1"`, `"HAB-101"`, `"UCI-1"`).
- **Clasificación (`ClasificacionId`)**: Vinculado a `ClasificacionArea` (`"CAMA"`, `"QUIROFANO"`, `"SALA_PARTO"`).
- **Relación con Sede**: Cada cama pertenece a una Sede mediante `SedeId` (clave foránea estricta en 3FN).

### B. Áreas / Sedes Clínicas (`Sede`)
- **Naturaleza**: Representa el departamento, unidad de servicio o depósito hospitalario que agrupa las camas y gestiona el inventario farmacéutico/clínico.
- **Identificador**: `Id` (GUID constante / Seed).
- **Nombre (`Nombre`)**: Nombre del departamento o depósito asignado (ej. `"Depósito Emergencia"`, `"Depósito Hospitalización"`, `"Depósito UCI"`, `"Quirófano / Pabellón Central"`, `"Almacén Principal / Farmacia Central"`).

---

## 2. Invariantes de Traslado y Auditoría (`TRASLADO_AREA`)

Al ejecutar un traslado inter-área mediante `RegistrarTrasladoAreaCommandHandler`:

1. **`AreaDestino`**:
   - Debe registrar **siempre** el nombre legible de la Sede/Área agrupadora a donde fue asignado el paciente (`camaDestino.Sede.Nombre`, ej. `"Depósito UCI"` o `"Depósito Hospitalización"`).
   - NUNCA debe contener el nombre de la cama individual ni GUIDs técnicos.
   
2. **`Cama`**:
   - Debe registrar **siempre** el nombre legible de la habitación/cama física (`camaDestino.Nombre`, ej. `"Cama UCI 1"`, `"Habitación 101"`, `"Box Emergencia 1"`).
   - NUNCA debe contener GUIDs técnicos (`30000000-...`).

3. **Formato en `AuditLog.NewValue`**:
   ```
   AreaDestino: {SedeNombre}, Cama: {CamaNombre}, Monto: ${Monto:F2}
   ```
   *Ejemplo real:*
   ```
   AreaDestino: Depósito UCI, Cama: Cama UCI 1, Monto: $0.00
   AreaDestino: Depósito Hospitalización, Cama: Habitación 101, Monto: $0.00
   ```

4. **Sincronización en Cuenta de Servicios**:
   - `cuenta.AreaClinicaId`: GUID de la Cama asignada (`camaDestino.Id`).
   - `cuenta.SubAreaClinica`: Nombre de la Sede/Área asignada (`camaDestino.Sede.Nombre`).
   - `cuenta.TipoIngresoId`: Normalizado en 3FN a través de `TipoIngresoConstants` (`EmergenciaId`, `HospitalizacionId`, `UciId`).
