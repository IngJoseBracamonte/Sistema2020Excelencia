# Plan e Implementación de Pruebas de Integración (Sistema Sat Hospitalario v4.0.12)

## 1. Resumen Ejecutivo
Se diseñó, expandió e implementó la suite enterprise de **Pruebas de Integración End-to-End** para el backend .NET 9 (`SistemaSatHospitalario.IntegrationTests`), escalando de 14 a **53 pruebas de integración automatizadas** a través de 13 suites especializadas. Las pruebas validan de extremo a extremo el pipeline HTTP, autenticación JWT con control de acceso basado en roles (RBAC), segregación de funciones (SoD), idempotencia transaccional, persistencia relacional estricta en 3FN, flujo de facturación USD-First, arqueos de caja, ciclo completo de inventario y la interoperabilidad segura con la base de datos MySQL heredada (`sistema2020`).

---

## 2. Arquitectura de Pruebas de Integración

### 2.1. Aislamiento de Entorno (`CustomWebApplicationFactory<Program>`)
- **Host de Pruebas**: Basado en `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory<Program>`).
- **Proveedor de Base de Datos**: SQLite en memoria compartida (`Cache=Shared`), permitiendo ejecución ultrarrápida (10 segundos para las 53 pruebas) e independencia de servidores MySQL externos.
- **Workers Desactivados**: Servicios en segundo plano (`LegacyOrderStatusWorker`, limpiadores y optimizadores periódicos) son desactivados en el contenedor de pruebas para garantizar determinismo y evitar mutaciones asíncronas imprevistas.
- **Generación Dinámica de JWT**: Emisión de tokens criptográficos con roles oficiales (`AuthorizationConstants.Administrador`, `Cajero`, `AsistenteHospitalario`, `Supervisor`, etc.) y claims estándar (`NameIdentifier`, `Name`, `Role`).

```mermaid
graph TD
    TestRunner[xUnit Test Runner: 53 Tests] --> Client[HttpClient In-Memory]
    Client --> Middleware[Pipeline HTTP: Auth, Idempotency, Validation]
    Middleware --> Controllers[WebAPI Controllers]
    Controllers --> MediatR[CQRS MediatR Handlers]
    MediatR --> SatDb[(SatHospitalarioDbContext - SQLite Shared)]
    MediatR --> IdentityDb[(SatHospitalarioIdentityDbContext)]
    MediatR --> LegacyDb[(Sistema2020LegacyDbContext)]
```

### 2.2. Sincronización Automática de Identidad y Catálogos Semilla
Para satisfacer las restricciones de integridad referencial en 3FN sin datos volátiles huérfanos:
- `IntegrationTestBase.GetAuthenticatedClientAsync`: Garantiza la persistencia atómica del usuario de prueba en `SatHospitalarioIdentityDbContext` (para validación de login y token) y en `SatHospitalarioDbContext` (`UsuarioHospital` para FKs de auditoría y transacciones).
- `EnsureDatabasesInitializedAsync`: Auto-siembra métodos de pago oficiales (`Efectivo USD`, `Punto de Venta`, `Zelle`, `Transferencia`), especialidades médicas de quirófano (`CIRUGIA GENERAL`, `TRAUMATOLOGIA`, `ANESTESIOLOGIA`) y la tasa de cambio base.

### 2.3. Patrón de SQL Agnóstico al Proveedor (`ExecuteSqlInterpolatedAsync`)
En `BillingRepository.ForzarCierreCuentaAsync`, se reemplazó el uso directo de tipos de driver específicos (`MySqlParameter`) por `ExecuteSqlInterpolatedAsync`, asegurando compatibilidad nativa transparente tanto con SQLite en entornos de prueba como con MySQL en producción, manteniendo parametrización estricta y protección contra inyección SQL.

### 2.4. Diagnóstico y Corrección de Incidencias en Handlers y Controladores
Durante el desarrollo y ejecución de las 18 suites de integración se detectaron y corrigieron 11 puntos críticos de fragilidad en el backend:
1. **Flexibilización de IDs en Requisitos de Quirófano**: `ToggleRequisitoCirugiaCommand` y `RemoveRequisitoFromOrdenCirugiaCommand` admiten tanto el ID de instancia (`OrdenCirugiaRequisito.Id`) como el ID maestro de catálogo (`RequisitoCirugiaId`).
2. **Protección Null-Safe en TipoIngreso**: En `CargarServicioACuentaCommand`, `ConsultationLoadingStrategy`, `InventoryService` y `UpdateCuentaAdministrativaCommand` se aseguró la carga eager (`.Include(c => c.TipoIngresoNav)`) y navegación con fallback (`cuenta.TipoIngresoNav?.Nombre ?? "General" / "Particular"`), eliminando `NullReferenceException`.
3. **Resiliencia en Navegación de Unidades de Medida**: En `InventoryController` se protegió el acceso a `UnidadMedidaNav` con fallback a `UnidadMedidaId` (`det.Insumo.UnidadMedidaNav != null ? det.Insumo.UnidadMedidaNav.Id : det.Insumo.UnidadMedidaId`).
4. **Proyección EF Core en Sedes**: En `GetSedesQueryHandler` se reemplazó la subconsulta no traducible por `.Include(s => s.AreasClinicas)` y proyección en memoria.
5. **Configuración JWT para Tests**: Se agregaron `Secret` y `Key` en `appsettings.Testing.json` para validación criptográfica de tokens en tests.
6. **Auditoría Defensiva en Cuentas Administrativas**: `UpdateCuentaAdministrativaCommand` precarga `TipoIngresoNav` evitando excepciones en la traza de auditoría.
7. **Resolución Null-Safe en Historial Clínico de Pacientes**: En `BillingRepository.ObtenerCuentasPorPacienteAsync` y `GetPatientHistoryQuery` se anexaron `.Include(c => c.EstadoNav)`, `.Include(c => c.TipoIngresoNav)` y `.Include(d => d.TipoServicioNav)` con fallbacks (`d.TipoServicioNav?.Nombre ?? "General"`), eliminando el error HTTP 500 al consultar el expediente.
8. **Null-Safety en Control de Citas Médicas**: En `GetControlCitasQueryHandler` se incorporó `.ThenInclude(cs => cs.TipoIngresoNav)` y fallback `cita.CuentaServicio?.TipoIngresoNav?.Nombre ?? "Particular"`.
9. **Desacoplamiento de Navegación Paciente en ImagingController**: Se corrigió el uso de `o.Paciente.NombreCompleto` en proyecciones con `DefaultIfEmpty()` reemplazándolo por `p != null ? p.NombreCorto : "N/A"`.
10. **Traducción SQL de Pacientes (NombreCorto vs NombreCompleto)**: `NombreCompleto` es un alias no mapeado de C# en `PacienteAdmision`. Se corrigió el filtrado en `ImagingController.GetHistory` y broadcasts de SignalR para usar la columna de base de datos `p.NombreCorto`.
11. **Eager Loading y Fallbacks en Impresión Fiscal de Recibos**: En `GetReciboPdfQueryHandler` se precargaron `.Include(c => c.TipoIngresoNav)` y `.ThenInclude(dp => dp.MetodoPagoNav)` con fallbacks defensivos, garantizando la generación ininterrumpida de documentos PDF.

---

## 3. Cobertura de Suites de Integración (13 Suites - 53 Pruebas)

### 3.1. Autenticación y Matriz de Permisos (`AuthAndRbacIntegrationTests.cs` - 5 pruebas)
- `Login_WithValidCredentials_ReturnsSuccessAndJwtToken`: Emisión de token JWT válido y consumo de endpoints protegidos (`/api/Sede`).
- `Login_WithInvalidCredentials_ReturnsUnauthorizedOrBadRequest`: Rechazo de credenciales incorrectas.
- `GetProtectedEndpoint_WithoutToken_ReturnsUnauthorized`: Bloqueo de peticiones no autenticadas (HTTP 401).
- `DespacharPedido_AsEnfermera_ReturnsForbiddenBySegregationOfDuties`: SoD (Regla 5) - Personal operativo no puede auto-despacharse insumos (HTTP 403).
- `DespacharPedido_AsSupervisor_ReturnsOkOrNoContent`: Supervisores de inventario autorizados para despachar requisiciones.

### 3.2. Admisión y Facturación Base (`BillingAndAdmissionIntegrationTests.cs` - 3 pruebas)
- `AbrirCuenta_WithNativePatientId_CreatesAccountInDatabase`: Creación de cuenta clínica vinculando paciente nativo con validación de áreas.
- `AbrirCuenta_WithLegacyNumericId_ResolvesPatientAndOpensAccount`: Resolución transparente de paciente por ID numérico legado (JIT Onboarding).
- `CargarServicio_ConsultaMedica_PersistsDetailAndCalculatesTotalUSD`: Carga de consulta médica con honorarios, idempotencia (`X-Idempotency-Key`) y base USD.

### 3.3. Facturación Avanzada y Check-Out (`BillingAndCheckoutIntegrationTests.cs` - 7 pruebas)
- `SincronizarCarrito_ShouldUpdateServicesInAccount`: Sincronización atómica de carrito de servicios clínicos con idempotencia.
- `SincronizarCarrito_WithoutIdempotencyKey_ShouldReturnBadRequest`: Requisito estricto de cabecera `X-Idempotency-Key` para evitar doble facturación.
- `CerrarCuenta_ShouldTransitionToFacturada_AndGenerateRecibo_WhenPaidInFull`: Check-out y facturación con saldo 0, generación de recibo de caja.
- `CerrarCuenta_WithUnpaidBalance_ShouldGenerateCuentaPorCobrar`: Check-out con saldo pendiente, generación automática de CxC.
- `RevertirCheckOut_ShouldReopenAccount_WhenAuthorizedByPrivilegedUser`: Reapertura auditada de cuenta facturada para ajustes de servicios.
- `RemoveServicio_ShouldDeleteDetail_AndRecalculateTotal`: Eliminación de renglón de servicio con recálculo dinámico del total de la cuenta.
- `ActualizarCortesiaDetalle_ShouldMarkServiceAsCourtesy_AndZeroOutCost`: Marcado de servicio como cortesía clínica y anulación de costo computable.

### 3.4. Cuentas por Cobrar y Cartas Aval (`ReceivablesAndGuaranteesIntegrationTests.cs` - 4 pruebas)
- `GetPendingReceivables_ShouldReturnUnpaidBalances`: Listado de cuentas por cobrar activas.
- `RegistrarPagoCxC_PartialAndFull_ShouldReduceBalanceAndClose`: Amortizaciones sucesivas hasta la liquidación total de la deuda.
- `RegistrarCartaAval_ShouldAssociateGuaranteeToAccount`: Registro de carta aval con número de control y monto asegurado.
- `AnularCartaAval_ShouldInvalidateGuarantee`: Anulación y auditoría de cartas aval revocadas.

### 3.5. Arqueo y Flujo de Caja (`CajaAndCashierFlowIntegrationTests.cs` - 5 pruebas)
- `AbrirCaja_ShouldOpenCashRegister_ForAuthorizedAdmin`: Apertura manual de sesión de caja diaria con saldo inicial en USD y Bs.
- `AbrirCaja_ByUnauthorizedRole_ShouldReturnForbidden`: Restricción de apertura de caja para roles no administrativos (HTTP 403).
- `CerrarCaja_ShouldCalculateDifferences_AndCloseSession`: Declaración ciega por método de pago, conciliación y cálculo de diferencias en USD.
- `ConsolidarCajas_ShouldConsolidateAllDailySessions`: Consolidación masiva de sesiones de caja diarias.
- `ObtenerHistorialCajas_ShouldReturnClosedRegisters_WithAuditInfo`: Consulta de resumen e historial de cierres con auditoría de cajero.

### 3.6. Ciclo de Vida de Inventario (`InventoryFullLifecycleIntegrationTests.cs` - 6 pruebas)
- `CreateInsumo_ShouldPersistSupply_WithCategoryAndUnitOfMeasure`: Alta de insumo con stock inicial, categoría y unidad de medida en 3FN.
- `CreateInsumo_WithDuplicateCode_ShouldReturnConflictOrBadRequest`: Restricción de unicidad para códigos de insumo.
- `UpdateInsumo_ShouldModifyDetails_AndPreserveStockHistory`: Edición de propiedades de insumos sin alterar existencias históricas.
- `SoftDeleteInsumo_AndRestaurar_ShouldToggleDeletedFlag`: Borrado lógico y reactivación de ítems de inventario.
- `GetStockPorSede_ShouldReturnAccurateLocalQuantities`: Consulta de existencias en tiempo real por sede clínica.
- `CategoriasInsumo_CRUD_ShouldManageCategoriesDynamically`: Gestión dinámica de categorías de insumos.

### 3.7. Reposición e Intercambio Multi-Sede (`InventoryAndReplenishmentIntegrationTests.cs` - 3 pruebas)
- `CrearPedidoInterSede_FromSubSede_EnforcesPrincipalSedeAsProviderAndGeneratesCorrelative`: Forzado unidireccional hacia Sede Principal y correlativo atómico `PED-YYYY-XXXX`.
- `RecordPurchase_WithProviderDetails_CreatesStockAndAccountPayableInDatabase`: Ingreso de compra atómica con actualización de existencias y CxP.
- `RegistrarPago_ToAccountPayable_UpdatesSaldoAndCreatesPaymentRecord`: Amortización de pasivos con proveedores en CxP.

### 3.8. Pabellón Quirúrgico y Calendario (`PabellonQuirurgicoIntegrationTests.cs` - 2 pruebas)
- `CrearOrdenCirugia_WithValidPatientAndDoctor_SchedulesSurgery`: Programación de cirugía, asignación de cirujano y checklist preoperatorio.
- `GetCalendario_ReturnsScheduledSurgeriesInDateRange`: Consulta de intervenciones agendadas en rango de fechas.

### 3.9. Ciclo Integral de Pabellón Quirúrgico (`PabellonQuirurgicoFullLifecycleIntegrationTests.cs` - 4 pruebas)
- `CrearOrdenCirugia_FullPayload_ShouldPersistSurgeryWithClinicalDetails`: Registro completo de intervención con instrumental y diagnóstico.
- `CambiarEstadoCirugia_Workflow_EnEspera_EnCirugia_Finalizado`: Transiciones preoperatorio (`EnEspera`) -> intraoperatorio (`EnCirugia`) -> postoperatorio (`Finalizado`).
- `RequisitosCirugia_AddToggleRemove_ShouldManageChecklistDynamically`: Anexar, marcar cumplido (toggle) y remover requisitos prequirúrgicos.
- `ReprogramarCirugia_ShouldRequireNewDateAndMotive`: Reprogramación de fecha y hora con motivo justificado para auditoría.

### 3.10. Triage Clínico y Enfermería (`TriageAndEnfermeriaIntegrationTests.cs` - 5 pruebas)
- `GetNivelesTriage_ShouldReturnNormalizedPriorityLevels`: Consulta de escala de prioridad Manchester (Nivel I Rojo a Nivel IV Verde).
- `RegistrarTriageYValoracion_ShouldSaveVitalSigns_AndAuditNurse`: Captura de signos vitales, escala de Glasgow y auditoría de enfermería.
- `ModificarTriageYValoracion_ShouldUpdateClinicalValues`: Modificación controlada de signos vitales tras administración de fármacos.
- `GetTriageHistorial_ShouldReturnAllTriageEntriesForAccount`: Historial cronológico de triages y valoraciones por cuenta clínica.
- `RegistrarAltaPaciente_ShouldMarkAdmissionAsDischarged`: Alta médica y egreso del paciente con solvencia administrativa.

### 3.11. Cuentas por Pagar (`CuentasPorPagarIntegrationTests.cs` - 4 pruebas)
- `CrearFacturaProveedor_ShouldGenerateAccountPayable_AndAuditHistory`: Registro de factura por adquisición de suministros médicos.
- `RegistrarAbonoFactura_ShouldReduceSaldoPendiente`: Abonos parciales y liquidación de deudas con proveedores.
- `AnularFacturaProveedor_ShouldMarkAsCancelled`: Anulación de facturas con reversión del pasivo.
- `GetHistorialPagosFactura_ShouldReturnPaymentAuditTrail`: Trazabilidad de pagos y referencias bancarias aplicadas a la factura.

### 3.12. Catálogo Unificado y Tarifarios (`CatalogAndPricingIntegrationTests.cs` - 4 pruebas)
- `GetUnifiedCatalog_ShouldReturnClinicalServicesAndSupplies`: Consulta de catálogo unificado en USD con tipos estandarizados.
- `CreateCatalogItem_ShouldPersistServiceInMasterCatalog`: Alta de servicio clínico especializado en base de datos.
- `GetPaymentMethods_ShouldReturnActivePaymentGateways`: Listado dinámico de métodos de pago configurados.
- `CreatePaymentMethod_AndToggleState_ShouldManagePaymentCatalog`: Creación y activación/desactivación dinámica de pasarelas de pago.

### 3.13. Integridad del Sistema Legado (`LegacySyncIntegrationTests.cs` - 1 prueba)
- `LegacyContext_ReadAndSync_PreservesLegacySchemaWithoutAlteringTables`: Garantía inmutable de no alteración ni corrupción del esquema MySQL `sistema2020`.

### 3.14. Lote 1: Pacientes, Expediente y Citas Médicas (`PatientsAndAppointmentsIntegrationTests.cs` - 6 pruebas)
- `Patient_SearchSurgical_ShouldReturnPatientWithActiveAccount`: Búsqueda de pacientes con cuenta abierta para pabellón quirúrgico.
- `Patient_RegisterSurgical_ShouldBeIdempotent_AndAssignArea`: Registro de paciente quirúrgico con área clínica asignada.
- `Patient_UpdateAndCedulaValidation_ShouldPreserveUniqueness`: Validación de unicidad de cédula/pasaporte y persistencia en 3FN.
- `Patient_History_ShouldReturnAccountsAndClinicalDetails`: Consulta integral de expediente clínico e historial de servicios.
- `Appointments_GetSchedulesAndDoctors_ShouldReturnActiveCatalog`: Catálogo de médicos y disponibilidad de agenda.
- `Appointments_BookingAndCollisionFlow_ShouldManageLifeCycle`: Agendamiento, prevención de colisiones en el mismo horario y transición a estado Atendida.

### 3.15. Lote 2: Médicos, Especialidades y Gestión de Honorarios (`DoctorsAndHonorariaIntegrationTests.cs` - 5 pruebas)
- `Especialidades_CRUD_ShouldManageCatalogIn3FN`: Ciclo de vida de especialidades médicas con borrado lógico (`Activo = false`).
- `Medicos_CRUD_ShouldPersistDoctorWithSpecialtyAndHonorarium`: Registro de médicos vinculados a especialidad y honorario base.
- `Medicos_CreateWithoutSpecialty_ShouldReturnError`: Validación de integridad referencial (especialidad obligatoria).
- `HonorariumSummary_ShouldCalculateEarningsForAttendedConsultations`: Liquidación de honorarios médicos por consultas atendidas y servicios realizados.
- `HonorariumRules_And_Config_ShouldManageDefaults`: Configuración de médicos por defecto y reglas de mapeo de honorarios.

### 3.16. Lote 3: Imagenología y Validación Técnica (`ImagingAndTechnicalValidationIntegrationTests.cs` - 4 pruebas)
- `Imaging_GetPendingAndHistory_ShouldReturnRegisteredOrdersWithPatientInfo`: Órdenes de radiología y tomografía con búsqueda por paciente.
- `Imaging_CompleteOrder_ShouldUpdateStatusAndMarkServiceExecuted`: Finalización técnica de estudio con enlace a visor PACS y cierre de detalle en cuenta.
- `Imaging_GetUnprocessedReports_ShouldFilterPendingReports`: Bandeja de estudios concluidos pendientes de informe médico.
- `Validation_DashboardAndExecute_ShouldValidateAppointmentsAndServices`: Validación técnica con notificación push en tiempo real.

### 3.17. Lote 4: Camas, Áreas Clínicas y Traslados Inteligentes (`BedTransfersAndClinicalAreasIntegrationTests.cs` - 4 pruebas)
- `AreaClinica_CRUD_ShouldManageClinicalAreas`: Ciclo de vida de áreas clínicas y monitoreo de camas.
- `Enfermeria_CambioCama_ShouldSwitchBedsWithoutFinancialCharges`: Reubicación física de cama con liberación de origen y ocupación de destino a $0.00 USD.
- `Enfermeria_TrasladoArea_ShouldApplyHourlyChargesAndMovePatient`: Traslado entre áreas asistenciales (Emergencia -> UCI) con recargo horario.
- `Enfermeria_AltaPaciente_ShouldDischargePatientAndFreeBed`: Alta médica de enfermería y liberación atómica de cama.

### 3.18. Lote 5: Seguros, Recibos Fiscales y Configuraciones Globales (`InsuranceBillingAndSettingsIntegrationTests.cs` - 4 pruebas)
- `Convenios_CRUD_ShouldManageCorporateInsuranceAgreements`: Gestión de convenios corporativos con aseguradoras y perfiles de precios.
- `GlobalSettings_ConfigAndTasa_ShouldManageExchangeRateAndSystemParameters`: Consulta anónima y actualización administrativa de la tasa BCV oficial.
- `ReciboFactura_FiscalEmission_And_PdfGeneration`: Emisión de factura con número de control fiscal y generación de documento PDF.
- `Seguros_CompromisoAndGarantia_ShouldGenerateLegalPdfs`: Emisión de compromisos de pago y garantías prendarias con persistencia de ítems para reimpresión.

---

## 4. Resultados de Verificación y Compilación

| Componente | Comando | Resultado | Estado |
| :--- | :--- | :--- | :--- |
| **Pruebas de Integración (18 Suites)** | `dotnet test tests/SistemaSatHospitalario.IntegrationTests/SistemaSatHospitalario.IntegrationTests.csproj` | **76 Superadas, 0 Errores** (13s) | ✅ APROBADO |
| **Pruebas Unitarias** | `dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj` | **62 Superadas, 0 Errores** (4s) | ✅ APROBADO |
| **Total Batería de Pruebas** | Suite Completa de Tests (.NET 9) | **138 Superadas, 0 Errores** | ✅ APROBADO |
| **WebAPI (.NET 9 Release)** | `dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release` | **0 Advertencias, 0 Errores** | ✅ APROBADO |
| **Frontend (Angular 19)** | `npm.cmd run build` (configuración docker) | **0 Errores, Bundle generado** (23s) | ✅ APROBADO |

---

## 5. Guía de Ejecución

Para ejecutar todas las pruebas de integración en local o en pipelines de CI/CD:

```powershell
# Ejecutar todas las pruebas de integración (76 tests en 18 suites)
dotnet test tests/SistemaSatHospitalario.IntegrationTests/SistemaSatHospitalario.IntegrationTests.csproj

# Ejecutar pruebas unitarias (62 tests)
dotnet test src/SistemaSatHospitalario.UnitTests/SistemaSatHospitalario.UnitTests.csproj

# Compilar backend en modo Release
dotnet build src/SistemaSatHospitalario.WebAPI/SistemaSatHospitalario.WebAPI.csproj -c Release

# Compilar frontend Angular
cd src/SistemaSatHospitalario.Frontend
npm.cmd run build
```
