# Arquitectura de Resiliencia: Sincronización de Carrito, Citas Médicas y Órdenes de Imágenes

**Versión:** 1.0  
**Fecha:** 19 de Septiembre de 2026  
**Contexto:** Cierre de Cuentas, Sincronización de Carrito y Formalización de Compromisos de Pago  

---

## 1. Diagnóstico de la Problemática

Durante el proceso de formalización de un Compromiso de Pago o cierre de cuenta desde el carrito de facturación (`billing-cart`), el sistema ejecuta de manera preventiva `sincronizarCarrito()` antes de liquidar la cuenta. En pacientes que contaban con consultas médicas agendadas en el carrito, la operación fallaba con dos excepciones críticas que interrumpían el flujo:

1. **Colisión de Horario Médico (`InvalidOperationException`)**:
   ```text
   System.InvalidOperationException: El médico ya tiene una cita ocupada a las 08:30.
      at SistemaSatHospitalario.Core.Application.Commands.Admision.SyncCarritoCommandHandler.ProcesarCitaMedicaAsync(...)
   ```
   En `SyncCarritoCommandHandler.ProcesarCitaMedicaAsync`, si el médico ya tenía una cita asignada en ese bloque (o si la cuenta ya había registrado la cita previamente en una sincronización anterior), el handler lanzaba una excepción no controlada en lugar de gestionar la concurrencia o evitar duplicados.

2. **Error de Conversión de Tipos en Órdenes de Imágenes (`InvalidCastException`)**:
   ```text
   System.InvalidCastException: Can't convert VarChar to Int32
      at MySqlConnector.Core.Row.GetInt32(Int32 ordinal)
      at SistemaSatHospitalario.Core.Application.Common.Strategies.ImagingLoadingStrategy.ExecuteAsync(...)
   ```
   En `SatHospitalarioDbContext`, la entidad `OrdenImagen` tenía configurado `.Property(o => o.Estado).HasConversion<int>()`, mientras que en la base de datos MySQL subyacente la columna `Estado` de la tabla `OrdenesImagenes` está definida como `VARCHAR(50)`. Al consultar la tabla, el conector intentaba leer una cadena como entero, provocando un fallo de casteo.

---

## 2. Solución Arquitectónica Implementada

### 2.1 Resiliencia en Agendamiento de Citas (`SyncCarritoCommandHandler`)
Se alineó la lógica de `ProcesarCitaMedicaAsync` con el estándar de `ConsultationLoadingStrategy`:
- **Prevención de Citas Duplicadas por Cuenta**:
  Se verifica si la cuenta ya posee una cita activa con el médico solicitado (`_context.CitasMedicas.AnyAsync(c => c.CuentaServicioId == cuentaId && c.MedicoId == item.MedicoId.Value)`). Si existe, se omite la creación redundante y no se lanza excepción.
- **Desplazamiento Dinámico por Minutos**:
  Si el turno inicial ya está ocupado por otro paciente, se incrementa en minutos (`horaNormalizada = horaNormalizada.AddMinutes(1)`) hasta encontrar un slot libre disponible para el médico, garantizando la persistencia sin fricciones para el usuario.

### 2.2 Conversión Segura de Enums en EF Core (`SatHospitalarioDbContext`)
- Se actualizó el mapeo de `OrdenImagen.Estado` a `.HasConversion<string>().HasMaxLength(50)`, permitiendo la lectura y escritura transparente de cadenas de texto (`Pendiente`, `Procesado`, `Anulado`) sin discrepancias con el esquema MySQL.
- Se actualizó `SystemDbInitializer` para garantizar que la columna `Estado` en `OrdenesImagenes` sea `varchar(50) NULL DEFAULT 'Pendiente'`.

---

## 3. Cobertura de Pruebas Unitarias (TDD)

Se diseñó la clase de pruebas unitarias [SyncCarritoCommandHandlerTests.cs](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.UnitTests/Application/SyncCarritoCommandHandlerTests.cs):
1. `Handle_WhenDoctorSlotOccupied_ShouldShiftMinuteAndSucceed`: Verifica que ante una colisión de horario, la cita se desplace al siguiente minuto libre y el carrito se sincronice exitosamente.
2. `Handle_WhenCitaAlreadyExistsForSameAccountAndDoctor_ShouldSkipDuplicateWithoutThrowing`: Verifica que si la cuenta ya tiene la cita registrada, se ignore la duplicación y no se lance error.

**Resultado de Validación:**
- 78/78 pruebas unitarias aprobadas (`dotnet test`).
- 0 errores y 0 advertencias de compilación (`dotnet build -c Release`).
- 0 errores de empaquetado frontend (`npm run build`).
