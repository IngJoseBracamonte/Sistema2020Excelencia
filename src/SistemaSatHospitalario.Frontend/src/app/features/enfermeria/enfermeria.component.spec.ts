import { ComponentFixture, TestBed } from '@angular/core/testing';
import { EnfermeriaComponent } from './enfermeria.component';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { AuthService } from '../../core/services/auth.service';
import { MedicoService } from '../../core/services/medico.service';
import { MultiSedeService } from '../../core/services/multi-sede.service';
import { PatientService } from '../../core/services/patient.service';
import { FacturacionService } from '../../core/services/facturacion.service';
import { signal } from '@angular/core';
import { of } from 'rxjs';

describe('EnfermeriaComponent - Dropdown DAR DE ALTA Tests', () => {
  let component: EnfermeriaComponent;
  let fixture: ComponentFixture<EnfermeriaComponent>;

  let mockAuthService: any;
  let mockMedicoService: any;
  let mockMultiSedeService: any;
  let mockPatientService: any;
  let mockFacturacionService: any;

  beforeEach(async () => {
    mockAuthService = {
      currentUser: signal({ id: 'user-1', username: 'enfermero1', role: 'Enfermero' })
    };

    mockMedicoService = {
      getMedicos: jasmine.createSpy('getMedicos').and.returnValue(of([]))
    };

    mockMultiSedeService = {
      activeSede: signal({ id: 'sede-1', nombre: 'Sede Principal' }),
      areas: signal([])
    };

    mockPatientService = {
      searchPatients: jasmine.createSpy('searchPatients').and.returnValue(of([]))
    };

    mockFacturacionService = {
      getCuentaPorId: jasmine.createSpy('getCuentaPorId').and.returnValue(of(null))
    };

    await TestBed.configureTestingModule({
      imports: [EnfermeriaComponent, HttpClientTestingModule],
      providers: [
        { provide: AuthService, useValue: mockAuthService },
        { provide: MedicoService, useValue: mockMedicoService },
        { provide: MultiSedeService, useValue: mockMultiSedeService },
        { provide: PatientService, useValue: mockPatientService },
        { provide: FacturacionService, useValue: mockFacturacionService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EnfermeriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe iniciar con el dropdown de DAR DE ALTA cerrado', () => {
    expect(component.isAltaDropdownOpen()).toBeFalse();
  });

  it('debe alternar el estado del dropdown con toggleAltaDropdown', () => {
    const mockEvent = new MouseEvent('click');
    spyOn(mockEvent, 'stopPropagation');

    component.toggleAltaDropdown(mockEvent);
    expect(component.isAltaDropdownOpen()).toBeTrue();
    expect(mockEvent.stopPropagation).toHaveBeenCalled();

    component.toggleAltaDropdown();
    expect(component.isAltaDropdownOpen()).toBeFalse();
  });

  it('debe cerrar el dropdown con closeAltaDropdown', () => {
    component.isAltaDropdownOpen.set(true);
    expect(component.isAltaDropdownOpen()).toBeTrue();

    component.closeAltaDropdown();
    expect(component.isAltaDropdownOpen()).toBeFalse();
  });

  it('debe cerrar el dropdown de DAR DE ALTA al iniciar un proceso de alta medica', () => {
    component.isAltaDropdownOpen.set(true);
    component.selectedAccount.set({
      cuentaId: 'acc-1',
      pacienteId: 'pac-1',
      pacienteNombre: 'Juan Perez',
      pacienteCedula: 'V-12345678',
      tipoIngreso: 'Hospitalizacion',
      convenioId: null,
      total: 0
    });

    component.iniciarAltaMedica(0); // Alta Normal
    expect(component.isAltaDropdownOpen()).toBeFalse();
  });

  it('debe calcular isAccountSolvent como true cuando la cuenta no tiene saldo pendiente', () => {
    component.selectedAccount.set({
      cuentaId: 'acc-1',
      pacienteId: 'pac-1',
      pacienteNombre: 'Juan Perez',
      pacienteCedula: 'V-12345678',
      tipoIngreso: 'Hospitalizacion',
      convenioId: null,
      total: 100,
      totalPagado: 100
    });
    expect(component.isAccountSolvent()).toBeTrue();
  });

  it('debe calcular isAccountSolvent como false cuando la cuenta tiene saldo pendiente', () => {
    component.selectedAccount.set({
      cuentaId: 'acc-2',
      pacienteId: 'pac-2',
      pacienteNombre: 'Maria Lopez',
      pacienteCedula: 'V-87654321',
      tipoIngreso: 'Hospitalizacion',
      convenioId: null,
      total: 250,
      totalPagado: 100
    });
    expect(component.isAccountSolvent()).toBeFalse();
  });
});

describe('EnfermeriaComponent - Médico Tratante en Ingreso', () => {
  let component: EnfermeriaComponent;
  let fixture: ComponentFixture<EnfermeriaComponent>;

  let mockAuthService: any;
  let mockMedicoService: any;
  let mockMultiSedeService: any;
  let mockPatientService: any;
  let mockFacturacionService: any;

  beforeEach(async () => {
    mockAuthService = {
      currentUser: signal({ id: 'user-1', username: 'enfermero1', role: 'Enfermero' })
    };

    mockMedicoService = {
      getMedicos: jasmine.createSpy('getMedicos').and.returnValue(of([])),
      getAll: jasmine.createSpy('getAll').and.returnValue(of([]))
    };

    mockMultiSedeService = {
      activeSede: signal({ id: 'sede-1', nombre: 'Sede Principal' }),
      areas: signal([])
    };

    mockPatientService = {
      searchPatients: jasmine.createSpy('searchPatients').and.returnValue(of([]))
    };

    mockFacturacionService = {
      getCuentaPorId: jasmine.createSpy('getCuentaPorId').and.returnValue(of(null)),
      abrirCuenta: jasmine.createSpy('abrirCuenta').and.returnValue(of({ cuentaId: 'acc-test' }))
    };

    await TestBed.configureTestingModule({
      imports: [EnfermeriaComponent, HttpClientTestingModule],
      providers: [
        { provide: AuthService, useValue: mockAuthService },
        { provide: MedicoService, useValue: mockMedicoService },
        { provide: MultiSedeService, useValue: mockMultiSedeService },
        { provide: PatientService, useValue: mockPatientService },
        { provide: FacturacionService, useValue: mockFacturacionService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EnfermeriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe inicializar medicoTratanteIngresoId como null', () => {
    expect(component.medicoTratanteIngresoId()).toBeNull();
  });

  it('debe resetear medicoTratanteIngresoId al abrir el modal de ingreso', () => {
    component.medicoTratanteIngresoId.set('some-medico-id');
    component.abrirModalIngreso();
    expect(component.medicoTratanteIngresoId()).toBeNull();
  });

  it('esMedicoTratanteRequerido debe ser false cuando el tipo es Emergencia', () => {
    component.nursingAreaFilter.set('Emergencia');
    expect(component.esMedicoTratanteRequerido()).toBeFalse();
  });

  it('esMedicoTratanteRequerido debe ser true cuando el tipo es Hospitalizacion', () => {
    component.nursingAreaFilter.set('Hospitalizacion');
    expect(component.esMedicoTratanteRequerido()).toBeTrue();
  });

  it('esMedicoTratanteRequerido debe ser true cuando el tipo es UCI', () => {
    component.nursingAreaFilter.set('UCI');
    expect(component.esMedicoTratanteRequerido()).toBeTrue();
  });

  it('no debe bloquear procesarIngreso en Emergencia sin médico tratante', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.medicoTratanteIngresoId.set(null);
    component.selectedPatientForIngreso.set({
      id: 'pac-1',
      nombre: 'Juan',
      apellidos: 'Perez',
      cedula: 'V-12345678'
    } as any);
    component.showNewPatientForm.set(false);

    component.procesarIngreso();

    // En emergencia avanza al step 2 (triage) sin error de médico
    expect(component.ingresoStep()).toBe(2);
    expect(component.errorMessage()).toBeNull();
  });

  it('debe permitir omitir el triage en emergencia abriendo la cuenta directamente cuando omitirTriage es true', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.omitirTriage.set(true);
    component.selectedPatientForIngreso.set({
      id: 'pac-1',
      nombre: 'Juan',
      apellidos: 'Perez',
      cedula: 'V-12345678'
    } as any);
    component.showNewPatientForm.set(false);

    spyOn<any>(component, 'abrirCuentaParaPaciente');

    component.procesarIngreso();

    expect(component.ingresoStep()).toBe(1);
    expect((component as any).abrirCuentaParaPaciente).toHaveBeenCalledWith('pac-1');
  });

  it('debe permitir omitir el triage desde el paso 2 con omitirTriageYAbrirCuenta()', () => {
    component.triageSelectedPatientId.set('pac-1');
    spyOn<any>(component, 'abrirCuentaParaPaciente');

    component.omitirTriageYAbrirCuenta();

    expect((component as any).abrirCuentaParaPaciente).toHaveBeenCalledWith('pac-1');
  });

  it('debe bloquear procesarIngreso en Hospitalizacion sin médico tratante', () => {
    component.nursingAreaFilter.set('Hospitalizacion');
    component.medicoTratanteIngresoId.set(null);
    component.selectedPatientForIngreso.set({
      id: 'pac-1',
      nombre: 'Juan',
      apellidos: 'Perez',
      cedula: 'V-12345678'
    } as any);
    component.showNewPatientForm.set(false);

    component.procesarIngreso();

    expect(component.errorMessage()).toBeTruthy();
    expect(component.errorMessage()!.toLowerCase()).toContain('médico tratante');
  });

  it('debe bloquear procesarIngreso en UCI sin médico tratante', () => {
    component.nursingAreaFilter.set('UCI');
    component.medicoTratanteIngresoId.set(null);
    component.selectedPatientForIngreso.set({
      id: 'pac-1',
      nombre: 'Juan',
      apellidos: 'Perez',
      cedula: 'V-12345678'
    } as any);
    component.showNewPatientForm.set(false);

    component.procesarIngreso();

    expect(component.errorMessage()).toBeTruthy();
    expect(component.errorMessage()!.toLowerCase()).toContain('médico tratante');
  });

  it('debe permitir procesarIngreso en Hospitalizacion con médico tratante seleccionado', () => {
    component.nursingAreaFilter.set('Hospitalizacion');
    component.medicoTratanteIngresoId.set('medico-guid-hosp');
    component.selectedPatientForIngreso.set({
      id: 'pac-1',
      nombre: 'Juan',
      apellidos: 'Perez',
      cedula: 'V-12345678'
    } as any);
    component.showNewPatientForm.set(false);

    component.procesarIngreso();

    // No debe haber error de médico (puede haber un loading state)
    const err = component.errorMessage();
    if (err) {
      expect(err.toLowerCase()).not.toContain('médico tratante');
    }
  });

  it('debe permitir procesarIngreso con nuevo paciente indicando solo cedula y nombre sin bloquear por apellidos o fecha de nacimiento', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.showNewPatientForm.set(true);
    component.newPatientData = {
      cedula: 'V-99887766',
      nombre: 'MARIA',
      apellidos: '',
      correo: '',
      tipoCorreo: '@gmail.com',
      fechaNacimiento: '',
      celular: '',
      sexo: 'F',
      codigoCelular: '0414',
      telefono: '',
      codigoTelefono: '0274',
      direccion: ''
    };

    mockPatientService.createPatient.and.returnValue(of({
      id: 'pac-new-1',
      cedula: 'V-99887766',
      nombre: 'MARIA'
    }));

    component.procesarIngreso();

    expect(component.errorMessage()).toBeNull();
    expect(mockPatientService.createPatient).toHaveBeenCalled();
    expect(component.ingresoStep()).toBe(2);
  });
});

describe('EnfermeriaComponent - Ordenamiento de Pacientes Activos por fecha más reciente primero', () => {
  let component: EnfermeriaComponent;
  let fixture: ComponentFixture<EnfermeriaComponent>;

  beforeEach(async () => {
    const mockAuthService = {
      currentUser: signal({ id: 'user-1', username: 'enfermero1', role: 'Enfermero' })
    };

    const mockMedicoService = {
      getMedicos: jasmine.createSpy('getMedicos').and.returnValue(of([])),
      getAll: jasmine.createSpy('getAll').and.returnValue(of([]))
    };

    const mockMultiSedeService = {
      activeSede: signal({ id: 'sede-1', nombre: 'Sede Principal' }),
      areas: signal([]),
      getAreasClinicas: jasmine.createSpy('getAreasClinicas').and.returnValue(of([]))
    };

    const mockPatientService = {
      searchPatients: jasmine.createSpy('searchPatients').and.returnValue(of([]))
    };

    const mockFacturacionService = {
      getCuentaPorId: jasmine.createSpy('getCuentaPorId').and.returnValue(of(null)),
      abrirCuenta: jasmine.createSpy('abrirCuenta').and.returnValue(of({ cuentaId: 'acc-test' }))
    };

    await TestBed.configureTestingModule({
      imports: [EnfermeriaComponent, HttpClientTestingModule],
      providers: [
        { provide: AuthService, useValue: mockAuthService },
        { provide: MedicoService, useValue: mockMedicoService },
        { provide: MultiSedeService, useValue: mockMultiSedeService },
        { provide: PatientService, useValue: mockPatientService },
        { provide: FacturacionService, useValue: mockFacturacionService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EnfermeriaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe ordenar filteredAccounts de más reciente a más antiguo por fechaCarga', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.dateFilter.set('todos');
    component.searchTerm.set('');

    const cuentaAntigua: any = {
      cuentaId: 'acc-antigua',
      pacienteId: 'pac-1',
      pacienteNombre: 'Paciente Antiguo',
      pacienteCedula: 'V-11111111',
      tipoIngreso: 'Emergencia',
      fechaCarga: '2026-09-12T08:00:00.000Z'
    };

    const cuentaReciente: any = {
      cuentaId: 'acc-reciente',
      pacienteId: 'pac-2',
      pacienteNombre: 'Paciente Reciente',
      pacienteCedula: 'V-22222222',
      tipoIngreso: 'Emergencia',
      fechaCarga: '2026-09-12T13:39:00.000Z'
    };

    component.activeAccounts.set([cuentaAntigua, cuentaReciente]);

    const resultado = component.filteredAccounts();
    expect(resultado).toHaveSize(2);
    expect(resultado[0].cuentaId).toBe('acc-reciente');
    expect(resultado[1].cuentaId).toBe('acc-antigua');
  });

  it('debe considerar fechaIngreso o fechaApertura cuando fechaCarga no esté definida', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.dateFilter.set('todos');

    const cuenta1: any = {
      cuentaId: 'acc-1',
      pacienteId: 'p-1',
      pacienteNombre: 'Paciente 1',
      pacienteCedula: 'V-101',
      tipoIngreso: 'Emergencia',
      fechaIngreso: '2026-09-10T10:00:00.000Z'
    };

    const cuenta2: any = {
      cuentaId: 'acc-2',
      pacienteId: 'p-2',
      pacienteNombre: 'Paciente 2',
      pacienteCedula: 'V-102',
      tipoIngreso: 'Emergencia',
      fechaApertura: '2026-09-12T15:00:00.000Z'
    };

    component.activeAccounts.set([cuenta1, cuenta2]);

    const resultado = component.filteredAccounts();
    expect(resultado[0].cuentaId).toBe('acc-2');
    expect(resultado[1].cuentaId).toBe('acc-1');
  });

  it('debe preservar el orden descendente de fechas al aplicar búsqueda por texto', () => {
    component.nursingAreaFilter.set('Emergencia');
    component.dateFilter.set('todos');
    component.searchTerm.set('JOSE');

    const cuentaJoseAntiguo: any = {
      cuentaId: 'acc-jose-1',
      pacienteId: 'p-1',
      pacienteNombre: 'Jose Perez',
      pacienteCedula: 'V-101',
      tipoIngreso: 'Emergencia',
      fechaCarga: '2026-09-11T10:00:00.000Z'
    };

    const cuentaJoseNuevo: any = {
      cuentaId: 'acc-jose-2',
      pacienteId: 'p-2',
      pacienteNombre: 'Jose Bracamonte',
      pacienteCedula: 'V-102',
      tipoIngreso: 'Emergencia',
      fechaCarga: '2026-09-12T13:39:00.000Z'
    };

    const cuentaOtro: any = {
      cuentaId: 'acc-otro',
      pacienteId: 'p-3',
      pacienteNombre: 'Carlos Gomez',
      pacienteCedula: 'V-103',
      tipoIngreso: 'Emergencia',
      fechaCarga: '2026-09-12T14:00:00.000Z'
    };

    component.activeAccounts.set([cuentaJoseAntiguo, cuentaOtro, cuentaJoseNuevo]);

    const resultado = component.filteredAccounts();
    expect(resultado).toHaveSize(2);
    expect(resultado[0].cuentaId).toBe('acc-jose-2');
    expect(resultado[1].cuentaId).toBe('acc-jose-1');
  });

  describe('submitAllCartItems - Contrato de Serialización JSON / Model Binding', () => {
    it('debe sanitizar campos Guid? y NUNCA enviar strings vacios "" en cuentaId, convenioId, sedeId, medicoId o areaClinicaId', () => {
      const httpPostSpy = spyOn((component as any).http, 'post').and.returnValue(of({ message: 'ok' }));

      // Configuramos una cuenta activa donde convenioId es null o vacío
      component.selectedAccount.set({
        cuentaId: 'e207908b-c66a-4d7c-bb23-e2ef64cefd07',
        pacienteId: '984eb83b-93ff-4112-9c96-03f1eb9c9b68',
        tipoIngreso: 'Emergencia',
        convenioId: null,
        subAreaClinica: ''
      } as any);

      // Sede sin seleccionar o con fallback en blanco
      (component as any).selectedSedeId.set('');
      (component as any).currentAreaSedeId.set('');

      // Carrito con items sin médico ni área clínica seleccionados
      component.cartItems.set([
        {
          servicioId: 'serv-1',
          descripcion: 'Inyección',
          precioBase: 10,
          honorario: 0,
          cantidad: 1,
          classification: 'Medicamento',
          medicoId: '',
          areaClinicaId: '',
          sedeId: ''
        } as any
      ]);

      component.submitAllCartItems();

      expect(httpPostSpy).toHaveBeenCalled();
      const calledUrl = httpPostSpy.calls.mostRecent().args[0];
      const payload = httpPostSpy.calls.mostRecent().args[1] as any;

      expect(calledUrl).toContain('/api/Billing/CargarServiciosMasivo');

      // Validaciones estrictas de contrato de datos para evitar HTTP 400 Bad Request por Model Binding
      expect(payload.cuentaId).toBe('e207908b-c66a-4d7c-bb23-e2ef64cefd07');
      expect(payload.convenioId).toBeNull();
      expect(payload.sedeId).toBeNull();
      expect(payload.sedeId).not.toBe('');
      expect(payload.convenioId).not.toBe('');

      expect(payload.items).toHaveSize(1);
      const itemPayload = payload.items[0];
      expect(itemPayload.medicoId).toBeNull();
      expect(itemPayload.medicoId).not.toBe('');
      expect(itemPayload.areaClinicaId).toBeNull();
      expect(itemPayload.areaClinicaId).not.toBe('');
      expect(itemPayload.sedeId).toBeNull();
      expect(itemPayload.sedeId).not.toBe('');
    });
  });

  describe('Reactividad de Stock y Filtro de Existencia en Carga de Insumos', () => {
    it('debe filtrar insumos con stock cero cuando soloConStock es true pero mantener servicios no inventariables', () => {
      component.servicesCatalog.set([
        {
          id: 'insumo-1',
          codigo: 'INS-001',
          descripcion: 'LAPIZ ELECTROBISTURI CON STOCK',
          precioUsd: 5.0,
          honorarioBase: 0,
          stockActual: 10,
          esInventariable: true,
          tipo: 'Insumo'
        } as any,
        {
          id: 'insumo-2',
          codigo: 'INS-002',
          descripcion: 'LAPIZ ELECTROBISTURI AGOTADO',
          precioUsd: 5.0,
          honorarioBase: 0,
          stockActual: 0,
          esInventariable: true,
          tipo: 'Insumo'
        } as any,
        {
          id: 'servicio-1',
          codigo: 'SRV-001',
          descripcion: 'ELECTROCARDIOGRAMA DE REPOSO',
          precioUsd: 15.0,
          honorarioBase: 5.0,
          stockActual: 0,
          esInventariable: false,
          tipo: 'Servicio'
        } as any
      ]);

      component.soloConStock.set(true);
      component.fastChargeSearchTerm.set('electro');
      component.reapplySearchFilter();

      const results = component.filteredServices();
      // Debe incluir insumo con stock > 0 y servicio no inventariable; debe excluir insumo con stock = 0
      expect(results).toHaveSize(2);
      expect(results.some(r => r.id === 'insumo-1')).toBeTrue();
      expect(results.some(r => r.id === 'servicio-1')).toBeTrue();
      expect(results.some(r => r.id === 'insumo-2')).toBeFalse();
    });

    it('debe deducir reactivamente el stock disponible considerando los items en el carrito local', () => {
      const itemCatalogo = {
        id: 'insumo-gasas',
        codigo: 'GAS-001',
        descripcion: 'GASAS ESTERILES 10X10',
        precioUsd: 2.0,
        honorarioBase: 0,
        stockActual: 8,
        esInventariable: true,
        tipo: 'Insumo'
      } as any;

      component.servicesCatalog.set([itemCatalogo]);
      component.selectedService.set(itemCatalogo);

      // Sin items en carrito: stock disponible = 8
      expect(component.selectedServiceStockDisponible()).toBe(8);

      // Agregamos 3 al carrito
      component.cartItems.set([
        {
          servicioId: 'insumo-gasas',
          descripcion: 'GASAS ESTERILES 10X10',
          cantidad: 3,
          precioBase: 2.0,
          honorario: 0,
          classification: 'Medicamento'
        } as any
      ]);

      // Stock disponible ahora es 8 - 3 = 5
      expect(component.selectedServiceStockDisponible()).toBe(5);

      // Verificamos reapplySearchFilter con stock efectivo
      component.fastChargeSearchTerm.set('gasas');
      component.reapplySearchFilter();
      const filtered = component.filteredServices();
      expect(filtered).toHaveSize(1);
      expect(filtered[0].stockActual).toBe(5);
    });

    it('debe alertar y bloquear si la cantidad solicitada supera el stock disponible en insumos inventariables', () => {
      const itemCatalogo = {
        id: 'insumo-guantes',
        codigo: 'GUA-001',
        descripcion: 'GUANTES QUIRURGICOS #7',
        precioUsd: 1.5,
        honorarioBase: 0,
        stockActual: 4,
        esInventariable: true,
        tipo: 'Insumo'
      } as any;

      component.selectedService.set(itemCatalogo);
      component.activeStepperMode.set('medicamento');
      component.cartItems.set([]);

      // Cantidad 3 <= 4 -> no supera
      component.fastChargeQuantity.set(3);
      expect(component.isQuantityExceedingStock()).toBeFalse();

      // Cantidad 5 > 4 -> supera el stock
      component.fastChargeQuantity.set(5);
      expect(component.isQuantityExceedingStock()).toBeTrue();
    });

    it('debe clasificar servicio clínico como Servicio y configurar activeStepperMode en servicio', () => {
      const servicioClinico = {
        id: 'srv-nebulizacion',
        codigo: 'SRV-NEB',
        descripcion: 'NEBULIZACIÓN ADULTO',
        precioUsd: 15.0,
        honorarioBase: 5.0,
        esInventariable: false,
        permiteFraccionamiento: false,
        requiereMedico: false,
        tipo: 'SERVICIO',
        editorType: 'SERVICIO'
      } as any;

      component.servicesCatalog.set([servicioClinico]);
      component.selectCatalogService(servicioClinico);

      expect(component.selectedService()).toEqual(servicioClinico);
      expect(component.activeStepperMode()).toBe('servicio');
      expect(component.currentStep()).toBe(2);
      expect(component.selectedMedicoId()).toBeNull();
      expect(component.precioFinalCalculado()).toBe(20.0);
    });

    it('debe permitir agregar un servicio al carrito con médico en null sin generar alerta', () => {
      const servicioClinico = {
        id: 'srv-cura',
        codigo: 'SRV-CUR',
        descripcion: 'CURACIÓN SIMPLE',
        precioUsd: 20.0,
        honorarioBase: 0,
        esInventariable: false,
        requiereMedico: false,
        tipo: 'SERVICIO'
      } as any;

      component.selectedAccount.set({
        cuentaId: 'cta-1',
        pacienteId: 'pac-1',
        pacienteNombre: 'JUAN PEREZ',
        tipoIngreso: 'Particular'
      } as any);

      component.selectedService.set(servicioClinico);
      component.activeStepperMode.set('servicio');
      component.selectedMedicoId.set(null);
      component.cartItems.set([]);

      spyOn(window, 'alert');

      component.addCurrentItemToCart();

      expect(window.alert).not.toHaveBeenCalled();
      expect(component.cartItems()).toHaveSize(1);
      expect(component.cartItems()[0].servicioId).toBe('srv-cura');
      expect(component.cartItems()[0].medicoId).toBeNull();
      expect(component.cartItems()[0].medicoNombre).toBeNull();
      expect(component.cartItems()[0].cantidad).toBe(1);
    });

    it('debe asociar el médico en el carrito si se selecciona un médico para el servicio', () => {
      const servicioClinico = {
        id: 'srv-sutura',
        codigo: 'SRV-SUT',
        descripcion: 'SUTURA MENOR',
        precioUsd: 30.0,
        honorarioBase: 25.0,
        esInventariable: false,
        requiereMedico: false,
        tipo: 'SERVICIO'
      } as any;

      component.selectedAccount.set({
        cuentaId: 'cta-1',
        pacienteId: 'pac-1',
        pacienteNombre: 'JUAN PEREZ',
        tipoIngreso: 'Particular'
      } as any);

      component.medicos.set([
        { id: 'med-strange', nombre: 'STEPHEN STRANGE', especialidad: 'CARDIOLOGÍA', activo: true, honorarioBase: 30 }
      ]);

      component.selectedService.set(servicioClinico);
      component.activeStepperMode.set('servicio');
      component.selectedMedicoId.set('med-strange');
      component.cartItems.set([]);

      component.addCurrentItemToCart();

      expect(component.cartItems()).toHaveSize(1);
      expect(component.cartItems()[0].medicoId).toBe('med-strange');
      expect(component.cartItems()[0].medicoNombre).toBe('STEPHEN STRANGE');
    });

    it('debe alertar y bloquear si se intenta agregar una Consulta sin médico tratante', () => {
      const consultaMedica = {
        id: 'c-cardio',
        codigo: 'MED-CAR',
        descripcion: 'CONSULTA CARDIOLOGÍA',
        precioUsd: 20.0,
        honorarioBase: 30.0,
        requiereMedico: true,
        tipo: 'CONSULTA'
      } as any;

      component.selectedAccount.set({
        cuentaId: 'cta-1',
        pacienteId: 'pac-1',
        pacienteNombre: 'JUAN PEREZ',
        tipoIngreso: 'Particular'
      } as any);

      component.selectedService.set(consultaMedica);
      component.activeStepperMode.set('consulta');
      component.selectedMedicoId.set(null);
      component.cartItems.set([]);

      spyOn(window, 'alert');

      component.addCurrentItemToCart();

      expect(window.alert).toHaveBeenCalledWith('Por favor, seleccione el médico tratante para la consulta.');
      expect(component.cartItems()).toHaveSize(0);
    });
  });

  describe('Combobox Dinámico de Áreas / Sedes Clínicas', () => {
    it('debe filtrar sedesClinicasActivas excluyendo principal, inactivas y cirugía no asistencial', () => {
      component.sedes.set([
        { id: 's-prin', codigo: 'SEDE-PRINCIPAL', nombre: 'Almacén Central', esPrincipal: true, activo: true, esAreaAtencion: false },
        { id: 's-emg', codigo: 'SEDE-EMG', nombre: 'Emergencia', esPrincipal: false, activo: true, tipoIngresoId: 4, tipoIngresoNombre: 'Emergencia', esAreaAtencion: true },
        { id: 's-ped', codigo: 'SEDE-PED', nombre: 'Pediatría', esPrincipal: false, activo: true, tipoIngresoId: 3, tipoIngresoNombre: 'Hospitalización', esAreaAtencion: true },
        { id: 's-uci-off', codigo: 'SEDE-UCI', nombre: 'UCI', esPrincipal: false, activo: false, tipoIngresoId: 5, tipoIngresoNombre: 'UCI', esAreaAtencion: true },
        { id: 's-qx', codigo: 'SEDE-CIRUGIA', nombre: 'Quirófano', esPrincipal: false, activo: true, esAreaAtencion: false }
      ]);

      const activas = component.sedesClinicasActivas();
      expect(activas).toHaveSize(2);
      expect(activas.map(s => s.id)).toEqual(['s-emg', 's-ped']);
    });

    it('debe filtrar pacientes por sedeId al cambiar combobox y mostrar todas las sedes activas con TODAS', () => {
      component.sedes.set([
        { id: 's-emg', codigo: 'SEDE-EMG', nombre: 'Emergencia', esPrincipal: false, activo: true, tipoIngresoId: 4, tipoIngresoNombre: 'Emergencia', esAreaAtencion: true },
        { id: 's-ped', codigo: 'SEDE-PED', nombre: 'Pediatría', esPrincipal: false, activo: true, tipoIngresoId: 3, tipoIngresoNombre: 'Hospitalización', esAreaAtencion: true }
      ]);
      component.activeAccounts.set([
        { cuentaId: 'c1', pacienteId: 'p1', pacienteNombre: 'Ana', pacienteCedula: '1', tipoIngreso: 'Emergencia', sedeId: 's-emg', convenioId: null, fechaCarga: '2026-10-01T10:00:00Z' },
        { cuentaId: 'c2', pacienteId: 'p2', pacienteNombre: 'Luis', pacienteCedula: '2', tipoIngreso: 'Hospitalización', sedeId: 's-ped', convenioId: null, fechaCarga: '2026-10-01T11:00:00Z' }
      ]);

      component.onFiltroSedeComboboxChange('s-ped');
      expect(component.selectedFiltroSedeId()).toBe('s-ped');
      expect(component.selectedSedeId()).toBe('s-ped');
      expect(component.filteredAccounts()).toHaveSize(1);
      expect(component.filteredAccounts()[0].cuentaId).toBe('c2');

      component.onFiltroSedeComboboxChange('TODAS');
      expect(component.selectedFiltroSedeId()).toBe('TODAS');
      expect(component.filteredAccounts()).toHaveSize(2);
      expect(component.type()).toBe('Hospitalizacion');
    });
  });
});


