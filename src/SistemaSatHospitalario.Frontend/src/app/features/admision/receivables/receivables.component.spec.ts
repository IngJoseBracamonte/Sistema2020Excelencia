import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { signal } from '@angular/core';
import { ReceivablesComponent } from './receivables.component';
import { ReceivablesService, PendingAR } from '../../../core/services/receivables.service';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { SignalrService, ARUpdate } from '../../../core/services/signalr.service';
import { ActivatedRoute } from '@angular/router';

describe('ReceivablesComponent', () => {
  let component: ReceivablesComponent;
  let fixture: ComponentFixture<ReceivablesComponent>;
  let arServiceSpy: jasmine.SpyObj<ReceivablesService>;
  let facturacionServiceSpy: jasmine.SpyObj<FacturacionService>;
  let settingsServiceSpy: jasmine.SpyObj<SettingsService>;
  let catalogServiceSpy: jasmine.SpyObj<CatalogService>;
  let catalogLookupSpy: jasmine.SpyObj<CatalogLookupService>;
  let incomingARUpdatesSignal: ReturnType<typeof signal<ARUpdate | null>>;

  const mockAR: PendingAR = {
    id: 'ar-julio-522',
    cuentaId: 'cta-100',
    pacienteNombre: 'JULIO GONZALEZ',
    pacienteCedula: 'V-12345678',
    tipoIngreso: 'Particular',
    seguroNombre: 'Particular',
    montoTotal: 522.00,
    saldoPendiente: 522.00,
    fechaEmision: '2026-10-07',
    estado: 'Pendiente',
    isAudited: false,
    conceptos: [],
    pagos: []
  };

  beforeEach(async () => {
    arServiceSpy = jasmine.createSpyObj('ReceivablesService', ['getPending', 'settle', 'audit']);
    facturacionServiceSpy = jasmine.createSpyObj('FacturacionService', ['generarCompromisoPago', 'descargarDocumentoCompromiso']);
    settingsServiceSpy = jasmine.createSpyObj('SettingsService', ['refreshTasa'], {
      tasa$: of(852.41)
    });
    catalogServiceSpy = jasmine.createSpyObj('CatalogService', ['getPaymentMethods']);
    catalogLookupSpy = jasmine.createSpyObj('CatalogLookupService', ['loadMotivosAutorizacion']);
    incomingARUpdatesSignal = signal<ARUpdate | null>(null);

    arServiceSpy.getPending.and.returnValue(of([mockAR]));
    catalogServiceSpy.getPaymentMethods.and.returnValue(of([
      { name: 'Pago Móvil', value: 'Pago Móvil', isUSD: false, isVuelto: false },
      { name: 'Efectivo USD', value: 'Efectivo USD', isUSD: true, isVuelto: false }
    ]));
    catalogLookupSpy.loadMotivosAutorizacion.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [ReceivablesComponent],
      providers: [
        { provide: ReceivablesService, useValue: arServiceSpy },
        { provide: FacturacionService, useValue: facturacionServiceSpy },
        { provide: SettingsService, useValue: settingsServiceSpy },
        { provide: CatalogService, useValue: catalogServiceSpy },
        { provide: CatalogLookupService, useValue: catalogLookupSpy },
        { provide: SignalrService, useValue: { incomingARUpdates: incomingARUpdatesSignal } },
        { provide: ActivatedRoute, useValue: { queryParams: of({}) } }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ReceivablesComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar cuentas y catálogos', () => {
    expect(component).toBeTruthy();
    expect(component.receivables()).toHaveSize(1);
    expect(component.tasaCambio()).toBe(852.41);
  });

  it('debe abrir el cobro y resetear el mensaje de error de liquidación', () => {
    component.settlementErrorMessage.set('Error previo');
    component.abrirCobro(mockAR);

    expect(component.selectedAR()).toEqual(mockAR);
    expect(component.payments()).toHaveSize(0);
    expect(component.settlementErrorMessage()).toBeNull();
  });

  it('debe capturar el error del backend en settlementErrorMessage y NO invocar alert (Regla 16)', () => {
    spyOn(window, 'alert');
    component.abrirCobro(mockAR);

    // Agregar pago
    component.pmSelected.set('Pago Móvil');
    component.amSelected.set(444958.02);
    component.rfSelected.set('211');
    component.addPayment();

    expect(component.payments()).toHaveSize(1);

    // Simular error del backend
    arServiceSpy.settle.and.returnValue(throwError(() => ({
      error: { message: 'Fallo de concurrencia en la liquidación.' }
    })));

    component.liquidar();

    expect(component.isSettling()).toBeFalse();
    expect(component.settlementErrorMessage()).toBe('Fallo de concurrencia en la liquidación.');
    expect(window.alert).not.toHaveBeenCalled();
  });

  it('debe completar exitosamente la liquidación y limpiar el estado del modal', () => {
    component.abrirCobro(mockAR);

    component.pmSelected.set('Efectivo USD');
    component.amSelected.set(522.00);
    component.addPayment();

    arServiceSpy.settle.and.returnValue(of({ success: true }));

    component.liquidar();

    expect(component.isSettling()).toBeFalse();
    expect(component.selectedAR()).toBeNull();
    expect(component.settlementErrorMessage()).toBeNull();
    expect(component.actionMessage()).toContain('LIQUIDACIÓN COMPLETADA');
  });

  it('debe actualizar reactivamente la lista de cuentas al recibir ReceiveARUpdate vía SignalR', () => {
    expect(component.receivables()[0].saldoPendiente).toBe(522.00);

    // Simular evento en tiempo real
    incomingARUpdatesSignal.set({
      arId: 'ar-julio-522',
      cuentaId: 'cta-100',
      montoTotal: 522.00,
      montoPagado: 300.00,
      saldoPendiente: 222.00,
      estado: 'Parcial'
    });
    fixture.detectChanges();

    expect(component.receivables()[0].saldoPendiente).toBe(222.00);
    expect(component.receivables()[0].estado).toBe('Parcial');
  });

  it('debe bloquear liquidación y alertar si la cuenta abierta en el modal fue saldada en otra terminal', () => {
    component.abrirCobro(mockAR);
    expect(component.selectedAR()).toBeTruthy();

    // Simular que otro cajero en otra terminal liquida la cuenta en tiempo real
    incomingARUpdatesSignal.set({
      arId: 'ar-julio-522',
      cuentaId: 'cta-100',
      montoTotal: 522.00,
      montoPagado: 522.00,
      saldoPendiente: 0.00,
      estado: 'Cobrada'
    });
    fixture.detectChanges();

    expect(component.selectedAR()?.saldoPendiente).toBe(0.00);
    expect(component.settlementErrorMessage()).toContain('saldada en otra terminal');

    // Intentar liquidar de todos modos debe ser rechazado antes de llamar al backend
    component.liquidar();
    expect(arServiceSpy.settle).not.toHaveBeenCalled();
  });
});
