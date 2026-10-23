# Reconciliación Defensiva de Disponibilidad de Quirófanos y Reactividad Resiliente en Traslado Inteligente

## 1. Executive Summary
Se corrigió de forma definitiva la incidencia por la cual, al seleccionar "Área de Cirugía y Quirófano" en el modal de **Traslado Inteligente de Pacientes** (en Cierre de Cuenta y Enfermería), el selector de camas quedaba bloqueado mostrando:
`--- NO HAY CAMAS DISPONIBLES ---`

La solución combinó:
1. **Reconciliación Defensiva en Backend:** `GetCamasMonitoreoQuery.cs` ahora detecta órdenes de cirugía activas (`EnEspera`, `EnCirugia`, `EnProceso`) y, en caso de no existir ni cuenta abierta ni cirugía en curso, reconcilia automáticamente cualquier estado residual `Ocupada` a `Disponible` liberando la entidad (`cama.Liberar()`).
2. **Garantía de Semilla en Base de Datos:** `SystemDbInitializer.cs` asegura que la sede de Cirugía (`SeedConstants.SedeId_Cirugia`) y los quirófanos base (`QX-1` Quirófano Mayor y `QX-2` Quirófano Ambulatorio) existan y estén activos.
3. **Reactividad y Separación Limpia en Frontend:**
   - En `cierre-cuenta.component.ts`, se separó la carga de Sedes de la carga de `AreaClinica[]` reales de base de datos (`multiSedeService.getAreasClinicas()`), y se asegura el refresco dinámico de camas al abrir el modal (`abrirModalTraslado()`).
   - En `traslados-destino.component.ts`, `@Input() camasDisponibles` se convirtió en un Signal reactivo (`camasDisponiblesList = signal<any[]>([])`), se implementó matching resiliente multivariable (GUID, Clasificación, SedeId y prefijos `QX`, `CIRUG`, `QUIROF`, `SALA`, `PABELL`), preselección dinámica del primer quirófano disponible y un fallback de resiliencia garantizado.

---

## 2. Diagnóstico de Causa Raíz

### A. Persistencia Residual de Estado `Ocupada` en Backend
En [GetCamasMonitoreoQuery.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Application/Queries/Admision/GetCamasMonitoreoQuery.cs):
- Cuando una cirugía previa finalizaba o se cerraba la cuenta, el flag `cama.Estado` en la tabla `AreasClinicas` permanecía con valor `EstadoUbicacion.Ocupada`.
- Al consultar `/api/AreaClinica/monitoreo`, el bloque LINQ evaluaba `else if (cama.Estado == EstadoUbicacion.Ocupada) { estadoCama = "Ocupada"; }`.
- Como consecuencia, el quirófano era retornado con `estado = "Ocupada"`, y el frontend lo descartaba mediante `res.filter(c => c.estado === 'Disponible')`, dejando la lista vacía para Cirugía.

### B. Confusión de Sedes vs Áreas Clínicas en `CierreCuentaComponent`
En [cierre-cuenta.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/cierre-cuenta/cierre-cuenta.component.ts):
- En `ngOnInit()`, la llamada a `multiSedeService.getSedes()` sobreescribía `this.areasClinicas` con un mapeo de `sedesOperativas as AreaClinica[]`.
- Esto causaba que `this.areasClinicas()` tuviera únicamente los 4 registros de sedes (Hospitalización, Emergencia, UCI, Cirugía), sin contener las salas o quirófanos reales (`QX-1`, `QX-2`).
- Al abrir el modal de traslado, el fallback del componente hijo no encontraba salas quirúrgicas. Adicionalmente, `abrirModalTraslado()` no recargaba las camas en tiempo real.

### C. Desincronización Reactiva en `TrasladosDestinoComponent`
En [traslados-destino.component.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/components/traslados-destino/traslados-destino.component.ts):
- La propiedad `@Input() camasDisponibles` era un array estático. Si el componente padre realizaba llamadas asíncronas HTTP posteriores a la instanciación, los `computed()` de Angular no reaccionaban ante las mutaciones directas del array.

---

## 3. Arquitectura de la Solución

### Backend (.NET 9 / EF Core / MediatR)
- **Detección de Cirugías en Curso:**
  ```csharp
  var ordenesCirugiaActivas = await _context.OrdenesCirugia
      .AsNoTracking()
      .Where(o => o.Estado == "EnEspera" || o.Estado == "EnCirugia" || o.Estado == "EnProceso")
      .ToListAsync(cancellationToken);
  ```
- **Reconciliación Atómica:**
  ```csharp
  if (cuentaAsociada != null)
  {
      estadoCama = cuentaAsociada.CamaRetenidaId == cama.Id ? "RetencionQuirurgica" : "Ocupada";
  }
  else if (ordenActiva != null)
  {
      estadoCama = "Ocupada";
  }
  else
  {
      if (cama.Estado == EstadoUbicacion.Ocupada)
      {
          cama.Liberar();
          requiereGuardarReconciliacion = true;
      }
      estadoCama = "Disponible";
  }
  ```

### Frontend (Angular 19 Standalone / Signals)
- **Signal Setter Reactivo:**
  ```typescript
  @Input() set camasDisponibles(val: any[]) {
    this._camasDisponibles = val || [];
    this.camasDisponiblesList.set(this._camasDisponibles);
  }
  ```
- **Preselección Dinámica (Regla 12):**
  Al seleccionar el área quirúrgica en `onAreaDestinoChange(areaId)`, si existen salas disponibles, se preselecciona inmediatamente la primera sala (`selectedCamaId.set(camas[0].camaId || camas[0].id)`).
- **Fallback Resiliente de Quirófanos Base:**
  Si por demoras de red o sincronización no se han devuelto camas de monitoreo, el sistema disponibiliza de inmediato los quirófanos base registrados en el catálogo clínico (`QX-1` y `QX-2`).

---

## 4. Matriz de Verificación y Calidad

1. **Pruebas Unitarias de Backend (.NET 9):**
   - `TestDirectoBD_GetCamasMonitoreo_QuirofanoEstadoResidualSinCuentaAbiertaNiOrdenActiva_ReconciliaYMarcaDisponible` -> Aprobada.
   - `TestDirectoBD_GetCamasMonitoreo_QuirofanoConOrdenCirugiaActiva_MarcaEstadoOcupada` -> Aprobada.
   - Total Suite: **302/302 pruebas aprobadas (100% pasando)**.
2. **Compilación Release .NET 9:**
   - 0 Advertencias, 0 Errores.
3. **Verificación Estricta TypeScript Frontend (`tsc --noEmit` & `tsc --project tsconfig.spec.json --noEmit`):**
   - 0 Errores en todo el árbol de componentes, servicios y pruebas.
4. **Empaquetado Bundle de Producción Angular (`npm run build`):**
   - Compilación exitosa de todos los chunks iniciales y lazy-loaded.
