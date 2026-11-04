# Resiliencia y Validación: Módulo de Compromiso de Pago y Generación de PDF

## 1. Contexto Operativo y Problemática Detectada
Al gestionar el Cierre de Cuenta y emitir un **Compromiso de Pago** (proceso de facturación/admisión), se presentaban dos fallas críticas en la experiencia de usuario y en la generación del documento:
1. **Ambigüedad en Campos Obligatorios vs. Opcionales:**
   El modal no delimitaba visualmente qué campos eran estrictamente requeridos para liquidar la cuenta (`Días para Liquidar`, `Número de Cuotas`, datos del Garante Solidario en caso de activarse) frente a campos opcionales (`Doctor Realizó / Tratante`, `¿Quién Autorizó?`, `Observaciones`). Esto provocaba intentos fallidos de facturación o confusión operativa en el personal de Admisión/Caja.
2. **Excepciones de Nulidad en el Motor de Renderizado PDF (QuestPDF):**
   La librería QuestPDF lanza de forma no controlada `ArgumentNullException: Value cannot be null. (Parameter 'text')` cuando cualquier invocación a `.Text(...)` o `.Span(...)` recibe una cadena `null`. Si el usuario no completaba información opcional del garante o responsable, o si la admisión no contaba con ciertas descripciones, la llamada al endpoint `api/seguros/compromiso-pago` fallaba con error 500 y el usuario solo visualizaba un mensaje genérico sin diagnóstico.

---

## 2. Decisiones de Arquitectura y Solución

### A. Frontend (Angular 19+ Standalone con Signals)
- **Indicadores Visuales Explícitos:**
  - Etiquetas con badges estilizados en modo oscuro glassmorphic:
    - `* Obligatorio` (rojo/ámbar sutil) para `Días para Liquidar` y `Número de Cuotas`.
    - `(Opcional)` (gris text-muted) para `Doctor Realizó / Tratante`, `¿Quién Autorizó?` y `Observaciones`.
    - `*` explícito en los campos de `Garante Solidario` (`Nombre Completo *`, `Cédula de Identidad *`) cuando se habilita el toggle `esResponsableParticular`.
- **Banner de Validación Reactivo (`modalErrorMessage`):**
  - Implementación de un Signal `modalErrorMessage = signal<string | null>(null)` dentro de `FacturacionComponent`.
  - Método `validarCompromisoForm()` que intercepta la acción antes de ejecutar el checkout o cerrar el modal:
    - Valida que `diasLiquidar >= 1`.
    - Valida que `cuotas >= 1`.
    - Valida que si `esResponsableParticular === true`, se hayan completado `nombreResponsable` y `cedulaResponsable`.
    - Si la validación falla, no procede al cierre del modal y muestra de inmediato el mensaje de error dentro del encabezado del modal.
- **Desenmascaramiento de Errores en la Impresión:**
  - `imprimirCompromiso()` extrae detalladamente el error devuelto por la API (`err.error?.message || err.error?.error || err.message`) para que el operador conozca la causa exacta ante cualquier anomalía de red o validación.

### B. Backend (.NET 9 WebAPI & Infrastructure)
- **Normalización Defensiva en `SegurosController.cs`:**
  - Endpoint `POST api/seguros/compromiso-pago`: saneamiento y normalización de parámetros entrantes. Asignación de valores por defecto defensivos para evitar nulos o valores numéricos no válidos:
    ```csharp
    request.DiasLiquidar = request.DiasLiquidar <= 0 ? 30 : request.DiasLiquidar;
    request.Cuotas = request.Cuotas <= 0 ? 1 : request.Cuotas;
    request.NombreResponsable = string.IsNullOrWhiteSpace(request.NombreResponsable) ? null : request.NombreResponsable.Trim();
    // ...
    ```
- **Inmunidad contra `ArgumentNullException` en `PdfGenerationService.cs`:**
  - Todas las celdas y textos generados mediante QuestPDF (`GenerarCompromisoPagoPdf`, `GenerarConformidadServiciosPdf`, `GenerarGarantiaPdf`) aplican coalescencia de nulos:
    - Textos descriptivos: `?? "No especificado"`
    - Teléfonos/Direcciones: `?? "N/A"`
    - Datos del Paciente: `?? "Sin cédula"`, `?? "Paciente Desconocido"`
    - Conceptos de facturación: `?? "Servicios Hospitalarios y Médicos"`

---

## 3. Matriz de Validación de Campos del Compromiso de Pago

| Campo | Estado | Validación Frontend | Fallback Backend |
| :--- | :--- | :--- | :--- |
| **Días para Liquidar** | Obligatorio | Requerido, $\ge 1$ | 30 días |
| **Número de Cuotas** | Obligatorio | Requerido, $\ge 1$ | 1 cuota |
| **Doctor Realizó / Tratante** | Opcional | Libre | Asignado o N/A |
| **¿Quién Autorizó?** | Opcional | Libre | Asignado o N/A |
| **Observaciones** | Opcional | Libre | Asignado o N/A |
| **Garante: Nombre** | Condicional | Obligatorio si Garante = Activo | `?? "No especificado"` |
| **Garante: Cédula** | Condicional | Obligatorio si Garante = Activo | `?? "N/A"` |
| **Garante: Teléfono / Dirección** | Opcional | Libre | `?? "N/A"` |

---

## 4. Normalización y Formateo Estricto de Teléfonos Venezolanos (0414, 0416, 0424, 0412, etc.)

### Problemática Detectada
En los documentos legales emitidos (`Compromiso de Pago`, `Conformidad de Servicios` y `Garantía de Pago`), el campo "Edad / Teléfono Paciente" y "Teléfono del Responsable" mostraba números de 7 dígitos locales (ej: `3519889`) sin el código de operadora celular o de área (0414, 0416, 0424, 0412, 0273). Esto impedía identificar a qué operadora correspondía el contacto del deudor o garante.

### Solución Arquitectónica
1. **Frontend (`compromiso-pdf.util.ts` & `FacturacionComponent`):**
   - Función unificada `formatTelefonoVenezolano(codigo, numero)` que normaliza números venezolanos:
     - Si recibe 7 dígitos y código (ej. `0414`, `3519889`) -> produce `0414-3519889`.
     - Si recibe 7 dígitos sin código -> antepone por defecto el prefijo canonical `0414` (`0414-3519889`).
     - Si recibe 11 dígitos continuos (ej. `04143519889`) -> formatea como `0414-3519889`.
     - Si recibe 10 dígitos sin el 0 inicial (ej. `4143519889`) -> formatea como `0414-3519889`.
     - Si ya viene formateado con guión (`0416-3519889`) -> lo respeta íntegramente.
   - En el **Modal de Compromiso de Pago** (`facturacion.component.html`), se añadió el Bloque 0: Selector de Código de Operador (`0414`, `0416`, `0424`, `0412`, `0426`, `0273`, etc.) junto al input del número local pre-cargado desde el paciente seleccionado. Permite a la cajera/administradora verificar o cambiar la operadora al instante y sincronizar el cambio con la ficha del paciente.

2. **Backend (`TelefonoVenezolanoHelper.cs`, `PdfGenerationService.cs` & `SegurosController.cs`):**
   - Helper centralizado `TelefonoVenezolanoHelper` en `SistemaSatHospitalario.Core.Application.Common.Helpers`.
   - `PdfGenerationService.cs` formatea de forma defensiva `data.TelefonoPaciente`, `data.TelefonoResponsable` y `data.TelefonoFiador`.
   - `SegurosController.cs` normaliza las entradas antes del procesamiento de auditoría y generación de archivos.
   - `CreatePatientCommandHandler.cs` y `UpdatePatientCommand.cs` guardan el contacto con el formato `codigo-numero` para evitar truncamiento en la base de datos moderna `PacientesAdmision.TelefonoContact`.

---

## 5. Verificación y Resultados
- **Unit Tests:** 12/12 pruebas unitarias de formateo de teléfonos venezolanos aprobadas (`TelefonoVenezolanoHelperTests.cs`).
- **Compilación Backend:** `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` (0 errores, 0 warnings).
- **Tipado TypeScript:** `node node_modules/typescript/lib/tsc.js --noEmit` (0 errores en todo el proyecto).
- **Compilación Frontend:** `npm run build` bundle de producción generado satisfactoriamente.
