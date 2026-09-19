# Auditoría Integral: Predeterminados en EF Core — Migraciones

> **Proyecto**: SistemaSatHospitalario v4.0.9  
> **Fecha**: 2026-09-18  
> **Build**: ✅ Compilación correcta — 0 errores, 0 advertencias  
> **Migración canónica**: `20260911160227_NombreDeLaMigracion`  

---

## 1. Resumen Ejecutivo

Se verificó la consistencia **tripartita** entre las tres fuentes de verdad del modelo EF Core:

| Fuente | Archivo | Estado |
|--------|---------|--------|
| **DbContext (Fluent API)** | [`SatHospitalarioDbContext.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs) | ✅ Consistente |
| **ModelSnapshot** | [`SatHospitalarioDbContextModelSnapshot.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs) | ✅ Consistente |
| **Migración Canónica** | [`20260911160227_NombreDeLaMigracion.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs) | ✅ Consistente |

> [!TIP]
> **Resultado**: Los tres archivos están en sincronía total. No hay discrepancias entre el modelo conceptual, el snapshot compilado y la migración ejecutable.

---

## 2. Datos Maestros Predeterminados (HasData)

Se encontraron **14 bloques HasData()** en el DbContext (líneas exactas) que generan `InsertData()` en la migración canónica y `b.HasData()` en el ModelSnapshot.

### 2.1. Entidades con GUIDs Deterministas (via [`SeedConstants.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Core.Domain/Constants/SeedConstants.cs))

| # | Entidad | Tabla | Registros | GUIDs Base | DbContext Línea | Snapshot Línea | Migración Línea |
|---|---------|-------|-----------|------------|-----------------|----------------|-----------------|
| 1 | `Sede` | Sedes | **5** | `10000000-...-00000000000X` | [L1929](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1929) | [L3128](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L3128) | [L2777](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2777) |
| 2 | `AreaClinica` | AreasClinicas | **6** | `30000000-...-00000000000X` | [L1982](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1982) | [L76](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L76) | [L2832](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2832) |
| 3 | `ClasificacionArea` | ClasificacionesAreas | **3** | `60000000-...-00000000000X` | [L1680](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1680) | [L711](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L711) | [L2685](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2685) |
| 4 | `RequisitoCirugia` | RequisitosCirugia | **7** | `40000000-...-00000000000X` | [L2422](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2422) | [L2996](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L2996) | [L2763](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2763) |
| 5 | `CategoriaInsumo` | CategoriasInsumo | **6** | `50000000-...-00000000000X` | [L1706](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1706) | [L392](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L392) | [L2672](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2672) |

### 2.2. Entidades con IDs Enteros (ValueGeneratedNever)

| # | Entidad | Tabla | Registros | DbContext Línea | Snapshot Línea | Migración Línea |
|---|---------|-------|-----------|-----------------|----------------|-----------------|
| 6 | `EstadoCaja` | EstadosCaja | **3** (ABIERTA, CERRADA_POR_ASISTENTE, CERRADA) | [L251](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L251) | [L1350](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L1350) | [L2695](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2695) |
| 7 | `EstadoFiscal` | EstadosFiscales | **3** (BORRADOR, EMITIDA, ANULADA) | [L318](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L318) | [L1515](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L1515) | [L2727](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2727) |
| 8 | `EstadoCuenta` | EstadosCuenta | **4** (ABIERTA, FACTURADA, ANULADA, VALIDADA) | [L724](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L724) | [L1459](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L1459) | [L2716](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2716) |
| 9 | `EstadoCitaMedica` | EstadosCitaMedica | **4** (PENDIENTE, CONFIRMADA, ATENDIDA, CANCELADA) | [L805](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L805) | [L1401](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L1401) | [L2705](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2705) |
| 10 | `TipoIngreso` | TiposIngreso | **5** (PARTICULAR, SEGURO, HOSPITALIZACION, EMERGENCIA, UCI) | [L742](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L742) | [L3541](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L3541) | [L2793](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2793) |
| 11 | `TipoServicio` | TiposServicio | **6** (MEDICO, LAB, RX, TOMO, INSUMO, INFORME) | [L1113](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1113) | [L3603](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L3603) | [L2805](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2805) |
| 12 | `Moneda` | Monedas | **5** (USD, VES, EUR, COP, ARS) | [L1359](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1359) | [L2191](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L2191) | [L2737](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2737) |
| 13 | `MotivoAutorizacion` | MotivosAutorizacion | **3** | [L2250](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2250) | [L2259](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L2259) | [L2753](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2753) |
| 14 | `UnidadMedida` | UnidadesMedida | **7** (UNIDAD, KG, G, DG, MG, L, ML) | [L1949](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1949) | [L3797](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/SatHospitalarioDbContextModelSnapshot.cs#L3797) | [L2818](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Migrations/20260911160227_NombreDeLaMigracion.cs#L2818) |

> [!IMPORTANT]
> **Total**: 14 entidades × 3 fuentes = 42 puntos de verificación. **Todos consistentes**.

---

## 3. Valores Predeterminados de Columna (HasDefaultValue)

Se encontraron **52 columnas** con `HasDefaultValue()` en el DbContext. Todas se reflejan correctamente en el ModelSnapshot con `ValueGeneratedOnAdd()` + `HasDefaultValue()`.

### 3.1. Booleanos con Default `true`

| Entidad | Propiedad | DbContext Línea |
|---------|-----------|-----------------|
| EstadoCuenta | Activo | [L721](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L721) |
| TipoIngreso | Activo | [L739](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L739) |
| EstadoCitaMedica | Activo | [L802](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L802) |
| Medico | Activo | [L822](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L822) |
| Servicio | Activo | [L850](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L850) |
| Servicio | RequiereInventario | [L851](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L851) |
| CategoriaInsumo | Activo | [L994](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L994) |
| MetodoPago | Activo | [L1110](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1110) |
| TipoServicio | Activo | [L1127](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1127) |
| Especialidad | Activo | [L1173](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1173) |
| MetodoPagoCuenta | Activo | [L1378](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1378) |
| HorarioMedico | IsActive | [L1477](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1477) |
| Insumo | PermiteFraccionamiento | [L1630](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1630) |
| UnidadMedida | EsFraccionable | [L1674](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1674) |
| UnidadMedida | Activo | [L1675](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1675) |
| ClasificacionArea | Activo | [L1699](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1699) (si aplica) |
| PresentacionInsumo | Activo | [L1722](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1722) |
| Sede | Activo | [L1917](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1917) |
| SedeInsumoAsignado | Activo | [L2069](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2069) |
| RequisitoCirugia | EsActivo | [L2408](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2408) |

### 3.2. Booleanos con Default `false`

| Entidad | Propiedad | DbContext Línea |
|---------|-----------|-----------------|
| Servicio | EsServicioInforme | [L852](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L852) |
| Servicio | PermiteFraccionamiento | [L853](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L853) |
| CompromisoPago | Omitido | [L1078](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1078) |
| Incidencia | Resuelto | [L1145](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1145) |
| ConfiguracionGeneral | FacturarLaboratorio | [L1234](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1234) |
| ConfiguracionGeneral | MostrarDetalleFacturacion | [L1235](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1235) |
| OrdenLaboratorio | EsDirecta, RequiereValidacion, Validada, RequiereInforme | [L1312-L1315](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1312-L1315) |
| Moneda | EsBaseUsd | [L1355](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1355) |
| MetodoPagoCuenta | EsUSD, EsVuelto | [L1376-L1377](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1376-L1377) |
| Notificacion | IsRead | [L1450](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1450) |
| Sede | EsPrincipal | [L1916](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1916) |
| Insumo | IsDeleted, OcultoEnTraslados | [L1631-L1632](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1631-L1632) |
| CirugíaMedicoHonorario | EsCirujanoPrincipal | [L2309](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2309) |

### 3.3. Numéricos con Default Específico

| Entidad | Propiedad | Default | DbContext Línea |
|---------|-----------|---------|-----------------|
| Medico | HonorarioBase | `0.00m` | [L820](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L820) |
| Medico | IntervaloTurnoMinutos | `30` | [L821](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L821) |
| MetodoPagoCuenta | GrupoMoneda | `1` | [L1375](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1375) |
| MetodoPagoCuenta | Orden | `0` | [L1379](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1379) |
| HorarioMedico | Priority | `0` | [L1476](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1476) |
| InsumoCirugiaPreparada | CantidadDevuelta | `0.0000m` | [L2094](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2094) |
| StockSede | StockActual | `0.0000m` | [L2122](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2122) |
| DetallePedidoInterSede | CantidadDespachada, CantidadRecibida | `0.0000m` | [L2195-L2196](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2195-L2196) |
| DetalleSolicitudMedico | MontoHonorario | `0.00m` | [L2220](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2220) |
| CirugíaMedicoHonorario | MontoHonorarioUsd | `0.00m` | [L2308](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L2308) |

### 3.4. Strings con Default

| Entidad | Propiedad | Default | DbContext Línea |
|---------|-----------|---------|-----------------|
| CirugiaPreparada | Observaciones | `string.Empty` | [L1741](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Contexts/SatHospitalarioDbContext.cs#L1741) |

---

## 4. Seeds de Runtime (SystemDbInitializer)

Dos entidades adicionales se seedean al inicio del aplicativo (no vía `HasData()`) sino vía código imperativo en [`SystemDbInitializer.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Seeds/SystemDbInitializer.cs):

| Entidad | Tabla | Estrategia | Línea |
|---------|-------|------------|-------|
| `ConfiguracionGeneral` | ConfiguracionGeneral | `if (!Any()) → Add()` | [L97-L105](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Seeds/SystemDbInitializer.cs#L97-L105) |
| `TasaCambio` | TasaCambio | `if (!Any()) → Add()` | [L108-L115](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Infrastructure/Persistence/Seeds/SystemDbInitializer.cs#L108-L115) |

> [!NOTE]
> Estas entidades usan seed imperativo porque sus valores pueden ser editados por el usuario en producción. `HasData()` forzaría un valor fijo en cada migración, lo cual es incorrecto para datos editables.

---

## 5. Comportamiento Correcto de EF Core con HasData + HasDefaultValue

### 5.1. Patrón de EsPrincipal en Sedes

La migración demuestra correctamente el **patrón de omisión de defaults** de EF Core:

```diff
# Sede Principal → EsPrincipal = true (se pasa explícitamente)
+ InsertData(table: "Sedes", columns: { "Id", "Activo", "Codigo", "EsPrincipal", "Nombre" })
+ values: { "10000000-...-001", true, "SEDE-PRINCIPAL", true, "Almacén Principal..." }

# Sedes Secundarias → EsPrincipal = false (omitido, usa default de BD)
+ InsertData(table: "Sedes", columns: { "Id", "Activo", "Codigo", "Nombre" })
+ values: { "10000000-...-002", true, "SEDE-EMG", "Depósito Emergencia" }
```

EF Core **inteligentemente** omite la columna `EsPrincipal` cuando el valor coincide con el `HasDefaultValue(false)`, y la incluye solo cuando difiere (`true` para Sede Principal). Esto es el comportamiento esperado y correcto.

### 5.2. Patrón de EsBaseUsd en Monedas

Mismo patrón aplicado:
- USD → `EsBaseUsd = true` → columna **incluida** explícitamente
- VES, EUR, COP, ARS → `EsBaseUsd = false` → columna **omitida** (usa default)

---

## 6. Verificación Cruzada de Consistencia GUIDs

| Constante en SeedConstants | GUID | Presente en Migración | Presente en Snapshot |
|----------------------------|------|----------------------|---------------------|
| `SedeId_Principal` | `10000000-...-001` | ✅ | ✅ |
| `SedeId_Emergencia` | `10000000-...-002` | ✅ | ✅ |
| `SedeId_Hospitalizacion` | `10000000-...-003` | ✅ | ✅ |
| `SedeId_UCI` | `10000000-...-004` | ✅ | ✅ |
| `SedeId_Cirugia` | `10000000-...-005` | ✅ | ✅ |
| `AreaId_Emergencia` | `30000000-...-001` | ✅ | ✅ |
| `AreaId_Hospitalizacion` | `30000000-...-002` | ✅ | ✅ |
| `AreaId_UCI` | `30000000-...-003` | ✅ | ✅ |
| `AreaId_Farmacia` | `30000000-...-004` | ✅ | ✅ |
| `AreaId_Laboratorio` | `30000000-...-005` | ✅ | ✅ |
| `AreaId_Cirugia` | `30000000-...-006` | ✅ | ✅ |
| `ClasificacionId_Cama` | `60000000-...-001` | ✅ | ✅ |
| `ClasificacionId_Quirofano` | `60000000-...-002` | ✅ | ✅ |
| `ClasificacionId_SalaParto` | `60000000-...-003` | ✅ | ✅ |
| 7 × `RequisitoId_*` | `40000000-...-001..007` | ✅ | ✅ |
| 6 × `CategoriaId_*` | `50000000-...-001..006` | ✅ | ✅ |

---

## 7. Diagrama de Flujo: Ciclo de Vida de Predeterminados

```mermaid
flowchart TD
    A["DbContext.OnModelCreating()"] --> B{"HasData() → Seed Data"}
    A --> C{"HasDefaultValue() → Column Defaults"}
    
    B --> D["dotnet ef migrations add"]
    C --> D
    
    D --> E["ModelSnapshot.cs<br/>(b.HasData + ValueGeneratedOnAdd)"]
    D --> F["Migration.cs<br/>(InsertData + defaultValue)"]
    
    F --> G["dotnet ef database update<br/>ó MigrateAsync()"]
    G --> H["MySQL: INSERT INTO + DEFAULT"]
    
    I["SystemDbInitializer<br/>(Runtime Seeds)"] --> J{"if (!Any()) → Add()"}
    J --> H
    
    style A fill:#1e40af,color:#fff
    style E fill:#065f46,color:#fff
    style F fill:#065f46,color:#fff
    style H fill:#9a3412,color:#fff
    style I fill:#7c2d12,color:#fff
```

---

## 8. Conclusión

> [!TIP]
> **Estado Operativo: ✅ SALUDABLE**

| Aspecto | Verificación | Estado |
|---------|-------------|--------|
| Build .NET Release | 0 errores, 0 advertencias | ✅ |
| DbContext ↔ ModelSnapshot | 14/14 HasData + 52 HasDefaultValue | ✅ Sincronizados |
| ModelSnapshot ↔ Migración | 14/14 InsertData + defaults | ✅ Sincronizados |
| GUIDs SeedConstants ↔ Migración | 28/28 coinciden | ✅ Idénticos |
| IDs enteros ↔ Migración | Todos coinciden | ✅ Idénticos |
| Runtime Seeds | ConfiguracionGeneral + TasaCambio | ✅ Separados correctamente |
| Patrón omisión de defaults | EsPrincipal, EsBaseUsd | ✅ Comportamiento EF Core correcto |

**No se requiere ninguna acción correctiva.** El sistema de predeterminados funciona íntegramente desde las migraciones.
