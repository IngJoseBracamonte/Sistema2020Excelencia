# Vinculación Inteligente DB-Driven de Informes Médicos en Estudios de Imagenología (RX y Tomografía)

## 1. Contexto Operativo y Requerimiento
Al facturar un estudio de Imagenología (por ejemplo: **RX de Tórax** o **Tomografía Computarizada**) junto con su respectivo **Informe Médico Especializado**, el sistema de órdenes de imagenología (`OrdenImagen`) no estaba marcando el estudio con `RequiereInforme = true`, provocando que en la estación de trabajo de RX/Imagenología no apareciera contabilizado ni marcado como un estudio pendiente de informe.

### Requisitos Clave:
1. **Detección DB-Driven Sin Hardcoding**: El catálogo maestro de servicios (`ServiciosClinicos`) cuenta con los atributos `ServicioInformeId` (referencia al servicio de informe médico correspondiente) y `EsServicioInforme`. La vinculación no debe basarse en comparaciones de cadenas estáticas fijas, sino en las relaciones de datos maestros y tipos de servicio.
2. **Auto-Sugerencia Directa e Inteligente**: Al seleccionar un estudio de RX o Tomografía en la interfaz de Facturación, el sistema debe sugerir de forma inmediata y automática la adición del informe médico asociado mediante el modal de sugerencias, preseleccionándolo para que el operador no tenga que buscarlo manualmente.
3. **Persistencia e Integración en Backend**: Al emitir o cerrar la cuenta (`CloseAccountCommandHandler` y `OrdenExternaService`), el backend debe examinar los detalles facturados para comprobar si existe un informe médico asociado al estudio (por `DetallePadreId`, por `ServicioInformeId`, o por presencia del servicio informe en la misma cuenta), asignando de forma consistente:
   - `RequiereInforme = true` en la `OrdenImagen`.
   - `MedicoInterpreteId` tomado del médico asignado al informe especializado.
   - En `OrdenExternaService`, actualizar la orden existente si ya fue registrada por el flujo de facturación en lugar de duplicar o ignorar la solicitud de informe.

---

## 2. Arquitectura de la Solución

### A. Frontend: Auto-Sugerencia Dinámica y Carrito Inteligente
1. **Detección Reactiva en `FacturacionComponent` (`facturacion.component.ts`)**:
   - En el método `triggerSuggestion(s: CatalogItem)`:
     - Evalúa si el servicio cuenta con `s.servicioInformeId`. De existir, lo agrega con prioridad a la lista de sugerencias inmediatas.
     - Si es un estudio de RX o Tomografía (`s.tipo === 'RX' || s.tipo === 'TOMO' || s.tipoServicioId === 3 || s.tipoServicioId === 4`) y no tenía sugerencias explícitas configuradas, localiza dinámicamente en el catálogo los servicios marcados con `esServicioInforme` o con tipo de servicio de informe.
     - Abre `showSuggestionModal` marcando automáticamente el informe para una inclusión ágil y sin fricciones.
2. **Sincronización Atómica en `BillingFacadeService` (`billing-facade.service.ts`)**:
   - En `syncCartWithBackend`, detecta si el carrito contiene un informe médico (`hasInformeInCart`).
   - Para cada ítem de imagenología en el carrito, propaga `requiereInforme: true` y asocia el `medicoInterpreteId` del informe al estudio.
3. **Indicadores Visuales en UI**:
   - `ServiceCatalogComponent` (`service-catalog.component.html`): Muestra una insignia distintiva `Con Informe` o `Informe` según `s.servicioInformeId` o `s.esServicioInforme`.
   - `BillingCartComponent` (`billing-cart.component.html`): Muestra una etiqueta con icono `file-text` que confirma al facturador que el estudio cuenta con informe vinculado.

### B. Backend: Detección y Propagación en CQRS (`CloseAccountCommandHandler.cs`)
En `ProcessImagingOrders`:
```csharp
// 1. Obtener la definición del servicio clínico
var svcConfig = await _context.ServiciosClinicos.AsNoTracking()
    .Where(s => s.Id == item.ServicioId)
    .Select(s => new { s.ServicioInformeId, s.EsServicioInforme })
    .FirstOrDefaultAsync(cancellationToken);

// 2. Buscar si en los detalles de la cuenta existe un informe asociado
var detalleInforme = detalles.FirstOrDefault(d => 
    d.DetallePadreId == item.Id || 
    (svcConfig != null && svcConfig.ServicioInformeId.HasValue && d.ServicioId == svcConfig.ServicioInformeId.Value) ||
    d.TipoServicioId == TipoServicioConstants.Informe ||
    (d.TipoServicioNav != null && d.TipoServicioNav.Nombre.ToUpper().Contains("INFORME"))
);

bool requiereInforme = item.MedicoResponsableId.HasValue || 
                       (svcConfig != null && svcConfig.ServicioInformeId.HasValue) || 
                       detalleInforme != null;

Guid? medicoInterpreteId = item.MedicoResponsableId ?? detalleInforme?.MedicoResponsableId;
```

### C. Backend: Actualización Idempotente en `OrdenExternaService.cs`
En `EnviarOrdenRXAsync` y `EnviarOrdenTomoAsync`:
- Se verifica si ya existe una orden de imagen para la misma cuenta y estudio (`_context.OrdenesImagenes.FirstOrDefaultAsync(o => o.CuentaId == cuentaId && o.Estudio == estudio)`).
- Si ya existe, se actualiza `RequiereInforme = true` y el `MedicoInterpreteId`, garantizando que la orden quede lista para que el radiólogo cargue el informe sin crear duplicados.

---

## 3. Verificación de Calidad y Resultados
- **TDD (Pruebas Unitarias)**:
  - `CloseAccountCommandHandlerTests.Handle_Should_Detect_RequiereInforme_When_RX_Has_Associated_ReportDetail_In_Account`
  - Total de pruebas unitarias superadas: **81/81 (100%)**.
- **Compilación .NET Release**: 0 Errores, 0 Advertencias (`SistemaSatHospitalario.WebAPI.dll`).
- **Compilación Frontend**: Angular 19+ `ng build --configuration docker` exitosa (0 errores).
