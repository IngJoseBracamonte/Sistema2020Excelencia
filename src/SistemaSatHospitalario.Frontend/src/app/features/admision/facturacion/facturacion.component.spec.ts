import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { signal } from '@angular/core';
import { FacturacionComponent } from './facturacion.component';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { AuthService } from '../../../core/services/auth.service';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { SpecialtyService } from '../../../core/services/specialty.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { PatientService } from '../../../core/services/patient.service';
import { CajaService } from '../../../core/services/caja.service';
import { PrintService } from '../../../core/services/print.service';
import { ConveniosService } from '../../../core/services/convenios.service';
import { SettingsService } from '../../../core/services/settings.service';
import { BillingFacadeService } from '../../../core/services/billing-facade.service';
import { PermissionService } from '../../../core/services/permission.service';
import { ActivatedRoute } from '@angular/router';
import { CatalogItem } from '../../../core/models/priced-item.model';
import { ServerTimeService } from '../../../core/services/server-time.service';

describe('FacturacionComponent - Gestión de Órdenes y Facturación', () => {
  let component: FacturacionComponent;
  let fixture: ComponentFixture<FacturacionComponent>;

  let facturacionServiceSpy: jasmine.SpyObj<FacturacionService>;
  let authServiceSpy: jasmine.SpyObj<AuthService>;
  let appointmentsServiceSpy: jasmine.SpyObj<AppointmentsService>;
  let specialtyServiceSpy: jasmine.SpyObj<SpecialtyService>;
  let catalogServiceSpy: jasmine.SpyObj<CatalogService>;
  let patientServiceSpy: jasmine.SpyObj<PatientService>;
  let cajaServiceSpy: jasmine.SpyObj<CajaService>;
  let printServiceSpy: jasmine.SpyObj<PrintService>;
  let conveniosServiceSpy: jasmine.SpyObj<ConveniosService>;
  let settingsServiceSpy: jasmine.SpyObj<SettingsService>;
  let permissionServiceSpy: jasmine.SpyObj<PermissionService>;

  // Signals para el Facade Mock
  let mockCarritoLocal: ReturnType<typeof signal<any[]>>;
  let mockServiciosEnBackend: ReturnType<typeof signal<any[]>>;
  let mockCuentaId: ReturnType<typeof signal<string | null>>;
  let mockPagos: ReturnType<typeof signal<any[]>>;
  let mockTasaCambioDia: ReturnType<typeof signal<number>>;
  let mockServicesCatalog: ReturnType<typeof signal<CatalogItem[]>>;
  let mockEspecialidades: ReturnType<typeof signal<string[]>>;
  let mockEspecialidadesFull: ReturnType<typeof signal<any[]>>;
  let mockSelectedEspecialidad: ReturnType<typeof signal<string | null>>;
  let mockSelectedMedicoId: ReturnType<typeof signal<string | null>>;
  let mockBillingFacade: any;

  beforeEach(async () => {
    facturacionServiceSpy = jasmine.createSpyObj('FacturacionService', [
      'cargarServicio',
      'closeAccount',
      'getAccountDetails',
      'getAppointments'
    ]);
    authServiceSpy = jasmine.createSpyObj('AuthService', [], {
      currentUser: signal({ id: 'user-001', username: 'cajero1', role: 'Cajero' }),
      isAdmin: signal(false),
      isParticularAssistant: signal(true),
      isInsuranceAssistant: signal(false),
      isRxAssistant: signal(false),
      isHospitalAssistant: signal(false),
      isEmergencyAssistant: signal(false)
    });
    appointmentsServiceSpy = jasmine.createSpyObj('AppointmentsService', ['getDoctorsBySpecialty']);
    specialtyServiceSpy = jasmine.createSpyObj('SpecialtyService', ['getAll', 'setConsultaDefault']);
    catalogServiceSpy = jasmine.createSpyObj('CatalogService', ['getUnifiedCatalog']);
    patientServiceSpy = jasmine.createSpyObj('PatientService', ['searchPatients', 'createPatient']);
    cajaServiceSpy = jasmine.createSpyObj('CajaService', ['getPersonalReport', 'obtenerResumenDiario']);
    printServiceSpy = jasmine.createSpyObj('PrintService', ['printReceipt']);
    conveniosServiceSpy = jasmine.createSpyObj('ConveniosService', ['getAll']);
    settingsServiceSpy = jasmine.createSpyObj('SettingsService', ['getTasa', 'refreshTasa'], {
      tasa$: of(100.00)
    });
    permissionServiceSpy = jasmine.createSpyObj('PermissionService', ['can']);
    permissionServiceSpy.can.and.returnValue(true);

    mockCarritoLocal = signal<any[]>([]);
    mockServiciosEnBackend = signal<any[]>([]);
    mockCuentaId = signal<string | null>('cta-999');
    mockPagos = signal<any[]>([]);
    mockTasaCambioDia = signal<number>(100.00);
    mockServicesCatalog = signal<CatalogItem[]>([]);
    mockEspecialidades = signal<string[]>(['Medicina General']);
    mockEspecialidadesFull = signal<any[]>([]);
    mockSelectedEspecialidad = signal<string | null>(null);
    mockSelectedMedicoId = signal<string | null>(null);

    mockBillingFacade = {
      carritoLocal: mockCarritoLocal,
      serviciosEnBackend: mockServiciosEnBackend,
      cuentaId: mockCuentaId,
      pagos: mockPagos,
      tasaCambioDia: mockTasaCambioDia,
      servicesCatalog: mockServicesCatalog,
      especialidades: mockEspecialidades,
      especialidadesFull: mockEspecialidadesFull,
      selectedEspecialidad: mockSelectedEspecialidad,
      selectedMedicoId: mockSelectedMedicoId,
      medicosFiltrados: signal([]),
      serviciosFiltrados: signal([]),
      searchTermServicio: signal(''),
      serviciosCargados: signal([]),
      totalCargadoUSD: signal(0),
      totalCargadoBS: signal(0),
      totalFacturadoUSD: signal(0),
      syncCartWithBackend: jasmine.createSpy('syncCartWithBackend').and.returnValue(of({ success: true })),
      removeService: jasmine.createSpy('removeService').and.returnValue(of(true))
    };

    settingsServiceSpy.getTasa.and.returnValue(of({ monto: 100.00 } as any));
    patientServiceSpy.searchPatients.and.returnValue(of([]));
    cajaServiceSpy.getPersonalReport.and.returnValue(of({ isCajaAbierta: true } as any));
    conveniosServiceSpy.getAll.and.returnValue(of([]));
    appointmentsServiceSpy.getDoctorsBySpecialty.and.returnValue(of([]));
    specialtyServiceSpy.getAll.and.returnValue(of([]));
    specialtyServiceSpy.setConsultaDefault.and.returnValue(of(void 0));
    catalogServiceSpy.getUnifiedCatalog.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [FacturacionComponent],
      providers: [
        { provide: FacturacionService, useValue: facturacionServiceSpy },
        { provide: AuthService, useValue: authServiceSpy },
        { provide: AppointmentsService, useValue: appointmentsServiceSpy },
        { provide: SpecialtyService, useValue: specialtyServiceSpy },
        { provide: CatalogService, useValue: catalogServiceSpy },
        { provide: PatientService, useValue: patientServiceSpy },
        { provide: CajaService, useValue: cajaServiceSpy },
        { provide: PrintService, useValue: printServiceSpy },
        { provide: ConveniosService, useValue: conveniosServiceSpy },
        { provide: SettingsService, useValue: settingsServiceSpy },
        { provide: BillingFacadeService, useValue: mockBillingFacade },
        { provide: PermissionService, useValue: permissionServiceSpy },
        { provide: ActivatedRoute, useValue: { queryParams: of({ type: 'Particular' }) } },
        { provide: ServerTimeService, useValue: { getServerDate: () => of('2026-12-24') } }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(FacturacionComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar el paso 1 del wizard', () => {
    expect(component).toBeTruthy();
    expect(component.currentStep()).toBe(1);
    expect(component.pacienteSeleccionado()).toBeFalse();
  });

  it('debe seleccionar un paciente y activar el estado pacienteSeleccionado', () => {
    const mockPaciente = {
      id: 'paciente-123',
      cedula: 'V-20123456',
      nombre: 'MARIA',
      apellidos: 'PEREZ',
      idPacienteLegacy: 501
    };

    component.seleccionarPaciente(mockPaciente);

    expect(component.pacienteId()).toBe('paciente-123');
    expect(component.selectedPatientData()).toEqual(mockPaciente);
    expect(component.pacienteSeleccionado()).toBeTrue();
    expect(component.actionMessage()).toContain('Paciente seleccionado: MARIA PEREZ');
  });

  it('debe validar y rechazar agregar una consulta si no tiene médico asignado', () => {
    const consultaItem = new CatalogItem({
      id: 'S001',
      descripcion: 'Consulta Médica',
      tipo: 'CONSULTAS',
      precioUsd: 30.00,
      isConsultation: true
    });

    component.selectedMedicoId.set(null);

    expect(() => {
      (component as any).validateConsultaRequirements(consultaItem);
    }).toThrowError('Médico requerido');

    expect(component.errorMessage()).toContain('Indique el médico para procesar la Consulta Médica');
  });

  it('debe agregar un servicio de laboratorio o general al carrito local con precio normalizado', () => {
    const labItem = new CatalogItem({
      id: 'LAB01',
      descripcion: 'Perfil 20',
      tipo: 'LABORATORIO',
      precioUsd: 25.00,
      honorarioUsd: 0,
      honorarioBase: 0,
      isConsultation: false
    });

    (component as any).addServiceToLocalCart(
      labItem,
      'Perfil 20',
      25.00,
      0,
      0,
      false,
      undefined,
      undefined,
      true
    );

    expect(mockCarritoLocal()).toHaveSize(1);
    expect(mockCarritoLocal()[0].descripcion).toBe('Perfil 20');
    expect(mockCarritoLocal()[0].precioUsd).toBe(25.00);
    expect(component.actionMessage()).toContain('Servicio "Perfil 20" añadido al carrito temporal');
  });

  it('debe rechazar duplicar un servicio no acumulativo que ya esté en el carrito', () => {
    const labItem = new CatalogItem({
      id: 'LAB01',
      descripcion: 'Perfil 20',
      tipo: 'LABORATORIO',
      precioUsd: 25.00
    });

    mockCarritoLocal.set([labItem]);

    (component as any).addServiceToLocalCart(
      labItem,
      'Perfil 20',
      25.00,
      0,
      0,
      false,
      undefined,
      undefined,
      true
    );

    expect(component.errorMessage()).toBe('Este servicio ya está en el carrito.');
  });

  it('debe delegar la remoción de servicio al BillingFacadeService', () => {
    component.quitarServicio({ index: 0, isBackend: false });

    expect(mockBillingFacade.removeService).toHaveBeenCalledWith(0, false);
    expect(component.actionMessage()).toBe('Servicio removido.');
  });

  it('debe advertir si se intenta procesar cobro sin haber seleccionado beneficiario', async () => {
    component.pacienteId.set(null);

    await component.procesarCobro();

    expect(component.errorMessage()).toBe('Debe identificar y seleccionar un beneficiario antes de emitir.');
  });

  it('debe ejecutar el cobro cerrando la cuenta cuando el paciente está seleccionado y el saldo está cubierto', async () => {
    component.pacienteId.set('pac-1');
    component.selectedPatientData.set({ id: 'pac-1', nombre: 'JUAN', apellidos: 'DIAZ' } as any);
    mockCuentaId.set('cta-400');
    mockCarritoLocal.set([]); // Ya sincronizado
    (component as any).saldoPendiente = signal(0);

    facturacionServiceSpy.closeAccount.and.returnValue(of({
      numeroFactura: 'REC-001',
      success: true
    } as any));

    await component.ejecutarProcesarCobro();

    expect(facturacionServiceSpy.closeAccount).toHaveBeenCalled();
  });

  it('debe calcular el total de consulta sumando Precio Base (20) + Honorario Médico (20) = 40 sin duplicar el honorario base del catálogo', () => {
    const consultaCatalogo = new CatalogItem({
      id: 'cons-20',
      codigo: 'CONS-001',
      descripcion: 'CONSULTA MEDICA',
      tipo: 'CONSULTA',
      categoryId: 1,
      tipoServicioId: 1,
      precioUsd: 20,
      honorarioBase: 20
    });

    (mockBillingFacade.medicosFiltrados as ReturnType<typeof signal<any[]>>).set([
      { id: 'med-1', nombre: 'DRA. LISBETH HERRERA', honorarioBase: 20 }
    ]);
    mockSelectedMedicoId.set('med-1');

    const pricing = (component as any).calculateServicePricing(consultaCatalogo, true);
    expect(consultaCatalogo.precioUsd).toBe(20);
    expect(pricing.finalHonorary).toBe(20);
    expect(pricing.finalPrecio).toBe(40);
  });

  it('debe permitir validar consulta con médico seleccionado sin requerir horario ni slot', () => {
    const consultaItem = new CatalogItem({
      id: 'S001',
      descripcion: 'Consulta Médica',
      tipo: 'CONSULTAS',
      precioUsd: 30.00,
      isConsultation: true
    });

    mockSelectedMedicoId.set('med-1');

    expect(() => {
      (component as any).validateConsultaRequirements(consultaItem);
    }).not.toThrow();
  });

  it('agrega solo la consulta elegida cuando no se guarda el vínculo', () => {
    const consultation = new CatalogItem({ id: 'cons-gin', codigo: 'CONS-GIN', descripcion: 'CONSULTA GINECOLOGIA',
      tipo: 'CONSULTA', categoryId: 1, tipoServicioId: 1, precioUsd: 20, honorarioBase: 20, isConsultation: true });
    mockEspecialidadesFull.set([{ id: 'esp-gin', nombre: 'Ginecología', activo: true, servicioConsultaDefaultId: null }]);
    mockServicesCatalog.set([consultation]);
    mockSelectedEspecialidad.set('Ginecología');
    mockSelectedMedicoId.set('med-1');
    spyOn(component, 'cargarServicio');
    component.agregarConsultaSeleccionada({ servicioId: 'cons-gin', guardarComoDefault: false });
    expect(component.cargarServicio).toHaveBeenCalledWith('cons-gin');
    expect(component.cargarServicio).toHaveBeenCalledTimes(1);
    expect(specialtyServiceSpy.setConsultaDefault).not.toHaveBeenCalled();
  });

  it('persiste el vínculo predeterminado y la especialidad del servicio', () => {
    const consultation = new CatalogItem({ id: 'cons-gin', codigo: 'CONS-GIN', descripcion: 'CONSULTA GINECOLOGIA',
      tipo: 'CONSULTA', categoryId: 1, tipoServicioId: 1, precioUsd: 20, honorarioBase: 20, isConsultation: true });
    mockEspecialidadesFull.set([{ id: 'esp-gin', nombre: 'Ginecología', activo: true, servicioConsultaDefaultId: null }]);
    mockServicesCatalog.set([consultation]);
    mockSelectedEspecialidad.set('Ginecología');
    mockSelectedMedicoId.set('med-1');
    spyOn(component, 'cargarServicio');
    component.agregarConsultaSeleccionada({ servicioId: 'cons-gin', guardarComoDefault: true });
    expect(specialtyServiceSpy.setConsultaDefault).toHaveBeenCalledWith('esp-gin', 'cons-gin');
    expect(mockEspecialidadesFull()[0].servicioConsultaDefaultId).toBe('cons-gin');
    expect(mockServicesCatalog()[0].especialidadId).toBe('esp-gin');
    expect(component.cargarServicio).toHaveBeenCalledWith('cons-gin');
  });

  it('no selecciona automáticamente un servicio ajeno al catálogo activo', () => {
    mockEspecialidadesFull.set([{ id: 'esp-gin', nombre: 'Ginecología', activo: true, servicioConsultaDefaultId: null }]);
    mockServicesCatalog.set([]);
    mockSelectedEspecialidad.set('Ginecología');
    mockSelectedMedicoId.set('med-1');
    spyOn(component, 'cargarServicio');
    component.agregarConsultaSeleccionada({ servicioId: 'S001', guardarComoDefault: false });
    expect(component.cargarServicio).not.toHaveBeenCalled();
    expect(component.errorMessage()).toContain('Seleccione una consulta médica activa');
  });

  it('debe rechazar agregar servicio duplicado si ya existe en serviciosEnBackend en flujo particular', async () => {
    const consultaItem = new CatalogItem({
      id: 'cons-gin',
      codigo: 'CONS-GIN',
      descripcion: 'CONSULTA GINECOLOGIA',
      tipo: 'CONSULTA',
      categoryId: 1,
      tipoServicioId: 1,
      precioUsd: 20,
      honorarioBase: 20,
      isConsultation: true
    });

    mockServicesCatalog.set([consultaItem]);
    mockServiciosEnBackend.set([consultaItem]);
    mockSelectedMedicoId.set('med-1');
    component.pacienteId.set('pac-1');

    await component.cargarServicioAsync('cons-gin');

    expect(component.errorMessage()).toBe('Este servicio ya está cargado en la cuenta.');
    expect(facturacionServiceSpy.cargarServicio).not.toHaveBeenCalled();
  });

  it('debe cargar automáticamente honorario configurado del catálogo para RX Tórax (8 + 2 = 10)', () => {
    const rxTorax = new CatalogItem({
      id: 'rx-torax-1',
      codigo: 'RX-TORAX',
      descripcion: 'RX TORAX',
      tipo: 'IMAGENOLOGIA',
      categoryId: 2,
      tipoServicioId: 3,
      precioUsd: 8,
      honorarioBase: 2,
      servicioInformeId: 'inf-rx-1'
    });

    const pricing = (component as any).calculateServicePricing(rxTorax, false);
    expect(pricing.finalHonorary).toBe(2);
    expect(pricing.finalPrecio).toBe(10);
  });

  it('debe mantener honorario en 0 para estudios de imagen sin honorario configurado en catálogo', () => {
    const rxSinHon = new CatalogItem({
      id: 'rx-torax-sin-hon',
      codigo: 'RX-TORAX-60',
      descripcion: 'RX TORAX SIN INFORME',
      tipo: 'IMAGENOLOGIA',
      categoryId: 2,
      tipoServicioId: 3,
      precioUsd: 60,
      honorarioBase: 0,
      servicioInformeId: 'inf-rx-1'
    });

    const pricing = (component as any).calculateServicePricing(rxSinHon, false);
    expect(pricing.finalHonorary).toBe(0);
    expect(pricing.finalPrecio).toBe(60);
  });

  it('debe agregar un combo BOM al carrito sin exigir médico ni cita médica', async () => {
    const combo = new CatalogItem({
      id: 'combo-bom-1',
      codigo: 'KIT01',
      descripcion: 'KIT ANESTESIA EPIDURAL',
      tipo: 'SERVICIO',
      editorType: 'SERVICIO',
      tipoServicioId: 5,
      categoryId: 0,
      requiereInventario: true,
      esComboBom: true,
      recetaInsumos: [{ insumoId: 'ins-1', cantidad: 1 }]
    });

    mockServicesCatalog.set([combo]);
    component.pacienteId.set(null);
    const validateSpy = spyOn<any>(component, 'validateConsultaRequirements').and.throwError('No debe validar médico para combo BOM');

    await component.cargarServicioAsync('combo-bom-1', true);

    expect(validateSpy).not.toHaveBeenCalled();
    expect(mockCarritoLocal().length).toBe(1);
    expect(mockCarritoLocal()[0].codigo).toBe('KIT01');
    expect(mockCarritoLocal()[0].isConsultation).toBeFalse();
    expect(facturacionServiceSpy.cargarServicio).not.toHaveBeenCalled();
  });
});
