# Remediación: Sincronización de Base de Datos tras Import en Producción

> **Proyecto**: SistemaSatHospitalario v4.0.9  
> **Fecha**: 2026-09-19  
> **Módulo**: Admisión / Áreas Clínicas & Monitoreo de Camas  
> **Estado**: ✅ Resuelto y Verificado  

---

## 1. Diagnóstico del Problema

Tras realizar un `import` de respaldo a la base de datos de producción (`SatHospitalario`), el frontend presentaba el síntoma de que **no cargaban ni las áreas clínicas ni las camas**.

### Causa Raíz Identificada

1. **Esquema Desactualizado en `AreasClinicas`:**
   - La base de datos importada provenía de un volcado previo donde la tabla `AreasClinicas` no poseía la columna `ClasificacionId` (requerida por el modelo normalizado 3FN para clasificar entre `CAMA`, `QUIROFANO` y `SALA_PARTO`).
   - Al consultar `GET /api/AreaClinica` o `GET /api/AreaClinica/monitoreo`, Entity Framework Core generaba proyecciones y filtros SQL incluyendo `a.ClasificacionId`, provocando el error MySQL:
     `ERROR 1054 (42S22): Unknown column 'ClasificacionId' in 'field list'` / `'where clause'`.

2. **Fallo en `MigrateAsync()` durante el Arranque de Contenedor:**
   - La base de datos importada conservaba registros históricos de migraciones viejas en `__EFMigrationsHistory` y no tenía registrada la migración canónica consolidada `20260911160227_NombreDeLaMigracion`.
   - Al arrancar el contenedor `sat-api`, `SystemDbInitializer.InitializeAsync()` intentaba ejecutar dicha migración desde el inicio, chocando con tablas ya existentes como `clasificacionesareas` (`Table 'clasificacionesareas' already exists`).
   - La migración abortaba, el sistema entraba en **modo degradado**, y la columna `ClasificacionId` nunca llegaba a crearse.

---

## 2. Acciones Correctivas Aplicadas

### 2.1. Alteración y Poblado de `AreasClinicas`

1. Se añadió la columna `ClasificacionId char(36)` con su índice y foreign key hacia `ClasificacionesAreas(Id)`:
   ```sql
   ALTER TABLE `SatHospitalario`.`AreasClinicas`
   ADD COLUMN `ClasificacionId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci DEFAULT NULL,
   ADD INDEX `IX_AreasClinicas_ClasificacionId` (`ClasificacionId`),
   ADD CONSTRAINT `FK_AreasClinicas_ClasificacionesAreas_ClasificacionId`
     FOREIGN KEY (`ClasificacionId`) REFERENCES `ClasificacionesAreas` (`Id`) ON DELETE RESTRICT;
   ```

2. Se normalizaron las 11 áreas existentes asignando los GUIDs deterministas de [`SeedConstants.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Domain/Constants/SeedConstants.cs):
   - **Camas (`60000000-0000-0000-0000-000000000001`):** `BOX-1`, `BOX-2`, `CAMA 01`, `HAB-101`, `HAB-102`, `UCI-1`, `FARMACIA`, `LABORATORIO`.
   - **Quirófanos (`60000000-0000-0000-0000-000000000002`):** `QX-1`, `QX-2`.
   - **Sala de Parto (`60000000-0000-0000-0000-000000000003`):** `SALA-PARTOS`.

### 2.2. Reparación de Entidades Complementarias

- **`OrdenesCompraInventario`:** Creada con charset `utf8mb4_unicode_ci` compatible con `Proveedores` y `PagosProveedores`.
- **`HonorariumMappingRules`:** Renombrada columna legacy `MatchType` a `MappingRuleType`.
- **`HistorialModificacionCuentas`:** Añadida columna `UsuarioId char(36)`.
- **`OrdenesDeServicio`:** Añadida columna `PacienteAdmisionId char(36)` sincronizada con `PacienteId`, resolviendo el error 500 en `/api/Dashboard/Insights`.
- **`TriagesEnfermeria`:** Añadida columna `CuentaServicioId1 char(36)` sincronizada con `CuentaServicioId`.
- **`Sedes`:** Añadidos valores predeterminados `DEFAULT 0` para `EsPrincipal` y `DEFAULT 1` para `Activo`, resolviendo el error 500 al persistir o actualizar sedes.
- **`ErrorTickets`:** Añadido valor predeterminado `DEFAULT 0` para `Resuelto`.
- **`MovimientosInsumo`:** Normalizados valores de texto (`'Ingreso'`, `'Descarte'`, `'TransferenciaSalida'`, `'TransferenciaEntrada'`) a enteros (`1..8`) y convertida la columna `TipoMovimiento` a `int NOT NULL DEFAULT 1`, resolviendo `InvalidCastException`.

### 2.3. Sincronización de `__EFMigrationsHistory`

Se insertó la migración canónica `20260911160227_NombreDeLaMigracion` en `__EFMigrationsHistory`, permitiendo que `SystemDbInitializer` reconozca el esquema como actualizado y complete el inicio sin errores:
```sql
INSERT INTO `SatHospitalario`.`__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20260911160227_NombreDeLaMigracion', '9.0.2')
ON DUPLICATE KEY UPDATE `ProductVersion` = VALUES(`ProductVersion`);
```

---

## 3. Verificación de Resultados

1. **Reinicio de Contenedor `sat-api`:**
   - Boot completado con **0 errores críticos**.
   - Mensaje de confirmación: `Secuencia de inicialización completada exitosamente.`

2. **Prueba Funcional de Endpoints con Token JWT:**
   - `GET /api/AreaClinica`: Retorna **11 áreas activas** con su mapeo de sede correcto.
   - `GET /api/AreaClinica/monitoreo`: Retorna **6 camas de monitoreo activas** (Boxes de Emergencia, Habitaciones de Hospitalización y Cama UCI) con estados y vinculación de pacientes en tiempo real.
   - `GET /api/Dashboard/Insights`: Retorna **HTTP 200** con todos los KPIs, métricas de ocupación, tendencias e historial de auditoría.
   - `GET /api/Sede`: Retorna **HTTP 200** con las 5 sedes físicas y operativas.
   - `GET /api/inventory/movimientos`: Retorna **HTTP 200** con los 36 movimientos de insumos procesados correctamente.

3. **Causa de los Errores 401 (Unauthorized) y SignalR:**
   - El error `401 (Unauthorized)` en `/api/Notifications/latest` y los fallos de conexión de SignalR (`Failed to start the HttpConnection before stop() was called`) ocurren cuando el token JWT almacenado en el navegador del usuario expira o proviene de una sesión previa al reinicio de la base de datos.
   - **Solución requerida por el usuario:** Cerrar sesión (Log Out) y volver a Iniciar Sesión (Log In) en el navegador para renovar el token JWT.

---

## 4. Diagnóstico y Corrección: Alta de Nuevas Camas (v4.0.13)

### Síntoma Reportado:
El usuario registró una nueva cama (`HAB-02-PR - HHABITACION EMERGENGIA 2`), pero la cama no aparecía en el tablero de monitoreo ni en el listado de camas de hospitalización.

### Causa Raíz Identificada:
1. Al crear la cama desde el formulario rápido de `hospitalizacion.component.ts`, la petición HTTP POST enviaba `{ sedeId, codigo, nombre, esAreaAdmision }` sin especificar `clasificacionId`.
2. El comando de backend `CreateAreaClinicaCommand` no contemplaba un valor predeterminado si `ClasificacionId` era nulo, persistiendo la nueva entidad `AreaClinica` con `ClasificacionId = NULL`.
3. El endpoint `GET /api/AreaClinica/monitoreo` filtra estrictamente por `a.ClasificacionId == SeedConstants.ClasificacionId_Cama` (`60000000-0000-0000-0000-000000000001`). Al tener `NULL`, la cama era omitida de los resultados.
4. Adicionalmente, `CreateAreaClinicaCommand` en backend no exponía `EsAreaAdmision`, provocando que el flag siempre se guardara en `0` (false).

### Solución Implementada:
1. **Base de Datos:**
   - Se actualizó el registro existente `HAB-02-PR` (`784c114a-ea6c-44b6-83c1-e7db6acb0901`) asignándole `ClasificacionId = '60000000-0000-0000-0000-000000000001'`. Aparece inmediatamente en `/api/AreaClinica/monitoreo`.
2. **Backend (.NET 9):**
   - `CreateAreaClinicaCommand.cs`: Se agregó la propiedad `public bool EsAreaAdmision { get; set; }`.
   - `CreateAreaClinicaCommandHandler.cs`: Si no se proporciona `ClasificacionId`, se auto-determina contextualmente:
     - Si `SedeId == SeedConstants.SedeId_Cirugia` -> `SeedConstants.ClasificacionId_Quirofano`.
     - De lo contrario -> `SeedConstants.ClasificacionId_Cama`.
     - Se propaga `esAreaAdmision` al constructor de `AreaClinica`.
   - `AreaClinicaDto.cs` & `GetAreasClinicasQueryHandler.cs`: Se expusieron `ClasificacionId` y `EsAreaAdmision` en el DTO de respuesta.
   - `SystemVersionInfo.cs` & `Program.cs`: Se subió la versión a `4.0.13` y se configuró Serilog para registrar al iniciar:
     `[INF] Iniciando Sistema Sat Hospitalario v4.0.13 (Cloud-Native Mode)...`
     `[INF] Último cambio aplicado: [4.0.13] Remediación esquema BD producción: auto-clasificación de áreas clínicas (Cama/Quirófano) y propagación de EsAreaAdmision (2026-09-19)`
3. **Frontend (Angular 19+):**
   - `multi-sede.service.ts`: `crearCama` y `createAreaClinica` garantizan la asignación de `ClasificacionId_Cama` y la invalidación de caché reactiva.
   - `hospitalizacion.component.ts`: Pasa explícitamente `clasificacionId` en el payload de `crearNuevaCama` y `anexarQuirofano`.
   - `environment*.ts` y `package.json`: Versión actualizada a `4.0.13`.
