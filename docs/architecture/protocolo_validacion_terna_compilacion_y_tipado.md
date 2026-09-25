# Protocolo Obligatorio: Terna de Validación de Compilación, Tipado Estricto y Resiliencia Multidivisa

## 1. Justificación y Lecciones Aprendidas

### 1.1 El Problema de Confiar Únicamente en `ng build`
`ng build` (o `npm run build`) en Angular 19+ empaqueta exclusivamente el bundle de la aplicación a partir de `main.ts`. Durante este proceso:
- Los archivos de pruebas unitarias (`*.spec.ts`), configuraciones auxiliares (`playwright*.config.ts`) y utilidades de testing (`e2e/`, `e2e-db-tests/`) son **excluidos del bundle**.
- Como consecuencia, una compilación de `npm run build` puede reportar código de salida `0` (éxito) mientras el IDE del desarrollador muestra subrayados rojos, importaciones rotas o firmas de métodos desalineadas en las pruebas unitarias.

### 1.2 La Solución: Terna de Validación Obligatoria
Para asegurar que ningún cambio rompa el IDE ni las pruebas:

1. **Backend (.NET 9 WebAPI en Release)**:
   ```bash
   dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release
   ```
   *Criterio de aceptación:* 0 Advertencias, 0 Errores.

2. **Frontend Tipado Estricto (`tsc --noEmit`)**:
   ```bash
   node node_modules/typescript/lib/tsc.js --noEmit
   ```
   *Criterio de aceptación:* 0 errores en todo el árbol (componentes, servicios, modelos y `*.spec.ts`).

3. **Frontend Bundle de Producción Angular**:
   ```bash
   npm run build
   ```
   *Criterio de aceptación:* Bundle generado exitosamente sin fallos de empaquetado.

---

## 2. Estándar de Formularios Financieros y Pagos Multidivisa

1. **Base Contable Inmutable en USD**:
   - Persistencia y operaciones contables siempre en Dólares ($ USD).
   - Pagos en Bolívares (Bs.) se proyectan dinámicamente mediante `Monto USD = Monto Bs / Tasa`.

2. **Sanitización Decimal Tolerante (`parseNumeric`)**:
   - Soporte universal de coma (`,`) y punto (`.`) en inputs monetarios.
   - Prevención de valores `NaN` o `null` causados por locales hispanos en navegadores Chromium.

3. **Tolerancia de Centavos Flotantes ($\le 0.005$)**:
   - Al amortizar o liquidar pasivos, si el saldo residual es $\le \$0.005$, la orden se transiciona automáticamente a estado `"Pagado"`.

4. **Feedback Visible Dentro del Modal**:
   - Todo mensaje de validación o error HTTP 400/500 debe renderizarse **dentro del modal activo**, nunca oculto detrás del backdrop oscuro `z-50`.
