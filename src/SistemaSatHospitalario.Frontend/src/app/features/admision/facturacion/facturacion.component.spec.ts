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
    specialtyServiceSpy = jasmine.createSpyObj('SpecialtyService', ['getSpecialties']);
    catalogServiceSpy = jasmine.createSpyObj('CatalogService', ['getCatalog']);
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
      especialidadesFull: signal([]),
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
        { provide: ActivatedRoute, useValue: { queryParams: of({ type: 'Particular' }) } }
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

  it('debe agregar consulta directamente por orden de llegada sin horaCita al usar agregarConsultaSeleccionada', () => {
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

    (mockBillingFacade.medicosFiltrados as ReturnType<typeof signal<any[]>>).set([
      { id: 'med-1', nombre: 'DRA. KARELIS RAMIREZ', honorarioBase: 20 }
    ]);
    mockServicesCatalog.set([consultaItem]);
    component.suggestedServices.set([consultaItem]);
    mockSelectedMedicoId.set('med-1');

    component.agregarConsultaSeleccionada();

    expect(mockCarritoLocal()).toHaveSize(1);
    expect(mockCarritoLocal()[0].medicoId).toBe('med-1');
    expect(mockCarritoLocal()[0].horaCita).toBeUndefined();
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

  it('debe permitir establecer manualmente una fecha de vencimiento y recalcular los días', () => {
    const today = new Date();
    const target = new Date(today.getFullYear(), today.getMonth(), today.getDate() + 20);
    const y = target.getFullYear();
    const m = String(target.getMonth() + 1).padStart(2, '0');
    const d = String(target.getDate()).padStart(2, '0');
    const targetStr = `${y}-${m}-${d}`;

    component.onFechaVencimientoChange(targetStr);

    expect(component.getFechaVencimientoValue()).toBe(targetStr);
    expect(component.docMetadata().diasLiquidar).toBe(20);
    expect(component.validarCompromisoForm().valido).toBeTrue();
  });

  it('debe sincronizar fechaVencimiento al seleccionar días rápidos con setDiasLiquidar', () => {
    const today = new Date();
    const expected = new Date(today.getFullYear(), today.getMonth(), today.getDate() + 15);
    const expectedStr = `${expected.getFullYear()}-${String(expected.getMonth() + 1).padStart(2, '0')}-${String(expected.getDate()).padStart(2, '0')}`;

    component.setDiasLiquidar(15);

    expect(component.docMetadata().diasLiquidar).toBe(15);
    expect(component.getFechaVencimientoValue()).toBe(expectedStr);
  });

  it('debe rechazar fechas de vencimiento anteriores a hoy o inválidas', () => {
    const today = new Date();
    const past = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 2);
    const pastStr = `${past.getFullYear()}-${String(past.getMonth() + 1).padStart(2, '0')}-${String(past.getDate()).padStart(2, '0')}`;

    component.onFechaVencimientoChange(pastStr);
    expect(component.validarCompromisoForm().valido).toBeFalse();

    component.onFechaVencimientoChange('2027-02-31');
    expect(component.validarCompromisoForm().valido).toBeFalse();
  });
});
