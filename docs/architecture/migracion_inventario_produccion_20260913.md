# Memoria Técnica: Migración de Inventario por Sedes (Producción -> Localhost)

## 1. Contexto y Objetivos
El 13 de septiembre de 2026 se suministró un dump completo de la base de datos de producción (`docs/automations/Dump20260913`). Dicha base de datos operaba con una estructura previa a la normalización estricta en Tercera Forma Normal (3FN), careciendo de llaves foráneas para categorías y manejando valores de kárdex y estados mediante cadenas de texto libre (`varchar`).

Por su parte, la base de datos instalada en `localhost` (`sathospitalario`) poseía el esquema moderno migrado (.NET 9 WebAPI / EF Core), pero contenía datos sintéticos inflados (> 59.000 unidades de insumos por sede) generados por pruebas automatizadas E2E.

El objetivo de esta intervención fue **extraer, transformar y migrar el inventario real por sedes desde producción hacia localhost**, asegurando:
1. Conformidad total con el modelo relacional 3FN y tipado estricto.
2. Recuperación de insumos productivos omitidos.
3. Restauración de las existencias físicas auditadas por sede.
4. Integración del historial de kárdex (`movimientosinsumo`), pedidos inter-sede (`pedidosintersede`) y transferencias (`transferenciasreposicionstock`).

---

## 2. Transformaciones y Reglas ETL Aplicadas

### A. Catálogo de Insumos (`insumos`)
- **Recuperación de Insumos con Apóstrofe**: Se identificaron 3 insumos de producción con códigos alfanuméricos que contienen comillas simples (`0101234567890128MED'L`, `...MED'M`, `...MED'XL` - Guantes Descartables Medcare tallas L, M y XL). Estos insumos fueron insertados con su Clave Primaria original, asociados a `UnidadMedidaId = 1` y clasificados con la FK `CategoriaInsumoId = '50000000-0000-0000-0000-000000000002'` (Descartable).
- **Mapeo Categoria (varchar) -> CategoriaInsumoId (Guid FK)**:
  - `Medicamento` $\rightarrow$ `50000000-0000-0000-0000-000000000001`
  - `Descartable` $\rightarrow$ `50000000-0000-0000-0000-000000000002`
  - `Material Médico` $\rightarrow$ `50000000-0000-0000-0000-000000000003`
  - `Reactivo` $\rightarrow$ `50000000-0000-0000-0000-000000000004`
  - `Material Quirúrgico` $\rightarrow$ `50000000-0000-0000-0000-000000000005`
  - `Otro` $\rightarrow$ `50000000-0000-0000-0000-000000000006`

### B. Existencias por Sede (`stockssede`)
- Se purgó el stock sintético de las 5 sedes fijas hospitalarias:
  - `10000000-0000-0000-0000-000000000001` (Almacén Principal / Farmacia Central)
  - `10000000-0000-0000-0000-000000000002` (Depósito Emergencia)
  - `10000000-0000-0000-0000-000000000003` (Depósito Hospitalización)
  - `10000000-0000-0000-0000-000000000004` (Depósito UCI)
  - `10000000-0000-0000-0000-000000000005` (Quirófano / Pabellón Central)
- Se migraron los **94 registros exactos** de producción:
  - **Almacén Principal**: 90 ítems (22 con stock positivo, 68 con stock 0), totalizando **7.854,0000 unidades**.
  - **Depósito Emergencia**: 3 ítems (Compresa Sumedib: 1, Solución 0.9%: 6, Guantes #7.5: 10), totalizando **17,0000 unidades**.
  - **Depósito Hospitalización**: 1 ítem (Código Prueba: 1), totalizando **1,0000 unidad**.
  - **UCI y Quirófano**: 0 unidades (operación de consumo en tránsito / kits quirúrgicos según reglas 3 y 4 de negocio).

### C. Kárdex de Movimientos (`movimientosinsumo`)
Se migraron los 36 movimientos históricos de auditoría transformando los tipos textuales al enum de dominio `TipoMovimientoInsumo` (.NET 9):
- `Ingreso` / `'1'` $\rightarrow$ `1` (Ingreso) [25 registros]
- `Descarte` / `'2'` $\rightarrow$ `2` (Descarte) [1 registro]
- `Consumo` / `'3'` $\rightarrow$ `3` (Consumo) [1 registro]
- `TransferenciaEntrada` / `'5'` $\rightarrow$ `5` (TransferenciaEntrada) [4 registros]
- `TransferenciaSalida` / `'6'` $\rightarrow$ `6` (TransferenciaSalida) [5 registros]
- Mapeo de identidad: `UsuarioIdentityId = '08df05e5-f91c-4eaa-8978-3a9541961961'` y `UsuarioId = 'admin'`.

### D. Requisiciones Inter-Sede (`pedidosintersede` y `detalles`)
- Se migraron los 5 pedidos productivos (`PED-2026-0001` a `PED-2026-0005`) eliminando previamente colisiones con correlativos de prueba.
- En la tabla de detalles se pobló el nuevo campo de control de supervisión: `CantidadAprobada = CantidadDespachada`.
- Mapeo de autor: `UsuarioCreadorId = '08df05e5-f91c-4eaa-8978-3a9541961961'`.

### E. Transferencias Operativas (`transferenciasreposicionstock`)
Se migraron las 2 transferencias operativas de reposición registradas en producción hacia `sathospitalario`, enlazando la FK `UsuarioIdentityId`.

---

## 3. Purga Exhaustiva de Datos de Prueba (Limpieza de Localhost)
Posterior a la migración inicial, se procedió a purgar toda la data sintética generada por pruebas E2E en localhost, asegurando que la base de datos local quede como espejo fiel de producción:
1. **Sedes**: Se eliminaron las 11 sedes temporales/sintéticas (`E2ES...`, `AreaPrueba`), manteniendo estrictamente las 5 sedes oficiales del hospital.
2. **Áreas Clínicas**: Se eliminaron las 10 áreas clínicas de prueba asociadas a las sedes E2E.
3. **Insumos**: Se eliminaron los 35 insumos sintéticos (`INS-01` a `INS-06`, `INS-E2E-TEST`, `INS-TEST-DIRECT`, etc.), conservando exactamente los **90 insumos productivos**.
4. **Pedidos Inter-Sede**: Se eliminaron los 51 pedidos sintéticos creados por pruebas, manteniendo exclusivamente los **5 pedidos reales** (`PED-2026-0001` a `PED-2026-0005`).
5. **Kárdex**: Se eliminaron los 339 movimientos sintéticos, manteniendo exclusivamente los **36 movimientos históricos de producción**.
6. **Existencias en Stock**: Se eliminaron todos los stocks residuales de insumos y sedes de prueba, manteniendo los 90 insumos en Almacén Principal (22 con stock > 0, 68 en 0).

---

## 4. Verificación de Integridad Final (100% Producción Limpio)
| Métrica / Consulta | Valor Producción | Valor Actual en Localhost | Estado |
| :--- | :--- | :--- | :--- |
| **Sedes Oficiales** | 5 sedes | 5 sedes | Conforme |
| **Áreas Clínicas de Prueba** | 0 | 0 | Conforme |
| **Insumos Totales** | 90 ítems | 90 ítems | Conforme |
| **Insumos Sintéticos (`INS-*`)** | 0 ítems | 0 ítems | Conforme |
| **Insumos Medcare Recuperados** | 3 ítems | 3 ítems | Conforme |
| **Stock Almacén Principal** | 7.854,0000 | 7.854,0000 | Conforme |
| **Stock Emergencia** | 17,0000 | 17,0000 | Conforme |
| **Stock Hospitalización** | 1,0000 | 1,0000 | Conforme |
| **Stock UCI** | 0,0000 | 0,0000 | Conforme |
| **Stock Quirófano** | 0,0000 | 0,0000 | Conforme |
| **Movimientos Kárdex Migrados** | 36 registros | 36 registros | Conforme |
| **Pedidos Inter-Sede Migrados** | 5 pedidos | 5 pedidos | Conforme |
| **Transferencias Migradas** | 2 registros | 2 registros | Conforme |

Los scripts correspondientes se encuentran versionados en:
- `docs/architecture/ETL_Migracion_Inventario_Produccion_20260913.sql` (ETL de inserción/sincronización productiva).
- `docs/architecture/Purgar_Data_Prueba_20260913.sql` (Script de purga de entidades sintéticas y de prueba).

