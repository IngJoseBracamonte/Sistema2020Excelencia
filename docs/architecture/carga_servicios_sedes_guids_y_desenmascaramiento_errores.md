# Arquitectura: Carga de Servicios con Sedes DB-Driven (GUIDs Exactos), Eliminación de Clave Supervisor y Desenmascaramiento de Errores

## 1. Contexto y Diagnóstico
En la operación hospitalaria asistencial (especialmente en Enfermería, Emergencia y Hospitalización), el personal de enfermería realiza la imputación masiva de insumos, medicamentos y procedimientos a las cuentas de los pacientes (`/api/Billing/CargarServiciosMasivo`).

### Problemas Detectados y Solucionados:
1. **Bloqueo por Clave de Supervisor en Insumos/Medicamentos**:
   - En `ValidarPrecioYClaveSupervisorAsync`, la verificación estricta de precios bloqueaba la carga cuando el precio de venta en catálogo o insumos difería del `PrecioBase` registrado en `ServiciosClinicos` (muchos insumos tenían stub `0.00` o precios diferenciales).
   - **Solución**: Se eliminó la excepción bloqueante por clave de supervisor, transformándola en un registro de auditoría (`[AUDIT] Precio modificado por {Usuario}. Esperado: {Orig}, Enviado: {New}`). La carga continúa sin interrupciones operativas.

2. **Deducción de Inventario con GUID Exacto de Sede**:
   - Anteriormente, la deducción de inventario se resolvía heurísticamente mediante nombres de zonas o strings (`OrigenCarga` como "ÁREA DE EMERGENCIA").
   - **Solución**: Se agregó `SedeId` (Guid?) explícito a `CargarServicioACuentaCommand`, `CargarServiciosMasivoCommand` y `ServicioMasivoItemDto`. El frontend ahora cuenta con un apartado dedicado para Sedes donde se visualiza y selecciona la Sede operativa y se envía su GUID exacto en cada ítem y a nivel de payload.
   - En backend, si `request.SedeId` viene especificado, `targetSedeId` lo toma directamente sin inferencias por strings, garantizando la deducción en el almacén correcto (`StocksSedes`).

3. **Resiliencia en InventoryService (`UnidadMedidaNav`)**:
   - Al cargar insumos directos en `InventoryService.DeductInventoryForServiceDetailAsync`, la consulta de `Insumo` carecía de `.Include(i => i.UnidadMedidaNav)`. Al generar alerta de stock negativo, el acceso a `.UnidadMedidaNav.Nombre` arrojaba `NullReferenceException`.
   - **Solución**: Se incluyó `.Include(i => i.UnidadMedidaNav)` en las consultas de `ServiciosInsumoRecetas` y `Insumos`, y se agregó navegación segura `recipe.Insumo.UnidadMedidaNav?.Nombre ?? "UND"`.

4. **Desenmascaramiento de Errores en Frontend**:
   - La API serializaba errores como `{ error: "..." }` o `{ Error: "..." }` o `ValidationProblemDetails`.
   - El frontend anteriormente solo leía `err.error?.Error || err.error?.message`, cayendo en `err.message` (`Http failure response for http://servidorex/api/Billing/CargarServiciosMasivo: 400 Bad Request`).
   - **Solución**: Se implementó la extracción exhaustiva de mensajes de error de todas las estructuras de backend:
     ```typescript
     let errorMsg = 'Error al procesar la solicitud.';
     if (err.error?.error) {
       errorMsg = err.error.error;
     } else if (err.error?.Error) {
       errorMsg = err.error.Error;
     } else if (err.error?.message) {
       errorMsg = err.error.message;
     } else if (err.error?.errors && typeof err.error.errors === 'object') {
       const errList = Object.values(err.error.errors).flat();
       errorMsg = errList.join(' | ');
     } else if (err.message) {
       errorMsg = err.message;
     }
     ```

## 2. Diagrama de Flujo (Frontend a Persistencia)

```mermaid
sequenceDiagram
    autonumber
    actor Enf as Enfermera / Operador
    participant UI as EnfermeriaComponent (Angular 19)
    participant API as BillingController (.NET 9)
    participant Handler as CargarServiciosMasivoCommandHandler
    participant Single as CargarServicioACuentaCommandHandler
    participant Inv as InventoryService
    participant DB as SatHospitalarioDbContext (MySQL)

    Enf->>UI: Selecciona Sede (GUID exacto) y Carga Insumo al Carro
    UI->>UI: CartItem guarda { sedeId, sedeNombre, ... }
    Enf->>UI: Clic "Registrar todo a la cuenta"
    UI->>API: POST /api/Billing/CargarServiciosMasivo (con SedeId exacto)
    API->>Handler: CargarServiciosMasivoCommand
    loop Cada Item
        Handler->>Single: CargarServicioACuentaCommand (SedeId)
        Single->>Single: ValidarPrecio (Auditoría sin bloqueo supervisor)
        Single->>Inv: DeductInventoryForServiceDetailAsync(targetSedeId)
        Inv->>DB: Actualiza StockSede & Registra MovimientoInsumo
        Single->>DB: Guarda DetalleServicioCuenta
    end
    DB-->>Single: Commit cambios
    Single-->>Handler: CargarServicioResult
    Handler-->>API: Lista de Resultados
    API-->>UI: 200 OK
    UI-->>Enf: Notificación de Éxito y Limpieza del Carro
```

## 3. Pruebas y Validación
- **TDD Primero**: Se escribieron pruebas unitarias en `CargarServicioACuentaCommandHandlerTests`:
  - `Handle_Should_ChargeService_Without_SupervisorKey_EvenIfPriceDiffers`: Valida que la carga procede sin requerir clave de supervisor.
  - `Handle_Should_Use_Exact_SedeId_For_Inventory_Deduction_When_SedeId_Is_Provided`: Valida que el SedeId exacto provisto en el comando es utilizado para la deducción en inventario.
  - `Handle_Should_Pass_Exact_SedeId_To_SingleCommand` en `CargarServiciosMasivoCommandHandlerTests`: Valida la propagación íntegra del `SedeId` a cada subcomando.
- **Compilación**:
  - `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release`: 0 errores, 0 advertencias.
  - `npm run build`: Validación completa de tipos y templates de Angular.
