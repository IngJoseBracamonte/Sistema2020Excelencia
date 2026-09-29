# Guía de Arquitectura y Seguridad: Content Security Policy (CSP) y Bloqueo de `eval`

## 1. Resumen Ejecutivo (Executive Summary)
Este documento técnico diagnostica y establece la estrategia de mitigación frente a la advertencia y bloqueo de Content Security Policy (CSP): **"Content Security Policy of your site blocks the use of `eval` in JavaScript (script-src Blocked)"**. 

Se confirma que el código fuente propio de **Sistema Sat Hospitalario** (Angular 19+ y .NET 9 WebAPI) **NO** utiliza `eval()`, `new Function()`, ni cadenas de texto dentro de temporizadores (`setTimeout`/`setInterval`). El origen del intento de evaluación dinámica proviene de dependencias de visualización gráfica de terceros (**ApexCharts / ng-apexcharts**) o del motor de mapas de desarrollo/Vite, y se detalla cómo configurar las directivas CSP en Nginx, Netlify y ASP.NET Core manteniendo la máxima protección contra ataques de Cross-Site Scripting (XSS).

---

## 2. Diagnóstico del Error de DevTools

### 2.1 Mensaje Notificado por el Navegador (Chromium / Google Chrome)
```text
Content Security Policy of your site blocks the use of `eval` in JavaScript
The Content Security Policy (CSP) stops the evaluation of arbitrary strings as JavaScript
to make it more difficult for an attacker to inject unauthorized code on your site.

To solve this issue, avoid using eval(), new Function(), setTimeout([string], …)
and setInterval([string], …) for evaluating strings.

If you absolutely must: you can enable string evaluation by adding unsafe-eval as an allowed source in a script-src directive.
⚠️ Allowing string evaluation comes at the risk of inline script injection.

1 directive
Source location: script-src
Status: Blocked
```

### 2.2 Mecanismo Causa-Raíz
1. **Directiva `script-src` Activa**: Cuando el navegador recibe una cabecera HTTP `Content-Security-Policy` o una etiqueta `<meta>` con `script-src` (o heredada de `default-src`), el estándar W3C CSP prohíbe por defecto la conversión de cadenas de texto en código ejecutable.
2. **Disparadores Bloqueados**:
   - Invocación de `eval("código")`.
   - Constructor de funciones dinámicas: `new Function("a", "b", "return a + b")`.
   - Temporizadores con cadenas: `setTimeout("funcion()", 1000)`.
   - Métodos de WebAssembly sin `wasm-unsafe-eval`.
3. **Auditoría en Sistema Sat Hospitalario**:
   - **Código Propio (`src/app/**`)**: Cumple al 100% con CSP estricto. Todos los `setTimeout` utilizan closures y arrow functions tipadas `() => ...` con retardo numérico.
   - **Librería Externa `ApexCharts` (`apexcharts` / `ng-apexcharts`)**: Empleada en `DashboardComponent` y `AdminAnalyticsComponent`. ApexCharts implementa internamente constructores `new Function(...)` para parsing de opciones dinámicas, formatters de tooltips y métricas de renderizado SVG.
   - **Herramientas de Desarrollo (Vite / DevServer)**: En entornos locales, el empaquetador de módulos y la inyección de sourcemaps pueden invocar evaluaciones de contexto.

---

## 3. Estrategias de Remediación

### Estrategia A: Habilitar `'unsafe-eval'` en la Directiva `script-src` (Recomendada para Mantener ApexCharts)
Para permitir que librerías gráficas interactivas como ApexCharts operen sin lanzar alertas en consola, se agrega `'unsafe-eval'` a la directiva `script-src`, manteniendo bloqueado `'unsafe-inline'` para preservar la inmunidad contra inyección de scripts HTML.

#### A.1 Configuración en Nginx (`src/SistemaSatHospitalario.Frontend/nginx.conf`)
```nginx
# Cabecera Content Security Policy con soporte para ApexCharts y WebSockets SignalR
add_header Content-Security-Policy "default-src 'self'; script-src 'self' 'unsafe-eval'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; img-src 'self' data: blob:; connect-src 'self' http://localhost:5000 http://localhost:8080 https://sat-hospitalario-api.onrender.com ws: wss:; frame-ancestors 'none';" always;
```

#### A.2 Configuración en Netlify (`src/SistemaSatHospitalario.Frontend/src/_headers`)
```text
/*
  X-Frame-Options: DENY
  X-Content-Type-Options: nosniff
  X-XSS-Protection: 1; mode=block
  Referrer-Policy: strict-origin-when-cross-origin
  Content-Security-Policy: default-src 'self'; script-src 'self' 'unsafe-eval'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:; img-src 'self' data: blob:; connect-src 'self' https://sat-hospitalario-api.onrender.com ws: wss:; frame-ancestors 'none';
```

#### A.3 Configuración en ASP.NET Core (`MiddlewareExtensions.cs`)
```csharp
context.Response.Headers.Append("Content-Security-Policy", 
    "default-src 'self'; script-src 'self' 'unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self' ws: wss:; frame-ancestors 'none';");
```

---

### Estrategia B: CSP Estricto sin `unsafe-eval` (Zero-Trust Security)
Si los lineamientos de auditoría hospitalaria (e.g. ISO 27001 o auditoría bancaria/médica) exigen eliminar de forma absoluta `'unsafe-eval'`:
1. **Reemplazo de ApexCharts**: Migrar a una librería de visualización 100% compliant con CSP estricto (como `Chart.js` v3+ / `ng2-charts` o gráficos vectoriales SVG nativos de Angular).
2. **Formateadores en ApexCharts**: Si se continúa usando ApexCharts transitoriamente, verificar que ninguna opción de gráficos en `dashboard.component.ts` o `admin-analytics.component.ts` pase strings como funciones (usar siempre referencias a métodos de TypeScript).

---

## 4. Matriz de Validación de Cumplimiento

| Componente | Uso de `eval()` | Estado CSP | Acción Recomendada |
| :--- | :--- | :--- | :--- |
| **Angular Core / Signals** | ❌ No | AOT Compatible | Ninguna (Compliant por diseño) |
| **Controladores / Servicios (.NET 9)** | ❌ No | Backend API | Configurar cabeceras de respuesta uniformes |
| **Lógica de Admisión / Facturación** | ❌ No | 100% Tipado | No requiere intervención |
| **ApexCharts (`ng-apexcharts`)** | ⚠️ Interno | Requiere `'unsafe-eval'` | Incorporar `'unsafe-eval'` en `script-src` de CSP |
| **Dev Server (Vite / Angular CLI)** | ⚠️ Sourcemaps | Entorno Local | Permitido en `development` |

---

## 5. Buenas Prácticas para el Equipo
1. **Nunca invocar `eval()` ni `new Function()`** en servicios, componentes ni utilidades de TypeScript.
2. **Temporizadores Seguros**: Utilizar siempre la sintaxis de callback: `setTimeout(() => this.limpiarMensaje(), 5000);` en lugar de evaluar texto.
3. **Sanitización de Datos**: Continuar utilizando Angular Signals y data binding nativo (`[value]`, `{{ valor }}`), que escapan automáticamente cualquier entrada maliciosa.
