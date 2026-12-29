import { ComponentFixture, TestBed } from '@angular/core/testing';
import { CierreCuentaComponent } from './cierre-cuenta.component';
import { ActivatedRoute, Router } from '@angular/router';
import { AdminBillingService } from '../../../core/services/admin-billing.service';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { PatientService } from '../../../core/services/patient.service';
import { AuthService } from '../../../core/services/auth.service';
import { PrintService } from '../../../core/services/print.service';
import { ConveniosService } from '../../../core/services/convenios.service';
import { SettingsService } from '../../../core/services/settings.service';
import { of, throwError } from 'rxjs';
import { signal } from '@angular/core';
import { HttpClientTestingModule } from '@angular/common/http/testing';

describe('CierreCuentaComponent', () => {
  let component: CierreCuentaComponent;
  let fixture: ComponentFixture<CierreCuentaComponent>;

  let mockActivatedRoute: any;
  let mockRouter: any;
  let mockAdminBillingService: any;
  let mockFacturacionService: any;
  let mockPatientService: any;
  let mockAuthService: any;
  let mockPrintService: any;
  let mockConveniosService: any;
  let mockSettingsService: any;

  const mockAccounts: any[] = [
    {
      cuentaId: 'account-1',
      pacienteId: 'patient-1',
      pacienteNombre: 'Marcus Elias',
      pacienteCedula: '884-29A-11',
      fechaCarga: '2026-06-08T08:00:00',
      estado: 'Abierta',
      tipoIngreso: 'Hospitalizacion',
      total: 1000,
      detalles: [
        {
          id: 'detail-1',
          servicioId: 'service-1',
          descripcion: 'Habitacion Estandar',
          precio: 500,
          honorario: 0,
          cantidad: 2,
          tipoServicio: 'HOSP',
          fechaCarga: '2026-06-08T08:00:00'
        }
      ]
    }
  ];

  beforeEach(async () => {
    mockActivatedRoute = {
      params: of({ type: 'Hospitalizacion' }),
      queryParams: of({})
    };

    mockRouter = jasmine.createSpyObj('Router', ['navigate']);

    mockAdminBillingService = jasmine.createSpyObj('AdminBillingService', [
      'getCuentasAdministrativas',
      'updateCuentaAdministrativa',
      'actualizarCortesiaDetalle',
      'actualizarMedicoTratante',
      'descargarCorteCuentaPdf'
    ]);
    mockAdminBillingService.getCuentasAdministrativas.and.returnValue(of(mockAccounts));
    mockAdminBillingService.updateCuentaAdministrativa.and.returnValue(of({ success: true }));
    mockAdminBillingService.actualizarCortesiaDetalle.and.returnValue(of({ message: 'ok' }));
    mockAdminBillingService.actualizarMedicoTratante.and.returnValue(of({ success: true }));
    mockAdminBillingService.descargarCorteCuentaPdf.and.returnValue(of(new Blob(['pdf'])));

    mockFacturacionService = jasmine.createSpyObj('FacturacionService', ['closeAccount']);
    mockFacturacionService.closeAccount.and.returnValue(of({ reciboId: 'recibo-1', id: 'recibo-1' }));

    mockPatientService = jasmine.createSpyObj('PatientService', ['searchPatients']);
    mockPatientService.searchPatients.and.returnValue(of([{
      id: 'patient-1',
      cedula: '884-29A-11',
      nombre: 'Marcus',
      apellidos: 'Elias',
      celular: '555-0192',
      fechaNacimiento: '1981-11-04'
    }]));

    mockAuthService = {
      currentUser: signal({ id: 'user-1', username: 'admin', role: 'Administrador' }),
      isAdministrador: () => true,
      isCajero: () => true,
      isAdmin: () => true,
      isParticularAssistant: () => true,
      isInsuranceAssistant: () => true,
      isHospitalAssistant: () => true,
      isEmergencyAssistant: () => true
    };

    mockPrintService = jasmine.createSpyObj('PrintService', ['generateReceiptHtml']);

    mockConveniosService = jasmine.createSpyObj('ConveniosService', ['getAll']);
    mockConveniosService.getAll.and.returnValue(of([]));

    mockSettingsService = jasmine.createSpyObj('SettingsService', ['getTasa', 'updateTasa']);
    mockSettingsService.getTasa.and.returnValue(of({ monto: 36.5 }));

    await TestBed.configureTestingModule({
      imports: [CierreCuentaComponent, HttpClientTestingModule],
      providers: [
        { provide: ActivatedRoute, useValue: mockActivatedRoute },
        { provide: Router, useValue: mockRouter },
        { provide: AdminBillingService, useValue: mockAdminBillingService },
        { provide: FacturacionService, useValue: mockFacturacionService },
        { provide: PatientService, useValue: mockPatientService },
        { provide: AuthService, useValue: mockAuthService },
        { provide: PrintService, useValue: mockPrintService },
        { provide: ConveniosService, useValue: mockConveniosService },
        { provide: SettingsService, useValue: mockSettingsService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(CierreCuentaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente el componente', () => {
    expect(component).toBeTruthy();
  });

  it('debe cargar la lista de cuentas abiertas al inicializar', () => {
    expect(mockAdminBillingService.getCuentasAdministrativas).toHaveBeenCalledWith(undefined, 'Hospitalizacion', 'Abierta');
    expect(component.accounts()).toHaveSize(1);
    expect(component.accounts()[0].pacienteNombre).toBe('Marcus Elias');
  });

  it('no debe presentar un médico de detalle como si ya estuviera guardado en la cuenta', () => {
    const cuenta = {
      ...mockAccounts[0],
      medicoId: null,
      detalles: [{ ...mockAccounts[0].detalles[0], medicoResponsableId: 'doctor-detail-1' }]
    };

    component.selectAccount(cuenta);

    expect(component.medicoTratanteId()).toBeNull();
  });

  it('debe persistir el médico tratante seleccionado y sincronizar la cuenta', async () => {
    const cuenta = { ...mockAccounts[0], medicoId: null };
    component.selectAccount(cuenta);

    component.onMedicoTratanteChange('doctor-1');
    await new Promise(resolve => setTimeout(resolve, 0));

    expect(mockAdminBillingService.actualizarMedicoTratante)
      .toHaveBeenCalledWith('account-1', { medicoId: 'doctor-1' });
    expect(component.selectedAccount()?.medicoId).toBe('doctor-1');
    expect(component.accounts()[0].medicoId).toBe('doctor-1');
    expect(component.isSavingMedicoTratante()).toBeFalse();
  });

  it('debe filtrar pacientes por nombre o cédula en la antesala', () => {
    component.searchTerm.set('Marcus');
    expect(component.filteredAccounts()).toHaveSize(1);

    component.searchTerm.set('999-99');
    expect(component.filteredAccounts()).toHaveSize(0);

    component.searchTerm.set('884-29A-11');
    expect(component.filteredAccounts()).toHaveSize(1);
  });

  it('debe calcular correctamente el desglose financiero del cierre', () => {
    // Seleccionar cuenta para activar el panel
    component.selectAccount(mockAccounts[0]);

    // Subtotal = 1000
    expect(component.subtotalServicios()).toBe(1000);
    // Total General = 1000
    expect(component.totalGeneral()).toBe(1000);
    // Paciente Particular (sin seguro) -> Cobertura = 0, neto a pagar = 1000
    expect(component.totalAPagarPaciente()).toBe(1000);
  });

  it('debe calcular correctamente los dias de estancia', () => {
    component.selectAccount(mockAccounts[0]);
    // Fecha de ingreso: 2026-06-08T08:00:00Z
    // Forzamos fecha de egreso al 2026-06-11
    component.fechaEgreso.set('2026-06-11');
    component.horaEgreso.set('08:00');

    // Días de estancia = 3 días
    expect(component.diasEstancia()).toBe(3);
  });

  it('debe llamar a closeAccount con los parametros de cierre y pagos', () => {
    component.selectAccount(mockAccounts[0]);
    component.nuevoPagoMetodo.set('Particular - Tarjeta de Crédito/Débito');
    component.nuevoPagoReferencia.set('REF-111');
    component.nuevoPagoMontoMoneda.set(1000);
    component.agregarPago();

    component.procesarCierre();

    expect(mockFacturacionService.closeAccount).toHaveBeenCalledWith(jasmine.objectContaining({
      cuentaId: 'account-1',
      usuarioCajero: 'admin',
      tasaCambio: 36.5,
      mantenerCuentaAbierta: false,
      confirmarEgresoDefinitivo: true
    }));
  });

  it('debe registrar pago del 100% manteniendo cuenta abierta cuando se usa registrarPagoCuentaAbierta', () => {
    component.selectAccount(mockAccounts[0]);
    component.nuevoPagoMetodo.set('Particular - Tarjeta de Crédito/Débito');
    component.nuevoPagoReferencia.set('REF-100-PCT');
    component.nuevoPagoMontoMoneda.set(1000);
    component.agregarPago();

    component.registrarPagoCuentaAbierta();

    expect(mockFacturacionService.closeAccount).toHaveBeenCalledWith(jasmine.objectContaining({
      cuentaId: 'account-1',
      mantenerCuentaAbierta: true,
      cerrarConSaldoPendiente: false,
      confirmarEgresoDefinitivo: false
    }));
  });

  it('debe mostrar el panel de acciones de caja cuando el tipo es Hospitalizacion', () => {
    component.type.set('Hospitalizacion');
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;
    const actionsBox = compiled.querySelector('a[routerLink="/cxc"]');
    expect(actionsBox).toBeTruthy();
  });

  it('debe permitir buscar y seleccionar un Insumo en el catálogo rápido', () => {
    const mockInsumo = {
      id: 'insumo-1',
      codigo: 'INS-BIS-15',
      descripcion: 'BISTURI 15',
      precioUsd: 10,
      tipo: 'MEDICAMENTO',
      tipoServicioId: 5,
      permiteFraccionamiento: false,
      unidadMedida: 'UNIDAD'
    };

    component.servicesCatalog.set([mockInsumo]);
    component.onFastChargeSearchChange('BIS');

    expect(component.filteredServices()).toHaveSize(1);
    expect(component.filteredServices()[0].codigo).toBe('INS-BIS-15');

    component.selectCatalogService(mockInsumo as any);

    expect(component.selectedService()).toEqual(mockInsumo as any);
    expect(component.activeStepperMode()).toBe('medicamento');
    expect(component.currentStep()).toBe(2);
  });

  it('debe agregar insumo al carro de carga y calcular el total correctamente', () => {
    component.selectAccount(mockAccounts[0]);
    const mockInsumo = {
      id: 'insumo-1',
      codigo: 'INS-BIS-15',
      descripcion: 'BISTURI 15',
      precioUsd: 10,
      tipo: 'MEDICAMENTO',
      tipoServicioId: 5,
      permiteFraccionamiento: false,
      unidadMedida: 'UNIDAD'
    };

    component.selectCatalogService(mockInsumo as any);
    component.fastChargeQuantity.set(3);
    component.addCurrentItemToCart();

    expect(component.cartItems()).toHaveSize(1);
    expect(component.cartItems()[0].cantidad).toBe(3);
    expect(component.cartItems()[0].precioBase).toBe(10);
    expect(component.cartTotalUSD()).toBe(30);
  });

  it('debe ordenar filteredAccounts de más reciente a más antiguo', () => {
    const accAntigua: any = {
      cuentaId: 'acc-1',
      pacienteNombre: 'Juan Antiguo',
      pacienteCedula: '111',
      fechaCarga: '2026-09-10T08:00:00.000Z'
    };
    const accReciente: any = {
      cuentaId: 'acc-2',
      pacienteNombre: 'Pedro Reciente',
      pacienteCedula: '222',
      fechaCarga: '2026-09-12T14:00:00.000Z'
    };

    component.accounts.set([accAntigua, accReciente]);
    component.searchTerm.set('');

    const resultado = component.filteredAccounts();
    expect(resultado[0].cuentaId).toBe('acc-2');
    expect(resultado[1].cuentaId).toBe('acc-1');
  });

  describe('Edición de Detalles de Servicios Acumulados', () => {
    it('debe inicializar la edición de un detalle con los valores correctos', () => {
      const detalle = mockAccounts[0].detalles[0];
      component.iniciarEdicionDetalle(detalle);

      expect(component.selectedDetailToEdit()).toEqual(detalle);
      expect(component.editPrecio).toBe(500);
      expect(component.editHonorario).toBe(0);
      expect(component.editCantidad).toBe(2);
      expect(component.modalErrorMessage()).toBeNull();
    });

    it('debe cancelar la edición de un detalle y cerrar el modal', () => {
      const detalle = mockAccounts[0].detalles[0];
      component.iniciarEdicionDetalle(detalle);
      expect(component.selectedDetailToEdit()).not.toBeNull();

      component.cancelarEdicionDetalle();

      expect(component.selectedDetailToEdit()).toBeNull();
      expect(component.modalErrorMessage()).toBeNull();
    });

    it('debe rechazar guardar edición si la cantidad es menor o igual a 0', () => {
      component.selectAccount(mockAccounts[0]);
      const detalle = mockAccounts[0].detalles[0];
      component.iniciarEdicionDetalle(detalle);
      component.editCantidad = 0;

      component.guardarEdicionDetalle();

      expect(component.modalErrorMessage()).toBe('La cantidad debe ser mayor a 0.');
      expect(mockAdminBillingService.updateCuentaAdministrativa).not.toHaveBeenCalled();
    });

    it('debe guardar la edición sanitizando valores con coma y actualizando la cuenta reactivamente', () => {
      component.selectAccount(mockAccounts[0]);
      const detalle = mockAccounts[0].detalles[0];
      component.iniciarEdicionDetalle(detalle);
      component.editPrecio = '650,50' as any;
      component.editCantidad = 3;

      component.guardarEdicionDetalle();

      expect(mockAdminBillingService.updateCuentaAdministrativa).toHaveBeenCalledWith({
        cuentaId: 'account-1',
        correccionesPrecios: [
          {
            detalleId: 'detail-1',
            nuevoPrecio: 650.5,
            nuevoHonorario: 0,
            nuevaCantidad: 3
          }
        ]
      });

      expect(component.selectedDetailToEdit()).toBeNull();
      const updatedDetalle = component.selectedAccount()?.detalles?.find(d => d.id === 'detail-1');
      expect(updatedDetalle?.precio).toBe(650.5);
      expect(updatedDetalle?.cantidad).toBe(3);
    });

    it('debe manejar error al guardar edición mostrando el mensaje contextual en el modal', () => {
      mockAdminBillingService.updateCuentaAdministrativa.and.returnValue(
        throwError(() => ({ error: { Error: 'Acceso denegado al registrar auditoría' } }))
      );

      component.selectAccount(mockAccounts[0]);
      const detalle = mockAccounts[0].detalles[0];
      component.iniciarEdicionDetalle(detalle);

      component.guardarEdicionDetalle();

      expect(component.modalErrorMessage()).toBe('Acceso denegado al registrar auditoría');
      expect(component.selectedDetailToEdit()).not.toBeNull();
    });

    it('debe clasificar un servicio clínico como Servicio y permitir médico en null al agregarlo al carro', () => {
      component.selectAccount(mockAccounts[0]);
      const mockServicio = {
        id: 'srv-terapia',
        codigo: 'SRV-TER',
        descripcion: 'TERAPIA RESPIRATORIA',
        precioUsd: 40,
        honorarioBase: 10,
        tipo: 'SERVICIO',
        editorType: 'SERVICIO',
        esInventariable: false,
        requiereMedico: false
      };

      component.servicesCatalog.set([mockServicio as any]);
      component.selectCatalogService(mockServicio as any);

      expect(component.activeStepperMode()).toBe('servicio');
      expect(component.selectedMedicoId()).toBeNull();
      expect(component.precioFinalCalculado()).toBe(50);

      spyOn(window, 'alert');
      component.cartItems.set([]);
      component.addCurrentItemToCart();

      expect(window.alert).not.toHaveBeenCalled();
      expect(component.cartItems()).toHaveSize(1);
      expect(component.cartItems()[0].servicioId).toBe('srv-terapia');
      expect(component.cartItems()[0].medicoId).toBeNull();
    });

    it('debe resolver la ubicación y cama actual del paciente seleccionado', () => {
      component.selectAccount(mockAccounts[0]);
      component.allCamas.set([
        {
          camaId: 'cama-101',
          id: 'cama-101',
          cuentaId: 'account-1',
          nombre: 'Habitación 101',
          codigo: 'HAB-101',
          sedeNombre: 'HOSPITALIZACIÓN'
        }
      ]);

      expect(component.obtenerUbicacionActual()).toBe('HOSPITALIZACIÓN');
      expect(component.obtenerCamaActual()).toBe('Habitación 101 (HAB-101)');
    });

    it('debe manejar apertura, cierre y finalización del modal de traslado de paciente', () => {
      component.selectAccount(mockAccounts[0]);
      expect(component.showTrasladoModal()).toBeFalse();

      component.abrirModalTraslado();
      expect(component.showTrasladoModal()).toBeTrue();

      component.cerrarModalTraslado();
      expect(component.showTrasladoModal()).toBeFalse();

      spyOn(component, 'loadOpenAccounts');
      spyOn(component, 'loadCamasDisponibles');

      component.abrirModalTraslado();
      component.onTrasladoFinalizado('Traslado completado con éxito');

      expect(component.showTrasladoModal()).toBeFalse();
      expect(component.actionMessage()).toBe('Traslado completado con éxito');
      expect(component.loadOpenAccounts).toHaveBeenCalled();
      expect(component.loadCamasDisponibles).toHaveBeenCalled();
    });

    it('debe filtrar médicos tomando prefijo de 4 caracteres (CIRU) para incluir tanto CIRUJANO como CIRUGIA', () => {
      component.selectedService.set({
        id: 'srv-cirugia',
        descripcion: 'INTERVENCIÓN QUIRÚRGICA DE CIRUGÍA GENERAL',
        tipo: 'CIRUGIA',
        precioUsd: 1800,
        honorarioBase: 1100
      } as any);

      component.medicos.set([
        { id: 'med-1', nombre: 'DRA. IVONNE ZEA', especialidad: 'CIRUGIA GENERAL' } as any,
        { id: 'med-2', nombre: 'DR. ENYELBETH', especialidad: 'CIRUJANO GENERAL' } as any,
        { id: 'med-3', nombre: 'DR. PEDIATRA', especialidad: 'PEDIATRIA' } as any
      ]);

      const filtrados = component.medicosFiltrados();
      expect(filtrados).toHaveSize(2);
      expect(filtrados.some(m => m.nombre === 'DRA. IVONNE ZEA')).toBeTrue();
      expect(filtrados.some(m => m.nombre === 'DR. ENYELBETH')).toBeTrue();
    });

    it('debe permitir omitir el triage al registrar ingreso de Emergencia cuando omitirTriage es true', () => {
      component.type.set('Emergencia');
      component.omitirTriage.set(true);
      component.selectedPatientForIngreso.set({ id: 'paciente-123', nombre: 'JUAN', apellido: 'PEREZ' } as any);

      spyOn<any>(component, 'abrirCuentaParaPaciente');

      component.procesarIngreso();

      expect(component.ingresoStep()).toBe(1);
      expect((component as any).abrirCuentaParaPaciente).toHaveBeenCalledWith('paciente-123');
    });

    it('debe permitir omitir el triage desde el paso 2 mediante omitirTriageYAbrirCuenta()', () => {
      component.triageSelectedPatientId.set('paciente-456');
      spyOn<any>(component, 'abrirCuentaParaPaciente');

      component.omitirTriageYAbrirCuenta();

      expect((component as any).abrirCuentaParaPaciente).toHaveBeenCalledWith('paciente-456');
    });
  });

  describe('Abonos multidivisa (USD + Bs) con restante reactivo', () => {
    beforeEach(() => {
      component.metodosPagoDb.set([
        { nombre: 'Efectivo Dólar ($)', valor: 'Efectivo Dólar ($)', grupoMoneda: 1 },
        { nombre: 'Pago Móvil', valor: 'Pago Móvil', grupoMoneda: 2 }
      ]);
      component.selectAccount(mockAccounts[0]);
    });

    it('debe identificar la moneda del método seleccionado y su símbolo', () => {
      component.nuevoPagoMetodo.set('Pago Móvil');
      expect(component.esMetodoNuevoPagoEnBs()).toBeTrue();
      expect(component.simboloMonedaNuevoPago()).toBe('Bs.');

      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      expect(component.esMetodoNuevoPagoEnBs()).toBeFalse();
      expect(component.simboloMonedaNuevoPago()).toBe('$');
    });

    it('debe calcular el equivalente en USD del monto ingresado en Bs con la tasa del día', () => {
      component.nuevoPagoMetodo.set('Pago Móvil');
      component.nuevoPagoMontoMoneda.set(3650); // 3650 Bs / 36.5 = 100 USD

      expect(component.equivalenteUsdNuevoPago()).toBe(100);
    });

    it('debe mantener el equivalente igual al monto cuando el método es en dólares', () => {
      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      component.nuevoPagoMontoMoneda.set(550);

      expect(component.equivalenteUsdNuevoPago()).toBe(550);
    });

    it('debe descontar correctamente un pago mixto (550 USD + Bs) del total a pagar', () => {
      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      component.nuevoPagoMontoMoneda.set(550);
      component.agregarPago();

      component.nuevoPagoMetodo.set('Pago Móvil');
      component.nuevoPagoMontoMoneda.set(3650);
      component.agregarPago();

      expect(component.pagos()).toHaveSize(2);
      expect(component.totalPagadoLocal()).toBe(650);
      expect(component.totalAPagarPaciente()).toBe(350);
    });

    it('debe proyectar el restante tras el pago en edición antes de agregarlo', () => {
      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      component.nuevoPagoMontoMoneda.set(550);
      component.agregarPago();

      component.nuevoPagoMetodo.set('Pago Móvil');
      component.nuevoPagoMontoMoneda.set(3650);

      expect(component.restanteTrasNuevoPago()).toBe(350);
    });

    it('debe sugerir el restante en la moneda del método (Bs = USD * tasa)', () => {
      component.nuevoPagoMetodo.set('Pago Móvil');
      expect(component.restanteEnMonedaNuevoPago()).toBe(36500);

      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      expect(component.restanteEnMonedaNuevoPago()).toBe(1000);
    });

    it('debe aceptar coma o punto como separador decimal al digitar el monto', () => {
      component.onMontoNuevoPagoChange('12,5');
      expect(component.nuevoPagoMontoMoneda()).toBe(12.5);

      component.onMontoNuevoPagoChange('7.25');
      expect(component.nuevoPagoMontoMoneda()).toBe(7.25);

      component.onMontoNuevoPagoChange('abc');
      expect(component.nuevoPagoMontoMoneda()).toBe(0);
    });

    it('debe identificar si un pago ya agregado fue registrado en Bs para mostrar su equivalente', () => {
      expect(component.esPagoEnBs({ metodoPago: 'Pago Móvil', referenciaBancaria: '', montoAbonadoMoneda: 3650, equivalenteAbonadoBase: 100 })).toBeTrue();
      expect(component.esPagoEnBs({ metodoPago: 'Efectivo Dólar ($)', referenciaBancaria: '', montoAbonadoMoneda: 50, equivalenteAbonadoBase: 50 })).toBeFalse();
    });

    it('debe exponer el pagado previo de la cuenta para el desglose', () => {
      component.selectAccount({ ...mockAccounts[0], totalPagado: 300 });
      expect(component.totalPagadoPrevio()).toBe(300);
      expect(component.totalAPagarPaciente()).toBe(700);
    });

    it('debe saldar la cuenta (totalAPagarPaciente = 0) cuando el saldo restante es <= 0.005 USD (ej. 0.001 USD residual)', () => {
      component.selectAccount({ ...mockAccounts[0], totalPagado: 999.999 });
      expect(component.totalAPagarPaciente()).toBe(0);
    });

    it('debe proyectar restanteTrasNuevoPago = 0 cuando el nuevo pago deja un residuo <= 0.005 USD', () => {
      component.selectAccount(mockAccounts[0]); // 1000 USD
      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      component.nuevoPagoMontoMoneda.set(999.998); // deja 0.002 USD residual
      expect(component.restanteTrasNuevoPago()).toBe(0);
    });

    it('debe mostrar avisoSobrepasoPago cuando los pagos del carrito superan el saldo pendiente en más de 0.005 USD', () => {
      component.selectAccount({ ...mockAccounts[0], totalPagado: 400 }); // Restante = 600 USD
      expect(component.avisoSobrepasoPago()).toBeNull();

      component.nuevoPagoMetodo.set('Efectivo Dólar ($)');
      component.nuevoPagoMontoMoneda.set(600.003); // Dentro de tolerancia <= 0.005
      component.agregarPago();
      expect(component.avisoSobrepasoPago()).toBeNull();

      component.nuevoPagoMontoMoneda.set(100); // Total carrito = 700.003 > 600 + 0.005
      component.agregarPago();
      expect(component.avisoSobrepasoPago()).toContain('supera el saldo restante');
    });

    it('debe actualizar reactivamente el saldo y pagos previos cuando SignalrService emite ReceiveARUpdate', () => {
      component.selectAccount({ ...mockAccounts[0], totalPagado: 0, saldoPendiente: 1000 });
      const signalr = (component as any).signalrService;

      signalr.incomingARUpdates.set({
        arId: 'ar-1',
        cuentaId: 'account-1',
        montoTotal: 1000,
        montoPagado: 450,
        saldoPendiente: 550,
        estado: 'Parcial'
      });
      fixture.detectChanges();

      expect(component.selectedAccount()?.totalPagado).toBe(450);
      expect(component.selectedAccount()?.saldoPendiente).toBe(550);
      expect(component.totalAPagarPaciente()).toBe(550);
      expect(component.actionMessage()).toContain('450.00');
    });

    it('debe mostrar columna "Omitir en Corte" y actualizar ítem a $0.00 al omitirlo del Corte de Cuenta', () => {
      component.selectAccount(mockAccounts[0]);
      component.mostrarDetalleItems.set(true);
      fixture.detectChanges();

      const headerText = (fixture.nativeElement as HTMLElement).textContent || '';
      expect(headerText).toContain('Omitir en Corte');
      expect(headerText).not.toContain('Cortesía');

      const detail = mockAccounts[0].detalles[0];
      component.toggleCortesiaDetalle(detail, true);
      expect(mockAdminBillingService.actualizarCortesiaDetalle).toHaveBeenCalledWith(detail.id, true);
      expect(component.actionMessage()).toContain('colocado en $0.00 y omitido del Corte de Cuenta');
    });

    it('debe filtrar cuentas y camas disponibles dinámicamente por Sede seleccionada en el combobox y soportar TODAS', () => {
      component.sedes.set([
        { id: 's-prin', codigo: 'SEDE-PRINCIPAL', nombre: 'Almacén Central', esPrincipal: true, activo: true, esAreaAtencion: false },
        { id: 's-ped', codigo: 'SEDE-PED', nombre: 'Pediatría', esPrincipal: false, activo: true, tipoIngresoId: 3, tipoIngresoCodigo: 'HOSPITALIZACION', tipoIngresoNombre: 'Hospitalización', esAreaAtencion: true },
        { id: 's-uci', codigo: 'SEDE-UCI', nombre: 'UCI', esPrincipal: false, activo: true, tipoIngresoId: 5, tipoIngresoCodigo: 'UCI', tipoIngresoNombre: 'UCI', esAreaAtencion: true }
      ]);
      component.camasDisponibles.set([
        { camaId: 'c1', codigo: 'PED-1', nombre: 'Cama Pediatría 1', sedeId: 's-ped', estado: 'Disponible' },
        { camaId: 'c2', codigo: 'UCI-1', nombre: 'Cama UCI 1', sedeId: 's-uci', estado: 'Disponible' }
      ]);

      component.onFiltroSedeCierreChange('s-uci');
      expect(component.type()).toBe('UCI');
      expect(component.esFlujoClinico()).toBeTrue();
      expect(mockAdminBillingService.getCuentasAdministrativas).toHaveBeenCalledWith(undefined, 'UCI', 'Abierta', 's-uci');
      expect(component.camasDisponiblesFiltradas().map(c => c.camaId)).toEqual(['c2']);

      component.onFiltroSedeCierreChange('TODAS');
      expect(component.type()).toBe('Clinicas');
      expect(component.esFlujoClinico()).toBeTrue();
      expect(component.effectiveAdmissionType()).toBe('Hospitalizacion');
      expect(component.camasDisponiblesFiltradas()).toHaveSize(2);
    });
  });
});


