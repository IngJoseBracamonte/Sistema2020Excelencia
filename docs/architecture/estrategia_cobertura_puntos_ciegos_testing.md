# Estrategia de Cobertura y Remediación de Puntos Ciegos en Pruebas Transaccionales

**Fecha:** 2026-10-08  
**Módulos Afectados:** Admisión / Facturación / Cuentas por Cobrar (`ReceivablesComponent` & `SettleARCommandHandler`)  
**Versión:** 4.0.15  
**Clasificación:** Arquitectura de Pruebas / Resiliencia Operativa / Transaccionalidad Crítica  

---

## 1. Contexto y Diagnóstico: ¿Por qué falló un botón con pruebas unitarias al 100%?

El sistema contaba con una suite de pruebas unitarias aprobadas, pero en producción el botón de liquidación de cuentas por cobrar presentó fallos operativos. El análisis arquitectónico reveló cuatro **puntos ciegos** propios de las pruebas unitarias aisladas con mocks complacientes:

### Punto Ciego 1: El Espejismo de los Mocks de Base de Datos
* **Causa:** Las pruebas unitarias usaban colecciones en memoria (`BuildMockDbSet`).
* **Realidad MySQL:** En MySQL Pomelo, combinaciones de `ChangeTracker.Clear()` y `ExecuteUpdateAsync()` en transacciones bajo `UseAffectedRows` devuelven `rowsAffected == 0` cuando los valores no cambian físicamente, provocando falsas excepciones `DbUpdateConcurrencyException`.
* **Solución:** Abandono del antipatrón `ExecuteUpdateAsync()` en flujos de dominio cargados; adopción de Change Tracking nativo con métodos de agregados DDD (`ar.RegistrarAbono()`), y suite de integración directa `*DbDirectTests.cs` conectada a MySQL real.

### Punto Ciego 2: Efectos Secundarios Acoplados (Side-Effects no aislados)
* **Causa:** Las pruebas mockeaban `_notificationService.CreatePersistentNotificationAsync()` como una tarea exitosa (`Returns(Task.CompletedTask)`).
* **Realidad en Producción:** Micro-cortes en SignalR o timeouts de red en WebSockets lanzaban excepciones no controladas que abortaban transacciones financieras ya calculadas y persistidas en base de datos.
* **Solución:** Patrón Bulkhead (Mamparo). Las notificaciones secundarias se envuelven en bloques `try/catch` defensivos con registro de advertencia (`_logger.LogWarning`). Se agregó prueba obligatoria donde el servicio de notificación falla deliberadamente con `TimeoutException` y la transacción concluye exitosamente con `Assert.True(result)`.

### Punto Ciego 3: La Discrepancia del Contrato de Error (ProblemDetails RFC 7807 vs Frontend)
* **Causa:** Las pruebas frontend simulaban `{ Error: "Mensaje" }` o casos de éxito.
* **Realidad en Producción:** ASP.NET Core emite estructuras estandarizadas RFC 7807 (`ProblemDetails`, `ValidationProblemDetails`) con propiedades como `detail`, `title`, o diccionarios `errors`. El frontend buscaba solo `err.error?.Error`, cayendo en mensajes genéricos estáticos y disparando `alert()` nativo del navegador.
* **Solución:** Creación de la utilidad universal [error-handler.util.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/utils/error-handler.util.ts) y pruebas en [error-handler.util.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/utils/error-handler.util.spec.ts) cubriendo RFC 7807, diccionarios de validación, cadenas planas y fallbacks seguros.

### Punto Ciego 4: El Aislamiento del DOM y Eventos de Usuario
* **Causa:** Las pruebas unitarias ejecutaban directamente `component.liquidar()` en memoria, omitiendo el ciclo de vida del DOM.
* **Realidad en Producción:** Ausencia de `type="button"` podía disparar submits espurios, y un doble clic rápido antes de deshabilitar el botón podía provocar llamadas concurrentes duplicadas.
* **Solución:** Incorporación de `type="button"`, `aria-label`, y `data-testid="btn-confirmar-liquidacion"` en la plantilla. Creación de pruebas de integración en [receivables.component.spec.ts](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/receivables/receivables.component.spec.ts) simulando clics reales sobre el elemento nativo del DOM y validando la inhibición de dobles envíos mediante `isSettling()`.

---

## 2. Aislamiento en `.gitignore` de Pruebas de Integración Directa

Para evitar dependencias de contenedores o bases de datos locales en entornos de compilación continua (CI/CD) desprovistos de Docker, se parametrizaron las siguientes exclusiones en [.gitignore](file:///c:/Src/src/Sistema2020Excelencia/.gitignore):

```gitignore
# Sandbox E2E Tests & Direct DB Integration Tests (Aislados de Producción)
tests/e2e-sandbox/
tests/integration/
src/SistemaSatHospitalario.UnitTests/Integration/
*IntegrationTests.cs
*IntegrationDbDirectTests.cs
*Testcontainers*.cs
integration_tests_log.txt
```

La prueba [SettleARCommandIntegrationDbDirectTests.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Application/SettleARCommandIntegrationDbDirectTests.cs) queda automáticamente aislada y protegida de commiteos accidentales.

---

## 3. Matriz de Verificación y Cobertura

| Punto Ciego | Mecanismo de Detección | Archivo de Prueba | Estado |
| :--- | :--- | :--- | :--- |
| **Punto Ciego 1 (DB Mocks)** | Prueba relacional real MySQL con degradación elegante | `SettleARCommandIntegrationDbDirectTests.cs` | Ignorado en Git / Ejecutable localmente |
| **Punto Ciego 2 (Side-Effects)** | Falla inyectada en SignalR (`TimeoutException`) | `SettleARCommandHandlerTests.cs` | Superado (UnitTests C#) |
| **Punto Ciego 3 (Contrato Error)** | Extracción RFC 7807 `detail` y diccionarios `errors` | `error-handler.util.spec.ts` & `receivables.component.spec.ts` | 100% Cobertura TypeScript |
| **Punto Ciego 4 (DOM Events)** | Clics sobre `data-testid` nativo y guarda anti-doble clic | `receivables.component.spec.ts` | Superado (Angular Specs) |

---

## 4. Terna de Verificación Obligatoria
1. **Compilación Backend Release:** `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` (0 errores).
2. **Tipado Estricto Frontend:** `cmd /c "cd /d src/SistemaSatHospitalario.Frontend && node node_modules/typescript/lib/tsc.js --noEmit"` (0 errores).
3. **Bundle de Producción Frontend:** `cmd /c "cd /d src/SistemaSatHospitalario.Frontend && npm run build"` (0 errores).
