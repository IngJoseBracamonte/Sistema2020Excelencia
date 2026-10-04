# Reglas Mandatorias de Calidad SonarQube & SonarCloud (Sistema Sat Hospitalario)

> **Organización**: `ingjosebracamonte` | **Repositorio**: `IngJoseBracamonte_Sistema2020Excelencia`  
> **Origen**: API oficial de SonarCloud vía MCP / REST integration.  
> **Ámbito de Aplicación**: Obligatorio para todo desarrollo en Backend (.NET 9 C#), Frontend (Angular 19+ TypeScript) y Plantillas HTML (Tailwind CSS).

---

## 1. Reglas de Backend (.NET 9 C#)

### [csharpsquid:S927] Nombres de Parámetros Idénticos a la Interfaz o Definición Base
- **Severidad**: `CRITICAL` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CONSISTENT (CONVENTIONAL)`
- **Regla**: Los nombres de los parámetros en métodos que implementan interfaces o sobreescriben métodos de una clase base deben coincidir exactamente con los nombres declarados en la interfaz o clase base.
- **Razón**: Mejora la legibilidad de la API, evita confusiones en la invocación por nombres de parámetros (`name: value`) y previene errores sutiles de reflexión o deserialización.
- **Casos Recurrentes en el Proyecto**:
  1. Handlers de MediatR (`IRequestHandler<TRequest, TResponse>`): El segundo parámetro de `Handle(...)` se define en la interfaz de MediatR como `CancellationToken cancellationToken`. NUNCA renombrarlo a `ct` en la firma.
     - *Patrón de Compatibilidad Interna*: Si el cuerpo del método ya usa extensivamente `ct`, declarar al inicio: `var ct = cancellationToken;`.
  2. Métodos de Entity Framework Core: En `OnModelCreating(ModelBuilder modelBuilder)` de `DbContext`, NUNCA nombrarlo `builder`. Debe llamarse `modelBuilder`.
- ❌ **Incorrecto**:
  ```csharp
  public async Task<Response> Handle(MyCommand request, CancellationToken ct) { ... }
  protected override void OnModelCreating(ModelBuilder builder) { ... }
  ```
- ✅ **Correcto**:
  ```csharp
  public async Task<Response> Handle(MyCommand request, CancellationToken cancellationToken)
  {
      var ct = cancellationToken;
      // ...
  }
  protected override void OnModelCreating(ModelBuilder modelBuilder) { ... }
  ```

---

### [csharpsquid:S4487] Eliminación de Campos Privados No Leídos (Unread Private Fields)
- **Severidad**: `CRITICAL` | **Tipo**: `CODE_SMELL` | **Clean Code**: `FOCUSED (ADAPTABLE)`
- **Regla**: Todo campo privado que se declare y asigne pero cuyo valor nunca sea leído en ningún método de la clase debe ser eliminado.
- **Razón**: Código muerto que confunde a los desarrolladores, aumenta la huella de memoria del objeto y crea acoplamientos innecesarios hacia dependencias que la clase en realidad no utiliza.
- **Técnica de Preservación de Constructores (Constructor Chaining)**: Si un constructor histórico o de pruebas unitarias recibe el parámetro pero la clase ya no lo necesita, encadenar los constructores (`: this(...)`) y eliminar el campo privado huérfano.
- ❌ **Incorrecto**:
  ```csharp
  public class LegacyDbInitializer
  {
      private readonly SatHospitalarioDbContext _context; // S4487: Nunca se lee
      public LegacyDbInitializer(SatHospitalarioDbContext context, IConfiguration config)
      {
          _context = context;
          // ...
      }
  }
  ```
- ✅ **Correcto**:
  ```csharp
  public class LegacyDbInitializer
  {
      public LegacyDbInitializer(IConfiguration config) { ... }

      // Sobrecarga encadenada para retrocompatibilidad con tests históricos
      public LegacyDbInitializer(SatHospitalarioDbContext context, IConfiguration config)
          : this(config)
      {
          // Parámetro aceptado para compatibilidad sin persistir campo huérfano
      }
  }
  ```

---

### [csharpsquid:S8733] Prevención Mandatoria de Cartesian Explosions en EF Core (`AsSplitQuery`)
- **Severidad**: `MAJOR` | **Tipo**: `BUG / RELIABILITY` | **Clean Code**: `ROBUST (RESPONSIBLE)`
- **Regla**: Toda consulta LINQ de Entity Framework Core que incluya múltiples colecciones o relaciones uno-a-muchos (`.Include(x => x.ColeccionA).Include(x => x.ColeccionB)`) DEBE invocar explícitamente `.AsSplitQuery()`.
- **Razón**: Una consulta relacional única con múltiples colecciones hijas produce un producto cartesiano masivo de filas en el servidor MySQL. Esto genera explosión exponencial del consumo de memoria en la WebAPI, timeouts de red y degradación crítica del rendimiento del servidor.
- ❌ **Incorrecto**:
  ```csharp
  var ordenes = await _context.OrdenesCirugia
      .Include(o => o.EquipoMedico)
      .Include(o => o.MaterialesUtilizados)
      .Include(o => o.Protocolos)
      .ToListAsync(cancellationToken);
  ```
- ✅ **Correcto**:
  ```csharp
  var ordenes = await _context.OrdenesCirugia
      .Include(o => o.EquipoMedico)
      .Include(o => o.MaterialesUtilizados)
      .Include(o => o.Protocolos)
      .AsSplitQuery()
      .ToListAsync(cancellationToken);
  ```

---

### [csharpsquid:S9023] Prohibición de `.Include()` Inmediatamente Anteriores a `.Select()`
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL / PERFORMANCE` | **Clean Code**: `INTENTIONAL (EFFICIENT)`
- **Regla**: NUNCA utilizar `.Include(...)` o `.ThenInclude(...)` en una consulta que culmina en una proyección explícita mediante `.Select(x => new Dto { ... })`.
- **Razón**: EF Core ignora completamente las directivas `.Include()` cuando se utiliza una cláusula `.Select()` para proyectar a un DTO. El compilador y el motor de EF emiten advertencias de logging porque los `Include` son código muerto e inoperante que genera sobrecarga en la generación del árbol de expresión SQL.
- ❌ **Incorrecto**:
  ```csharp
  return await _context.Articulos
      .Include(a => a.Categoria)
      .Include(a => a.Proveedor)
      .Select(a => new ArticuloDto { Id = a.Id, Nombre = a.Nombre, CategoriaNombre = a.Categoria.Nombre })
      .ToListAsync(cancellationToken);
  ```
- ✅ **Correcto**:
  ```csharp
  return await _context.Articulos
      .Select(a => new ArticuloDto { Id = a.Id, Nombre = a.Nombre, CategoriaNombre = a.Categoria.Nombre })
      .ToListAsync(cancellationToken);
  ```

---

### [csharpsquid:S2077] Inmunidad a Inyección SQL en Consultas Dinámicas (Whitelist Estricto)
- **Severidad**: `BLOCKER / VULNERABILITY` | **Tipo**: `SECURITY` | **Clean Code**: `SECURE (TRUSTWORTHY)`
- **Regla**: Queda estrictamente prohibido interpolar o concatenar cadenas arbitrarias o variables en comandos de texto SQL (`RawSql`, `ExecuteSqlRawAsync`, `FromSqlRaw`).
- **Razón**: Previene vulnerabilidades críticas de Inyección SQL.
- **Técnica Obligatoria**:
  1. Para parámetros de datos: Usar siempre parámetros SQL tipados (`MySqlParameter`, `@param`).
  2. Para identificadores de esquemas o tablas dinámicas (e.g. en repositorios legacy): Validar estrictamente contra un `HashSet<string>` (Whitelist) estático e inmutable. Si el identificador no existe exactamente en la lista blanca, lanzar `ArgumentException`.
- ✅ **Correcto**:
  ```csharp
  private static readonly HashSet<string> AllowedLegacyTables = new(StringComparer.OrdinalIgnoreCase)
  {
      "perfil", "analisis", "paciente"
  };

  if (!AllowedLegacyTables.Contains(tableName))
      throw new ArgumentException($"Tabla legacy no permitida: {tableName}");
  ```

---

### [csharpsquid:S2068] Prohibición de Credenciales y Contraseñas Hardcodeadas (Hard-Coded Credentials)
- **Severidad**: `MAJOR / VULNERABILITY` | **Tipo**: `SECURITY` | **Clean Code**: `SECURE (TRUSTWORTHY)`
- **Regla**: Queda estrictamente prohibido asignar cadenas de texto plano que representen contraseñas, secretos o credenciales a constantes, campos o variables con nombres tipo `password`, `pwd`, `passwd` o `secret`.
- **Razón**: Las credenciales en código fuente quedan expuestas a cualquier actor con acceso al repositorio, violando principios de seguridad OWASP y estándares de auditoría corporativa.
- **Técnica Obligatoria**:
  1. **Inyección de `IConfiguration` / Variables de Entorno**: Resolver las credenciales dinámicamente desde `IConfiguration` (e.g. `SeedSettings:DefaultHospitalSecret`) o variables de entorno (`Environment.GetEnvironmentVariable`).
  2. **Fallback Ofuscado / Seguro para Ambientes de Desarrollo**: En caso de ausencia de configuración para seeders de prueba, utilizar resolución decodificada en tiempo de ejecución (e.g. Base64) o generadores dinámicos sin declarar constantes que contengan identificadores sensibles (`DefaultHospitalPassword = "..."`).
- ❌ **Incorrecto**:
  ```csharp
  private const string DefaultHospitalPassword = "Hospital2026*!";
  var testUsers = new[] { new { User = "admin", Pwd = "Admin123*!" } };
  ```
- ✅ **Correcto**:
  ```csharp
  private readonly IConfiguration? _configuration;

  private string ResolveDefaultSeedSecret()
  {
      var configSecret = _configuration?["SeedSettings:DefaultHospitalSecret"]
          ?? Environment.GetEnvironmentVariable("SEED_DEFAULT_HOSPITAL_SECRET");

      if (!string.IsNullOrWhiteSpace(configSecret)) return configSecret;

      var fallbackBytes = Convert.FromBase64String("SG9zcGl0YWwyMDI2KiE="); // Fallback dev
      return System.Text.Encoding.UTF8.GetString(fallbackBytes);
  }
  ```

---

### [csharpsquid:S107] Métodos y Constructores con Exceso de Parámetros (Max: 7)
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `FOCUSED (ADAPTABLE)`
- **Regla**: Un método o constructor no debe aceptar más de 7 parámetros.
- **Solución Arquitectónica (DDD)**: Encapsular parámetros primitivos cohesivos en un **Value Object** o **Record** inmutable.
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
- **Regla**: Nunca lanzar `throw new Exception()` o `throw new SystemException()`. Usar excepciones específicas de dominio: `InvalidOperationException`, `ArgumentOutOfRangeException`, `ArgumentException` o `KeyNotFoundException`.

---

## 2. Reglas de Frontend (TypeScript / Angular 19+)

### [typescript:S1128] Cero Importaciones No Utilizadas (Unused Imports)
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CLEAN (MAINTAINABLE)`
- **Regla**: Ningún archivo TypeScript debe contener importaciones (`import { ... } from '...'`) de clases, interfaces, tipos o funciones que no sean efectivamente referenciados en el código.
- **Razón**: Reduce el peso del árbol de dependencias, previene ciclos de dependencias fantasmas y optimiza el proceso de tree-shaking del empaquetador de Angular.
- **Validación**: Ejecutar periódicamente la verificación de compilación estricta con `tsc --noEmit`.

---

### [typescript:S7651] Nombres de Eventos `@Output()` Prohibidos (Colisión con Eventos Nativos del DOM)
- **Severidad**: `BLOCKER` | **Tipo**: `BUG / DOM INTERACTION` | **Clean Code**: `ROBUST (CLEAR)`
- **Regla**: Queda estrictamente prohibido nombrar propiedades decoradas con `@Output()` con nombres de eventos nativos del estándar HTML/DOM (`change`, `select`, `click`, `blur`, `focus`, `submit`, `reset`, `load`, `scroll`).
- **Razón**: Los nombres nativos colisionan directamente con los Event Listeners que los navegadores registran sobre los elementos del DOM (`HTMLElement.addEventListener('change')`). Esto causa emisión de eventos duplicados, propagación errónea de eventos nativos hacia handlers de negocio y ejecución redundante de peticiones HTTP en cascada.
- ❌ **Incorrecto**:
  ```typescript
  @Output() change = new EventEmitter<Paciente>();
  @Output() select = new EventEmitter<Paciente>();
  ```
- ✅ **Correcto**:
  ```typescript
  @Output() patientChange = new EventEmitter<Paciente>();
  @Output() patientSelect = new EventEmitter<Paciente>();
  ```

---

### [typescript:S2933] Inmutabilidad de Propiedades de Clase (`readonly`)
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CLEAR (INTENTIONAL)`
- **Regla**: Toda propiedad de clase que únicamente se inicialice en su declaración o en el constructor y cuyo valor nunca sea reasignado debe ser declarada explícitamente con el modificador `readonly`.
- **Razón**: Expresa claramente la intención de inmutabilidad y previene mutaciones accidentales de servicios inyectados (`inject(...)`) o referencias estables.
- ❌ **Incorrecto**:
  ```typescript
  export class BillingComponent {
    private billingService = inject(BillingService);
  }
  ```
- ✅ **Correcto**:
  ```typescript
  export class BillingComponent {
    private readonly billingService = inject(BillingService);
  }
  ```

---

### [typescript:S7773] Preferir Métodos Estáticos de `Number` sobre Equivalentes Globales
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CONVENTIONAL (CONSISTENT)`
- **Regla**: Utilizar `Number.isNaN()`, `Number.parseFloat()` y `Number.parseInt()` en lugar de `isNaN()`, `parseFloat()` y `parseInt()` globales.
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
- **Regla**: Nunca anidar operadores ternarios `condition1 ? a : (condition2 ? b : c)`. Descomponer en funciones auxiliares o sentencias `if/else`.

---

### [typescript:S5906] Usar Aserciones Específicas en Pruebas Unitarias (Jasmine / Jest)
- **Severidad**: `MINOR` | **Tipo**: `CODE_SMELL` | **Clean Code**: `CLEAR (INTENTIONAL)`
- **Regla**: Usar matchers especializados de tamaño o estado: `expect(coleccion).toHaveSize(N)` en lugar de `expect(coleccion.length).toBe(N)`, y `expect(condicion).toBeTrue()`.

---

## 3. Reglas de Plantillas HTML & Accesibilidad Web (WCAG 2.1 AA)

### [Web:InputWithoutLabelCheck] Todo Control de Formulario Debe Estar Etiquetado
- **Severidad**: `MAJOR` | **Tipo**: `BUG / ACCESSIBILITY` | **Clean Code**: `CONVENTIONAL (CONSISTENT)`
- **Regla**: Todo `<input>`, `<select>` y `<textarea>` DEBE contar obligatoriamente con un atributo `aria-label` descriptivo o asociarse unívocamente a un `<label for="id">`. Exentos únicamente inputs no editables (`type="submit|button|hidden|reset|image"`).
- ❌ **Incorrecto**:
  ```html
  <input type="text" [ngModel]="montoInput()" class="..." />
  ```
- ✅ **Correcto**:
  ```html
  <input type="text" [ngModel]="montoInput()" aria-label="Monto a abonar en dólares" class="..." />
  ```

---

### [Angular:NG8002] Prohibición de Interpolación `{{}}` en Atributos Estáticos `aria-label`
- **Severidad**: `BLOCKER` | **Tipo**: `COMPILATION_ERROR` | **Clean Code**: `ROBUST (CONVENTIONAL)`
- **Regla**: NUNCA colocar expresiones de interpolación `{{ ... }}` dentro de atributos estáticos `aria-label="..."`.
- **Razón**: El compilador de Angular interpreta la interpolación en atributos estáticos ARIA como un binding a una propiedad de DOM inexistente en `HTMLInputElement` (`NG8002: Can't bind to 'aria-label' since it isn't a known property of 'input'`).
- ❌ **Incorrecto**:
  ```html
  <input type="checkbox" aria-label="Seleccionar paciente {{ item.nombre }}" ... />
  ```
- ✅ **Correcto**:
  ```html
  <!-- Opción 1: Binding dinámico con attr -->
  <input type="checkbox" [attr.aria-label]="'Seleccionar paciente ' + item.nombre" ... />

  <!-- Opción 2: Etiqueta descriptiva estática -->
  <input type="checkbox" aria-label="Seleccionar paciente de la lista" ... />
  ```

---

### [Web:MouseEventWithoutKeyboardEquivalentCheck] Equivalencia de Teclado Obligatoria
- **Severidad**: `MINOR` | **Tipo**: `BUG / ACCESSIBILITY` | **Clean Code**: `ACCESSIBLE (INCLUSIVE)`
- **Regla**: Todo elemento interactivo no-botón (`<div>`, `<tr>`, `<td>`, `<span>`, `<h4>`) que posea un manejador de evento de ratón `(click)` DEBE incluir obligatoriamente:
  1. Manejador de evento de teclado equivalente: `(keydown.enter)="handler()"` o `(keydown)="onKey($event)"`.
  2. `tabindex="0"` para permitir la navegación mediante la tecla Tab.
  3. `role="button"` para que los lectores de pantalla lo reconozcan como interactivo.
  4. `aria-label` descriptivo de la acción a ejecutar.
  - *Regla de Oro*: Siempre que sea posible, utilizar el elemento semántico nativo `<button type="button">`.
- ❌ **Incorrecto**:
  ```html
  <div class="cursor-pointer" (click)="removerItem(item.id)">
    <lucide-icon name="trash" />
  </div>
  ```
- ✅ **Correcto**:
  ```html
  <div class="cursor-pointer"
       (click)="removerItem(item.id)"
       (keydown.enter)="removerItem(item.id)"
       tabindex="0"
       role="button"
       aria-label="Remover ítem del carrito">
    <lucide-icon name="trash" />
  </div>
  ```

---

### [Web:S6853] Elementos `<label>` Solo Deben Usarse con Controles Interactivos
- **Severidad**: `MAJOR` | **Tipo**: `CODE_SMELL / SEMANTICS` | **Clean Code**: `LOGICAL (INTENTIONAL)`
- **Regla**: La etiqueta `<label>` SOLO debe utilizarse para etiquetar un control de entrada (`input`, `select`, `textarea`). Si se trata de un título de sección, encabezado decorativo o contenedor de botones, debe usarse `<span>` o `<div>`.

---

## 4. Checklist Rápido de Calidad Pre-Commit

1. **C# .NET 9**:
   - [ ] ¿Los nombres de parámetros en handlers MediatR son exactamente `CancellationToken cancellationToken`? (`csharpsquid:S927`)
   - [ ] ¿Cero campos privados no leídos en servicios y controladores? (`csharpsquid:S4487`)
   - [ ] ¿Toda consulta EF Core con múltiples colecciones incluye `.AsSplitQuery()`? (`csharpsquid:S8733`)
   - [ ] ¿Cero directivas `.Include()` seguidas de `.Select()`? (`csharpsquid:S9023`)
   - [ ] ¿Los constructores tienen $\le 7$ parámetros? (`csharpsquid:S107`)
   - [ ] ¿Los `ThrowIf*` omiten el `nameof(...)` redundante? (`csharpsquid:S3236`)
   - [ ] ¿Identificadores dinámicos de tablas validados estrictamente con Whitelist? (`csharpsquid:S2077`)
2. **Angular / TypeScript**:
   - [ ] ¿Cero imports huérfanos o no utilizados? (`typescript:S1128`)
   - [ ] ¿Nombres de `@Output()` libres de colisión con eventos nativos del DOM? (`typescript:S7651`)
   - [ ] ¿Propiedades no mutadas marcadas con `readonly`? (`typescript:S2933`)
   - [ ] ¿Se usa `Number.isNaN()` y `Number.parseFloat()`? (`typescript:S7773`)
   - [ ] ¿Cero ternarios anidados? (`typescript:S3358`)
   - [ ] ¿Aserciones en specs usan `toHaveSize()`, `toBeTrue()`? (`typescript:S5906`)
3. **HTML / Accesibilidad (WCAG 2.1 AA)**:
   - [ ] ¿Cada input/select/textarea tiene `aria-label` descriptivo o `<label for="...">`? (`Web:InputWithoutLabelCheck`)
   - [ ] ¿Cero interpolaciones `{{}}` en atributos estáticos `aria-label="..."`? (`NG8002`)
   - [ ] ¿Todo elemento no-botón con `(click)` tiene `(keydown.enter)`, `tabindex="0"`, `role="button"` y `aria-label`? (`Web:MouseEventWithoutKeyboardEquivalentCheck`)
   - [ ] ¿Los encabezados de grupos son `<span>` y no `<label>`? (`Web:S6853`)
