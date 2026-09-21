# Remediación de Excepciones de Nulidad en Informes de Imagenología (RX y Tomografía)

## 1. Contexto Operativo y Falla Detectada
Al guardar un informe radiológico o tomográfico desde la estación de trabajo (`/rx-orders` o módulo de imagenología) hacia el endpoint `POST /api/Imaging/{id}/informe`, el servidor respondía con:
```text
Http failure response for http://localhost:5000/api/Imaging/28/informe: 500 Internal Server Error
```
El usuario advertía además: *"si este no funciona imagino que Rx tampoco"*.

---

## 2. Análisis de Causa Raíz (RCA)

### A. Endpoint `POST /api/Imaging/{id}/informe` (`ImagingController.cs`)
En el método `GuardarInforme`:
```csharp
var order = await _context.OrdenesImagenes.FindAsync(id);
...
await _hubContext.Clients.All.SendAsync("ReceiveTicketUpdate", new {
    orderId = order.Id,
    status = order.Estado.ToString(),
    patientName = order.Paciente.NombreCompleto, // <-- ERROR CRÍTICO
    ...
});
```
- `_context.OrdenesImagenes.FindAsync(id)` no realiza `Include` ni carga eager de entidades de navegación. Por ende, `order.Paciente` era evaluado en memoria como `null`.
- Al acceder a la propiedad computada `order.Paciente.NombreCompleto`, el CLR arrojaba un `NullReferenceException` no controlado, abortando la petición con código HTTP 500 tras haber persistido el informe en base de datos pero sin notificar a las estaciones en tiempo real ni devolver éxito al frontend.

### B. Servicio de Órdenes Externas (`OrdenExternaService.cs`)
El mismo patrón defectuoso existía en los disparadores automáticos de órdenes de RX y TOMO (`EnviarOrdenRXAsync` y `EnviarOrdenTomoAsync`):
```csharp
var orden = new OrdenImagen(cuentaId, pacienteId, paciente, estudio, "RX");
...
await _hubContext.Clients.All.SendAsync("ReceiveTicketUpdate", new {
    ...
    patientName = orden.Paciente.NombreCompleto, // <-- ERROR CRÍTICO (orden.Paciente es null en instancias recién creadas)
});
```
Ambos métodos recibían explícitamente el parámetro `string paciente`, pero intentaban acceder a `orden.Paciente.NombreCompleto`, lo cual detonaba igualmente `NullReferenceException` al emitir estudios de RX o Tomografía generados por facturación u órdenes externas.

---

## 3. Solución Implementada

### A. TDD Primero
- Se implementó la suite de pruebas unitarias [`ImagingReportingTests.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Application/ImagingReportingTests.cs):
  - `OrdenExternaService_EnviarOrdenRXAsync_Should_Not_Throw_NullReferenceException`
  - `OrdenExternaService_EnviarOrdenTomoAsync_Should_Not_Throw_NullReferenceException`
- Ambos tests validan la correcta emisión del evento `ReceiveTicketUpdate` sin interrupciones por nulidad.

### B. Modificación en `ImagingController.cs`
Se adaptó la carga de datos del paciente para el broadcast de SignalR de forma desacoplada y defensiva:
```csharp
var patientData = await _context.PacientesAdmision.AsNoTracking()
    .Where(p => p.Id == order.PacienteId)
    .Select(p => new { p.CedulaPasaporte, NombreCompleto = p.NombreCorto })
    .FirstOrDefaultAsync();

await _hubContext.Clients.All.SendAsync("ReceiveTicketUpdate", new {
    orderId = order.Id,
    status = order.Estado.ToString(),
    patientName = patientData?.NombreCompleto ?? "N/A",
    patientCedula = patientData?.CedulaPasaporte ?? "N/A",
    servicioNombre = order.Estudio,
    tipoServicio = order.TipoServicio,
    informe = order.Informe
});
```

### C. Modificación en `OrdenExternaService.cs`
Se reutilizó directamente el parámetro `paciente` provisto en la firma del método:
```csharp
patientName = paciente,
```
Tanto para RX como para TOMO, erradicando cualquier intento de navegación sobre propiedades no cargadas.

---

## 4. Verificación de Compilación y Estado
- **Unit Tests:** 80/80 pruebas superadas (100%).
- **Compilación WebAPI Release:** 0 Errores, 0 Advertencias.
- **Compilación Frontend:** Validada sin errores.
