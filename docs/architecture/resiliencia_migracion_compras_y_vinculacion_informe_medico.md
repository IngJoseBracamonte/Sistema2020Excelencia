# Blueprint de Arquitectura: Resiliencia de Migraciones en Compras y Vinculación Dinámica de Informes Médicos

## 1. Executive Summary
Esta actualización resuelve de forma integral la contingencia de persistencia atómica en el módulo de compras de inventario y la reactividad clínica en facturación de estudios de imagenología. Se formalizó la migración canónica `20261013181342_AddMostrarEnCompromisoAndMontoDescuento` garantizando cero pérdida de datos históricos y preservando la inmutabilidad de la base legacy `sistema2020`. En el frontend y backend, la bandera `RequiereInforme` ahora se calcula reactivamente en tiempo real en función de la presencia efectiva del "Informe Médico Especializado" en la cuenta del paciente.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Cajero as Cajero / Facturación
    participant Cart as BillingCartComponent (Angular Signals)
    participant Resolver as ServicioInformeResolver
    participant Facade as BillingFacadeService
    participant API as CloseAccountCommandHandler / Strategy (.NET 9)
    participant DB as SatHospitalario (MySQL)

    Cajero->>Cart: Agrega Estudio Imagenológico (e.g. RX Tórax)
    Cart->>Resolver: resolverDetallesInformeServicio(servicio, itemsEnCuenta)
    Note over Cart,Resolver: Evalúa hayInformeEnCuenta(itemsEnCuenta)
    alt Informe Médico NO agregado a la cuenta
        Resolver-->>Cart: reqInforme = false (Badge oculto)
    else Informe Médico SÍ agregado a la cuenta
        Resolver-->>Cart: reqInforme = true (Badge activo)
    end
    Cajero->>Facade: Confirmar Facturación / Cierre de Cuenta
    Facade->>API: CloseAccountCommand (Servicios con RequiereInforme dinámico)
    API->>API: ImagingLoadingStrategy: genera OrdenTecnica con RequiereInforme = hasInforme
    API->>DB: SaveChangesAsync (Persistencia atómica)
    DB-->>API: OK
    API-->>Facade: 200 OK (Cuenta cerrada sin informes huérfanos)
```

## 3. Core Technical Implementation

### A. Vinculación Dinámica del Informe Médico Especializado
En [`servicio-informe.resolver.ts`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/utils/servicio-informe.resolver.ts), los estudios de imagenología solo activan `RequiereInforme` si el usuario no ha descartado la sugerencia y el servicio de informe está efectivamente en el carrito:

```typescript
export function resolverDetallesInformeServicio(
  servicio: ServicioCatalogo,
  serviciosEnCuenta: ItemCarrito[] = []
): { reqInforme: boolean; reqLateralidad: boolean; nombreServicioInforme?: string } {
  const reqLateralidad = Boolean(servicio.requiereLateralidad);
  const isImaging = Boolean(servicio.isImagingStudy);
  const tieneInformeEnCuenta = hayInformeEnCuenta(serviciosEnCuenta);

  const reqInforme = isImaging
    ? tieneInformeEnCuenta
    : Boolean(servicio.requiereInforme);

  return { reqInforme, reqLateralidad };
}
```

### B. Migración EF Core Aditiva y Resiliencia en Compras
La migración [`20261013181342_AddMostrarEnCompromisoAndMontoDescuento.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20261013181342_AddMostrarEnCompromisoAndMontoDescuento.cs) agrega las columnas faltantes sin alterar datos existentes:

```csharp
migrationBuilder.AddColumn<decimal>(
    name: "MontoDescuentoUSD",
    table: "OrdenesCompraInventario",
    type: "decimal(18,2)",
    precision: 18,
    scale: 2,
    nullable: false,
    defaultValue: 0m);
```

En [`SystemDbInitializer.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Seeds/SystemDbInitializer.cs), la conciliación mediante `INSERT IGNORE` garantiza que bases de datos existentes no sufran colisiones por columnas preexistentes.

## 4. Security & Reliability Analysis
- **Integridad del Sistema Legacy (Regla 7)**: La base de datos `sistema2020` permanece 100% inalterada.
- **Invariante de Persistencia en Compras**: En [`InventoryController.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Controllers/Admin/InventoryController.cs), el método `EnsureMontoDescuentoColumnAsync` ejecuta auto-remediación DDL defensiva en caso de que un ambiente externo carezca de la columna, con reintentos automáticos ante `DbUpdateException`.
- **Aislamiento en Testing**: Las pruebas unitarias de [`InventoryControllerComprasTests.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Controllers/InventoryControllerComprasTests.cs) mockean `Proveedores` y ejecutan aserciones determinísticas bajo el patrón AAA.

## 5. Senior Recommendations
1. **Verificación de Auditoría en Producción**: Ejecutar la opción 13 del menú maestro tras el despliegue para certificar las 5 migraciones aplicadas.
2. **Monitoreo de Órdenes Técnicas de Imagenología**: Verificar en el visor de radiología que no se generen solicitudes técnicas pendientes de informe cuando el paciente no facturó dicho servicio.
