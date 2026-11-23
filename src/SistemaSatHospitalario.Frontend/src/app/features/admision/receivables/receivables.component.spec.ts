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
import { By } from '@angular/platform-browser';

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
    arServiceSpy = jasmine.createSpyObj('ReceivablesService', ['getPending', 'settle', 'audit', 'exportarReporteCxCExcel', 'exportarReporteGarantiasExcel']);
    facturacionServiceSpy = jasmine.createSpyObj('FacturacionService', [
      'generarCompromisoPago',
      'descargarDocumentoCompromiso',
      'getGarantiasItems',
      'guardarGarantiasItems',
      'generarCompromisoPdf',
      'generarConformidadPdf',
      'generarGarantiaPdf'
    ]);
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

  it('debe disparar la liquidación a través del botón en el DOM y prevenir llamadas duplicadas si isSettling es true (Punto Ciego 4)', () => {
    component.abrirCobro(mockAR);
    component.pmSelected.set('Efectivo USD');
    component.amSelected.set(522.00);
    component.addPayment();
    fixture.detectChanges();

    arServiceSpy.settle.and.returnValue(of({ success: true }));

    const buttonEl = fixture.debugElement.query(By.css('[data-testid="btn-confirmar-liquidacion"]'));
    expect(buttonEl).toBeTruthy();

    // Simular clic nativo en el DOM
    buttonEl.nativeElement.click();
    expect(arServiceSpy.settle).toHaveBeenCalledTimes(1);

    // Si el estado isSettling es true, clics subsiguientes en el botón deben ser inocuos
    component.isSettling.set(true);
    fixture.detectChanges();

    expect(buttonEl.nativeElement.disabled).toBeTrue();
    component.liquidar();
    // No debe incrementar la llamada porque isSettling está activo o selectedAR se limpió
    expect(arServiceSpy.settle).toHaveBeenCalledTimes(1);
  });

  it('debe extraer el mensaje de "detail" en ProblemDetails estándar RFC 7807 y mostrarlo en el banner sin window.alert (Punto Ciego 3)', () => {
    spyOn(window, 'alert');
    component.abrirCobro(mockAR);
    component.pmSelected.set('Efectivo USD');
    component.amSelected.set(522.00);
    component.addPayment();

    arServiceSpy.settle.and.returnValue(throwError(() => ({
      error: {
        type: 'https://tools.ietf.org/html/rfc7231#section-6.5.1',
        title: 'Bad Request',
        status: 400,
        detail: 'La tasa de cambio oficial se encuentra desactualizada.'
      }
    })));

    component.liquidar();

    expect(window.alert).not.toHaveBeenCalled();
    expect(component.settlementErrorMessage()).toBe('La tasa de cambio oficial se encuentra desactualizada.');
  });

  it('debe concatenar y mostrar errores de ValidationProblemDetails cuando el backend responde con diccionario de errores', () => {
    component.abrirCobro(mockAR);
    component.pmSelected.set('Efectivo USD');
    component.amSelected.set(522.00);
    component.addPayment();

    arServiceSpy.settle.and.returnValue(throwError(() => ({
      error: {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          Monto: ['El monto liquidado no puede exceder el límite diario.'],
          Caja: ['La caja registradora debe estar en estado abierta.']
        }
      }
    })));

    component.liquidar();

    expect(component.settlementErrorMessage()).toContain('El monto liquidado no puede exceder el límite diario.');
    expect(component.settlementErrorMessage()).toContain('La caja registradora debe estar en estado abierta.');
  });

  it('debe desuscribirse de tasaSubscription al invocar ngOnDestroy implementando OnDestroy', () => {
    expect((component as any).tasaSubscription).toBeDefined();
    const unsubSpy = spyOn((component as any).tasaSubscription, 'unsubscribe').and.callThrough();

    component.ngOnDestroy();

    expect(unsubSpy).toHaveBeenCalledTimes(1);
  });

  it('debe calcular el monto abonado como total menos saldo pendiente (800 total, 100 saldo => 700)', () => {
    const ar = { ...mockAR, montoTotal: 800, saldoPendiente: 100 };
    expect(component.montoAbonado(ar)).toBe(700);
  });

  it('debe retornar 0 de abonado cuando no se ha pagado nada y nunca un valor negativo', () => {
    expect(component.montoAbonado(mockAR)).toBe(0);
    expect(component.montoAbonado({ ...mockAR, montoTotal: 100, saldoPendiente: 150 })).toBe(0);
  });

  it('debe saldar el saldo restante a 0 USD cuando la diferencia es menor o igual a 0.005 USD (ej. 0.001 USD)', () => {
    component.abrirCobro(mockAR); // Deuda inicial 522.00 USD

    // Pago de 521.999 USD (falta 0.001 USD)
    component.payments.set([{
      method: 'Efectivo USD',
      amount: 521.999,
      amountMoneda: 521.999,
      tasaAplicada: 1,
      reference: 'PAGO-TOLERANCIA'
    }]);

    // Assert: por Regla 16, la deuda residual debe saldarse a 0 USD
    expect(component.remainingBalanceUSD()).toBe(0);
    expect(component.requiresChange()).toBeFalse();
  });

  it('debe sugerir automáticamente el monto restante en la moneda seleccionada al cambiar de método en onMethodChange', () => {
    component.abrirCobro(mockAR); // Deuda 522 USD, tasa 852.41
    expect(component.remainingBalanceUSD()).toBe(522.00);

    // Cambiar a método en Bs (Pago Móvil)
    component.onMethodChange('Pago Móvil');

    expect(component.pmSelected()).toBe('Pago Móvil');
    expect(component.amSelected()).toBeCloseTo(522.00 * 852.41, 1);

    // Cambiar de nuevo a USD
    component.onMethodChange('Efectivo USD');
    expect(component.pmSelected()).toBe('Efectivo USD');
    expect(component.amSelected()).toBe(522.00);
  });

  it('debe identificar si un método es en Bs. según el catálogo relacional de la BD', () => {
    expect(component.isPaymentBs('Pago Móvil')).toBeTrue();
    expect(component.isPaymentBs('Efectivo USD')).toBeFalse();
  });

  it('debe inicializar startDate y endDate vacíos por defecto para no ocultar cuentas pendientes de días previos', () => {
    expect(component.startDate()).toBe('');
    expect(component.endDate()).toBe('');
  });

  it('debe clasificar y filtrar cuentas por cobrar por Área (Hospitalización, Emergencia, Todas)', () => {
    const arHosp: PendingAR = {
      ...mockAR,
      id: 'ar-hosp-1',
      cuentaId: 'cta-hosp-1',
      tipoIngreso: 'Hospitalizacion',
      areaClinicaNombre: 'Hospitalización Piso 1',
      conceptos: [{ descripcion: 'Habitación Piso 1', montoBase: 450, areaOrigen: 'Hospitalización Piso 1' }]
    };
    const arEmg: PendingAR = {
      ...mockAR,
      id: 'ar-emg-1',
      cuentaId: 'cta-emg-1',
      tipoIngreso: 'Emergencia',
      areaClinicaNombre: 'Emergencia Adultos',
      conceptos: [{ descripcion: 'Ingreso Emergencia', montoBase: 120, areaOrigen: 'Emergencia Adultos' }]
    };

    component.receivables.set([arHosp, arEmg]);

    component.filterArea.set('Todas');
    expect(component.filteredReceivables()).toHaveSize(2);

    component.filterArea.set('Hospitalización Piso 1');
    expect(component.filteredReceivables()).toHaveSize(1);
    expect(component.filteredReceivables()[0].id).toBe('ar-hosp-1');

    component.filterArea.set('Emergencia Adultos');
    expect(component.filteredReceivables()).toHaveSize(1);
    expect(component.filteredReceivables()[0].id).toBe('ar-emg-1');
  });

  it('debe generar aviso de sobrepaso cuando el carrito borrador supera el saldo pendiente por más de 0.005 USD', () => {
    component.abrirCobro(mockAR); // 522.00 USD
    expect(component.overpaymentWarningMessage()).toBeNull();

    component.payments.set([{
      method: 'Efectivo USD',
      amount: 600.00,
      amountMoneda: 600.00,
      tasaAplicada: 1,
      reference: 'SOBREPASO'
    }]);

    expect(component.requiresChange()).toBeTrue();
    expect(component.overpaymentWarningMessage()).toContain('sobrepasa');
  });

  it('debe filtrar cartera entre Particulares, Seguros y aseguradora específica y calcular resumenCartera correctamente', () => {
    const arPart: PendingAR = {
      ...mockAR,
      id: 'ar-part-1',
      tipoIngreso: 'Particular',
      seguroNombre: 'Particular',
      convenioId: null,
      montoTotal: 200,
      saldoPendiente: 150,
      garantiaGenerada: true
    };
    const arSeg1: PendingAR = {
      ...mockAR,
      id: 'ar-seg-1',
      tipoIngreso: 'Seguro',
      seguroNombre: 'Mercantil Seguros',
      convenioId: 5,
      montoTotal: 500,
      saldoPendiente: 400,
      garantiaGenerada: false
    };
    const arSeg2: PendingAR = {
      ...mockAR,
      id: 'ar-seg-2',
      tipoIngreso: 'Seguro',
      seguroNombre: 'PDVSA',
      convenioId: 8,
      montoTotal: 300,
      saldoPendiente: 300,
      garantiaGenerada: false
    };

    component.receivables.set([arPart, arSeg1, arSeg2]);

    component.filterCartera.set('TODOS');
    expect(component.filteredReceivables()).toHaveSize(3);
    expect(component.segurosDisponibles()).toEqual(['Mercantil Seguros', 'PDVSA']);
    expect(component.resumenCartera().totalFacturado).toBe(1000);
    expect(component.resumenCartera().totalAbonado).toBe(150);
    expect(component.resumenCartera().totalSaldo).toBe(850);
    expect(component.resumenCartera().particularesSaldo).toBe(150);
    expect(component.resumenCartera().segurosSaldo).toBe(700);
    expect(component.resumenCartera().garantiasCount).toBe(1);

    component.filterCartera.set('PARTICULAR');
    expect(component.filteredReceivables().map(x => x.id)).toEqual(['ar-part-1']);

    component.filterCartera.set('SEGURO');
    expect(component.filteredReceivables().map(x => x.id)).toEqual(['ar-seg-1', 'ar-seg-2']);

    component.filterSeguro.set('PDVSA');
    expect(component.filteredReceivables().map(x => x.id)).toEqual(['ar-seg-2']);
  });

  it('debe validar ítems de garantía en guardarGarantias y poblar insuranceModalError sin llamar alert', () => {
    spyOn(window, 'alert');
    component.isGarantia.set(true);
    component.compromisoData = { cuentaPorCobrarId: 'ar-1', anexarGarantia: true };
    component.garantiasItems.set([]);

    component.guardarGarantias();
    expect(component.insuranceModalError()).toContain('al menos un objeto');
    expect(facturacionServiceSpy.guardarGarantiasItems).not.toHaveBeenCalled();

    component.garantiasItems.set([{ descripcion: 'Laptop Dell', valorEstimado: 0 }]);
    component.guardarGarantias();
    expect(component.insuranceModalError()).toContain('mayor a $0.00');
    expect(facturacionServiceSpy.guardarGarantiasItems).not.toHaveBeenCalled();
    expect(window.alert).not.toHaveBeenCalled();
  });

  it('debe invocar exportarReporteCxCExcel y exportarReporteGarantiasExcel respetando los filtros', () => {
    const blob = new Blob(['test'], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
    arServiceSpy.exportarReporteCxCExcel.and.returnValue(of(blob));
    arServiceSpy.exportarReporteGarantiasExcel.and.returnValue(of(blob));
    spyOn(window.URL, 'createObjectURL').and.returnValue('blob:mock');
    spyOn(window.URL, 'revokeObjectURL');

    component.startDate.set('2026-11-01');
    component.endDate.set('2026-11-20');
    component.filterCartera.set('SEGURO');
    component.exportarReporteCxC();

    expect(arServiceSpy.exportarReporteCxCExcel).toHaveBeenCalledWith('2026-11-01', '2026-11-20', 'SEGURO', undefined, undefined, 'Pendiente', undefined);
    expect(component.isExportingReport()).toBeFalse();

    component.exportarReporteGarantias();
    expect(arServiceSpy.exportarReporteGarantiasExcel).toHaveBeenCalledWith('2026-11-01', '2026-11-20');
    expect(component.isExportingReport()).toBeFalse();
  });

  it('debe extraer el detalle de error JSON cuando exportarReporteCxCExcel falla con Blob', async () => {
    const errorBlob = new Blob([JSON.stringify({ detail: 'Fallo al generar Excel financiero.' })], { type: 'application/json' });
    arServiceSpy.exportarReporteCxCExcel.and.returnValue(throwError(() => ({ error: errorBlob })));

    component.exportarReporteCxC();
    await new Promise(resolve => setTimeout(resolve, 10));

    expect(component.isExportingReport()).toBeFalse();
    expect(component.errorMessage()).toBe('Fallo al generar Excel financiero.');
  });

  it('debe respetar diasLiquidar, cuotas, fechaVencimiento e informacionAdicional persistidos en openCompromiso y reimprimirCompromiso', () => {
    const arConCompromiso: PendingAR = {
      ...mockAR,
      id: 'ar-custom-45',
      compromisoGenerado: true,
      diasLiquidar: 45,
      cuotas: 3,
      fechaCompromiso: '2026-11-01',
      fechaVencimiento: '2026-12-16',
      diasVencidos: 0,
      informacionAdicional: 'Solo divisas / 50 y 50'
    };

    facturacionServiceSpy.getGarantiasItems.and.returnValue(of([]));
    facturacionServiceSpy.generarCompromisoPdf.and.returnValue(of(new Blob(['pdf'])));
    spyOn(window, 'open');
    spyOn(window.URL, 'createObjectURL').and.returnValue('blob:pdf');

    component.openCompromiso(arConCompromiso);
    expect(component.compromisoData.diasLiquidar).toBe(45);
    expect(component.compromisoData.cuotas).toBe(3);
    expect(component.compromisoData.informacionAdicional).toBe('Solo divisas / 50 y 50');

    component.reimprimirCompromiso(arConCompromiso);
    expect(facturacionServiceSpy.generarCompromisoPdf).toHaveBeenCalledWith(jasmine.objectContaining({
      cuentaPorCobrarId: 'ar-custom-45',
      diasLiquidar: 45,
      cuotas: 3,
      informacionAdicional: 'Solo divisas / 50 y 50'
    }));
  });
});