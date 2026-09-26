# Reglas Mandatorias de Calidad SonarQube & SonarCloud (Sistema Sat Hospitalario)

> **Organización**: `ingjosebracamonte` | **Repositorio**: `IngJoseBracamonte_Sistema2020Excelencia`  
> **Origen**: API oficial de SonarCloud vía MCP / REST integration.  
> **Ámbito de Aplicación**: Obligatorio para todo desarrollo en Backend (.NET 9 C#), Frontend (Angular 19+ TypeScript) y Plantillas HTML (Tailwind CSS).

---

## 1. Reglas de Backend (.NET 9 C#)

### [csharpsquid:S107] Métodos y Constructores con Exceso de Parámetros (Max: 7)
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `FOCUSED (ADAPTABLE)`
- **Regla**: Un método o constructor no debe aceptar más de 7 parámetros.
- **Razón**: Una lista larga de parámetros degrada la legibilidad, incrementa el acoplamiento y propicia errores de asignación ("Brain Overload").
- **Solución Arquitectónica (DDD)**:
  - Encapsular parámetros primitivos cohesivos en un **Value Object** o **Record** inmutable.
  - ❌ **Incorrecto**:
    ```csharp
    public OrdenCompraInventario(string num, DateTime fecha, decimal baseImp, decimal exento, decimal iva, decimal ret, Guid? provId, string obs)
    ```
  - ✅ **Correcto**:
    ```csharp
    public record DesgloseTributario(decimal MontoBaseImponibleUSD, decimal MontoExentoUSD, decimal MontoIvaUSD, decimal PorcentajeRetencionIva);

    public OrdenCompraInventario(string num, DateTime fecha, DesgloseTributario desglose, Guid? provId = null, string? obs = null)
    ```

---

### [csharpsquid:S3236] No Especificar Explícitamente Argumentos de Información de Llamador (`CallerArgumentExpression`)
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `LOGICAL (INTENTIONAL)`
- **Regla**: No pasar manualmente `nameof(variable)` a métodos como `ArgumentException.ThrowIfNullOrWhiteSpace` o `ArgumentOutOfRangeException.ThrowIfNegativeOrZero`.
- **Razón**: En C# 12/.NET 9, estos métodos decoran su segundo argumento con `[CallerArgumentExpression]`. Pasar `nameof(...)` anula la inferencia nativa del compilador y genera redundancia innecesaria.
- ❌ **Incorrecto**:
  ```csharp
  ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura, nameof(numeroFactura));
  ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tasaCambio, nameof(tasaCambio));
  ```
- ✅ **Correcto**:
  ```csharp
  ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura);
  ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tasaCambio);
  ```

---

### [csharpsquid:S112] No Lanzar Excepciones Genéricas o Reservadas
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `COMPLETE (INTENTIONAL)`
- **Regla**: Nunca lanzar `throw new Exception()` o `throw new SystemException()`.
- **Razón**: Oculta la causa raíz y dificulta el manejo de errores selectivo en controladores o middleware.
- ✅ **Correcto**: Usar excepciones de dominio específicas: `InvalidOperationException`, `ArgumentOutOfRangeException`, `ArgumentException` o `KeyNotFoundException`.

---

## 2. Reglas de Frontend (TypeScript / Angular 19+)

### [typescript:S7773] Preferir Métodos Estáticos de `Number` sobre Equivalentes Globales
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CONVENTIONAL (CONSISTENT)`
- **Regla**: Utilizar `Number.isNaN()` y `Number.parseFloat()` en lugar de `isNaN()` y `parseFloat()` globales.
- **Razón**: Las funciones globales realizan coerción implícita de tipos peligrosa (ej. `isNaN(" ") === false`, `isNaN(null) === false`). Los métodos del namespace `Number` son estrictos y seguros (ES2015+).
- ❌ **Incorrecto**:
  ```typescript
  if (isNaN(val)) return 0;
  const num = parseFloat(str);
  ```
- ✅ **Correcto**:
  ```typescript
  if (Number.isNaN(val)) return 0;
  const num = Number.parseFloat(str);
  ```

---

### [typescript:S3358] Prohibición de Operadores Ternarios Anidados
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CLEAR (INTENTIONAL)`
- **Regla**: Nunca anidar operadores ternarios `condition1 ? a : (condition2 ? b : c)`.
- **Razón**: Dificultan la comprensión del flujo lógico y son fuente común de regresiones.
- ❌ **Incorrecto**:
  ```typescript
  const tasa = this.tasaCambioInput() > 0 ? this.tasaCambioInput() : (this.tasaOficial() > 0 ? this.tasaOficial() : 1);
  ```
- ✅ **Correcto**:
  ```typescript
  private calcularTasaEfectiva(): number {
    const tasaInput = this.tasaCambioInput();
    if (tasaInput > 0) return tasaInput;
    const tasaOficial = this.tasaOficial();
    return tasaOficial > 0 ? tasaOficial : 1;
  }
  ```

---

### [typescript:S5906] Usar Aserciones Específicas en Pruebas Unitarias (Jasmine / Jest)
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CLEAR (INTENTIONAL)`
- **Regla**: Usar matchers especializados de tamaño o estado en lugar de aserciones numéricas genéricas.
- ❌ **Incorrecto**:
  ```typescript
  expect(cart.length).toBe(1);
  expect(isValid === true).toBe(true);
  ```
- ✅ **Correcto**:
  ```typescript
  expect(cart).toHaveSize(1);
  expect(isValid).toBeTrue();
  ```

---

## 3. Reglas de Plantillas HTML & Accesibilidad Web (WCAG 2.1 A)

### [Web:InputWithoutLabelCheck] Todo Control de Formulario Debe Estar Etiquetado
- **Severidad**: `MAJOR` | **Tipo**: `BUG / ACCESSIBILITY` | **Clean Code**: `CONVENTIONAL (CONSISTENT)`
- **Regla**: Las etiquetas `<input>`, `<select>` y `<textarea>` deben tener un atributo `id` unívoco asociado con el atributo `for` de su correspondiente `<label>`.
- ❌ **Incorrecto**:
  ```html
  <label class="...">Monto a Abonar</label>
  <input type="text" [ngModel]="montoInput()" ... />
  ```
- ✅ **Correcto**:
  ```html
  <label for="cxpMontoAbonarInput" class="...">Monto a Abonar</label>
  <input id="cxpMontoAbonarInput" type="text" [ngModel]="montoInput()" ... />
  ```

---

### [Web:S6853] Elementos `<label>` Solo Deben Usarse con Controles Interactivos
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL / SEMANTICS` | **Clean Code**: `LOGICAL (INTENTIONAL)`
- **Regla**: La etiqueta `<label>` SOLO debe utilizarse para etiquetar un control de entrada (`input`, `select`, `textarea`). Si se trata de un título de sección, encabezado decorativo o contenedor de botones, debe usarse `<span>` o `<div>`.
- ❌ **Incorrecto**:
  ```html
  <!-- Error: No es un form control -->
  <label class="text-[10px] font-bold">Impuesto al Valor Agregado</label>
  <div class="flex gap-2">
    <button (click)="aplicaIva.set(true)">Con IVA</button>
  </div>
  ```
- ✅ **Correcto**:
  ```html
  <span class="text-[10px] font-bold block">Impuesto al Valor Agregado</span>
  <div class="flex gap-2">
    <button (click)="aplicaIva.set(true)">Con IVA</button>
  </div>
  ```

---

### [Web:S6848] Elementos No Interactivos No Deben Tener Handlers de Clic Huérfanos
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL / ACCESSIBILITY`
- **Regla**: No asignar `(click)` a `<div>`, `<span>` o `<tr>` sin proveer atributos de accesibilidad (`role="button"`, `tabindex="0"`, o preferentemente usando elementos semánticos nativos `<button>`).
- ✅ **Correcto**: Utilizar `<button type="button" (click)="...">` para todas las acciones interactivas.

---

## 4. Checklist Rápido de Calidad Pre-Commit

1. **C# .NET 9**:
   - ¿El constructor tiene $\le 7$ parámetros? (Si no -> `record` / Value Object).
   - ¿Los `ThrowIf*` omiten el `nameof(...)` redundante?
   - ¿Se lanzan excepciones específicas de dominio?
2. **Angular / TypeScript**:
   - ¿Se usa `Number.isNaN()` y `Number.parseFloat()`?
   - ¿Cero ternarios anidados?
   - ¿Aserciones en specs usan `toHaveSize()`, `toBeTrue()`?
3. **HTML**:
   - ¿Cada input/select/textarea tiene `id` y `<label for="...">`?
   - ¿Los encabezados de grupos son `<span>` y no `<label>`?
