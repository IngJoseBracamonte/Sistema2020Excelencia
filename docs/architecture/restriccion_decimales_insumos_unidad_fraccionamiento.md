# Restricción de Decimales en Insumos por Unidad y Control de Fraccionamiento

## Executive Summary
Se ha implementado una arquitectura integral de extremo a extremo (.NET 9 + Angular 19+) para restringir el ingreso de cantidades decimales en insumos y servicios clínicos cuya unidad de medida sea indivisible (ej. `UNIDAD`, `UND`, `UD`, `PZA`, `PIEZA`, `CAJA`, `AMPOLLA`). El sistema garantiza que únicamente insumos de volumen o masa fraccionables (ej. `ML`, `L`, `MG`, `G`, `KG`) permitan valores decimales, bloqueando teclas separadoras (`.`, `,`) en la interfaz de usuario, redondeando sanitizaciones de copiado y validando la invariante del dominio tanto en Application (`CargarServicioACuentaCommandHandler`) como en el catálogo unificado (`GetUnifiedCatalogQueryHandler`).

## Architectural Blueprint

```mermaid
flowchart TD
    subgraph UI ["Frontend Angular 19+ (Signals)"]
        UI_Cat["Catálogo / Búsqueda"] --> UI_Step["StepQuantityComponent"]
        UI_Step -- "isFractionable == false" --> UI_Input["Input Cantidad (type=number)<br/>[step]='1' [min]='1'<br/>onKeyDown: Bloqueo de '.' y ','<br/>Badge: Dosis Entera (Sin Decimales)"]
        UI_Step -- "isFractionable == true" --> UI_Input_Frac["Input Cantidad (type=number)<br/>[step]='0.01' [min]='0.01'<br/>Badge: Fraccionable"]
        UI_Input --> UI_Cart["NursingCartComponent / addCurrentItemToCart<br/>Sanitización Math.round() si es entero"]
    end

    subgraph API ["Backend .NET 9 WebAPI & Application"]
        UI_Cart --> API_Masivo["POST /api/Billing/CargarServiciosMasivo"]
        API_Masivo --> CMD_Single["CargarServicioACuentaCommand"]
        CMD_Single --> VAL_Dom["Validación de Invariante de Dominio:<br/>Si es Unidad Entera y Cantidad % 1 != 0<br/>=> InvalidOperationException"]
        VAL_Dom --> DOM_Stock["StockSede.RegistrarMovimientoStock<br/>(-Math.Abs(cant), permiteFraccionamiento)"]
    end

    subgraph DB ["Persistencia & Catálogo Maestro (3FN)"]
        CAT_Query["GetUnifiedCatalogQueryHandler"] --> DTO_Item["CatalogItemDto.PermiteFraccionamiento = false<br/>(si UnidadMedidaConstants.EsUnidadEntera)"]
        DTO_Item --> UI_Cat
        SEED_UM["UnidadesMedida (Seed EF Core)"] --> UM_Entity["UNIDAD: esFraccionable = false"]
    end
```

## Core Technical Implementation

### 1. Dominio y Constantes (.NET 9)
En `UnidadMedidaConstants.cs`:
```csharp
/// <summary>Indica si el texto de la unidad corresponde a una unidad entera indivisible (UNIDAD, UND, PIEZA, etc.).</summary>
public static bool EsUnidadEntera(string? unidadMedida)
{
    if (string.IsNullOrWhiteSpace(unidadMedida)) return false;
    return ParseToEnum(unidadMedida) == Enums.UnidadMedidaEnum.UNIDAD;
}

/// <summary>Indica si el enum de unidad corresponde a UNIDAD indivisible.</summary>
public static bool EsUnidadEntera(Enums.UnidadMedidaEnum unidad) => unidad == Enums.UnidadMedidaEnum.UNIDAD;
```

En la entidad `Insumo.cs`:
```csharp
public Insumo(string codigo, string nombre, decimal stockActual, UnidadMedidaEnum unidadMedidaBase, decimal costoUnitarioBaseUSD, bool permiteFraccionamiento = true)
{
    // ...
    PermiteFraccionamiento = unidadMedidaBase != UnidadMedidaEnum.UNIDAD && permiteFraccionamiento;
    // ...
}
```

En `SatHospitalarioDbContext.cs`:
```csharp
new UnidadMedidaCatalogo(UnidadMedidaConstants.UnidadId, "UNIDAD", "Unidad", "UND", esFraccionable: false, activo: true),
```

### 2. Detección y Proyección Dinámica en Catálogo Unificado
En `GetUnifiedCatalogQueryHandler.cs`, tanto para `ServiciosClinicos` como para `Insumos` directos:
```csharp
PermiteFraccionamiento = s.PermiteFraccionamiento && !UnidadMedidaConstants.EsUnidadEntera(s.UnidadMedida);
```
Esto resuelve de raíz la visualización para todos los insumos históricos ya persistidos sin requerir migraciones de datos destructivas.

### 3. Validación de Invariante en Comando de Facturación
En `CargarServicioACuentaCommand.cs`:
```csharp
bool esUnidadEntera = false;
if (baseService != null)
{
    esUnidadEntera = !baseService.PermiteFraccionamiento || UnidadMedidaConstants.EsUnidadEntera(baseService.UnidadMedida);
}
else if (Guid.TryParse(request.ServicioId, out var parsedGuid))
{
    var insumoDirecto = await _context.Insumos.AsNoTracking().FirstOrDefaultAsync(i => i.Id == parsedGuid, cancellationToken);
    if (insumoDirecto != null)
    {
        esUnidadEntera = !insumoDirecto.PermiteFraccionamiento || insumoDirecto.UnidadMedidaId == UnidadMedidaConstants.UnidadId;
    }
}

if (esUnidadEntera && !esConsulta && !esLab && !esRx)
{
    if (request.Cantidad % 1m != 0)
    {
        throw new InvalidOperationException($"El ítem '{request.Descripcion}' se dispensa por unidad entera y no permite cantidades decimales ({request.Cantidad}). Ingrese un número entero.");
    }
    finalCantidad = Math.Max(1m, Math.Round(finalCantidad));
}
```

### 4. Componente de UI Reactivo (`StepQuantityComponent`)
En `src/app/features/enfermeria/components/step-panels/step-quantity.component.ts`:
- **Propiedad reactiva `isFractionable`**:
  Evalúa si `permiteFraccionamiento` es verdadero y si `unitLabel` no pertenece al conjunto de unidades enteras (`UNIDAD`, `UND`, `UD`, `PZA`, etc.).
- **Bloqueo de teclado en tiempo real (`onKeyDown`)**:
  Previene el tecleo de caracteres separadores (`.`, `,`, `e`, `+`, `-`) en ítems indivisibles.
- **Sanitización de entrada (`onInputChange`)**:
  Convierte valores numéricos flotantes a enteros (`Math.max(1, Math.round(num))`).
- **Botones de incremento y decremento**:
  Paso atómico de `1` para artículos enteros y de `0.1` para fraccionables.
- **Feedback visual explícito**:
  Badges diferenciados en el encabezado de carga: `Dosis Entera (Sin Decimales)` vs `Fraccionable`.
- **Accesibilidad WCAG 2.1 AA**:
  Etiquetado semántico con `aria-label="Cantidad de carga de insumo o servicio"` y asociación explícita de `for="fastChargeQuantityInput"`.

## Pruebas Unitarias de Respaldo

1. **Backend (`InsumoPermiteFraccionamientoTests.cs`)**:
   - `Insumo_CreatedWithUnidad_ShouldForcePermiteFraccionamientoFalse`
   - `Insumo_CreatedWithMlOrMg_ShouldPreservePermiteFraccionamientoTrue`
   - `UnidadMedidaConstants_EsUnidadEntera_ShouldIdentifyUnitTokensCorrectly`
   - `GetUnifiedCatalog_ShouldSetPermiteFraccionamientoFalse_WhenInsumoIsPorUnidad`
   - `GetUnifiedCatalog_ShouldSetPermiteFraccionamientoFalse_WhenServicioClinicoIsPorUnidad`
   - `CargarServicioACuenta_ShouldThrow_WhenInsumoIsPorUnidadAndQuantityHasDecimals`
2. **Frontend (`step-quantity.component.spec.ts`)**:
   - `isFractionable` evalúa falso ante `UNIDAD` / `UND` / `UD`.
   - `onKeyDown` ejecuta `preventDefault()` ante teclas `.` y `,`.
   - `onInputChange` redondea valores decimales a enteros.
   - `increment` y `decrement` operan con saltos de `1` para unidades indivisibles.

## Validación de la Terna de Compilación
1. Backend: `dotnet build -c Release` (0 errores, 0 advertencias, 229/229 tests superados).
2. Frontend TypeScript: `node tsc.js --noEmit` y `tsc --project tsconfig.spec.json --noEmit` (0 errores).
3. Frontend Bundle: `npm run build` (0 errores de empaquetado, 153/153 pruebas unitarias Karma/Jasmine superadas).
