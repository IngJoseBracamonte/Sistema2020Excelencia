import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BillingCartComponent } from './billing-cart.component';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { FacturacionService } from '../../../../../core/services/facturacion.service';
import { signal } from '@angular/core';
import { ACCIONES_CIERRE } from '../../../../../core/constants/billing-action.constants';
import { By } from '@angular/platform-browser';

describe('BillingCartComponent', () => {
  let component: BillingCartComponent;
  let fixture: ComponentFixture<BillingCartComponent>;

  let mockBillingFacade: any;
  let mockFacturacionService: any;

  const mockServicios = [
    {
      _index: 0,
      _isBackend: false,
      descripcion: 'Consulta Médica General',
      precioUsd: 50,
      honorarioUsd: 30,
      tipoServicioId: 'CONSULTA'
    }
  ];

  beforeEach(async () => {
    mockBillingFacade = {
      serviciosCargados: signal([...mockServicios]),
      totalCargadoBS: signal(2000),
      totalCargadoUSD: signal(50),
      totalFacturadoUSD: signal(50),
      tasaCambioDia: signal(40),
      cuentaId: signal('ACC-001')
    };

    mockFacturacionService = jasmine.createSpyObj('FacturacionService', ['generarGarantiaPdf']);

    await TestBed.configureTestingModule({
      imports: [BillingCartComponent],
      providers: [
        { provide: BillingFacadeService, useValue: mockBillingFacade },
        { provide: FacturacionService, useValue: mockFacturacionService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(BillingCartComponent);
    component = fixture.componentInstance;
    component.pacienteSeleccionado = true;
    component.currentStep = 2;
    component.isLoading = false;
    fixture.detectChanges();
  });

  it('debe crearse correctamente', () => {
    expect(component).toBeTruthy();
  });

  describe('Control y accesibilidad del Combobox de acciones', () => {
    it('no debe abrir el combobox si isLoading es true', () => {
      component.isLoading = true;
      component.toggleCombo();
      expect(component.isComboOpen()).toBeFalse();
    });

    it('debe abrir y alternar el combobox cuando las condiciones son válidas', () => {
      expect(component.isComboOpen()).toBeFalse();
      component.toggleCombo();
      expect(component.isComboOpen()).toBeTrue();
      component.toggleCombo();
      expect(component.isComboOpen()).toBeFalse();
    });

    it('debe cerrar el combobox al llamar a closeCombo', () => {
      component.isComboOpen.set(true);
      component.closeCombo();
      expect(component.isComboOpen()).toBeFalse();
    });

    it('debe cerrar el combo al presionar una tecla (keydown) en el backdrop accesible', () => {
      component.isComboOpen.set(true);
      fixture.detectChanges();

      const backdrop = fixture.debugElement.query(By.css('.fixed.inset-0.z-40'));
      expect(backdrop).toBeTruthy();

      backdrop.triggerEventHandler('keydown', new KeyboardEvent('keydown', { key: 'Escape' }));
      fixture.detectChanges();

      expect(component.isComboOpen()).toBeFalse();
    });

    it('debe cerrar el combo al dar click en el backdrop', () => {
      component.isComboOpen.set(true);
      fixture.detectChanges();

      const backdrop = fixture.debugElement.query(By.css('.fixed.inset-0.z-40'));
      expect(backdrop).toBeTruthy();

      backdrop.triggerEventHandler('click', null);
      fixture.detectChanges();

      expect(component.isComboOpen()).toBeFalse();
    });
  });

  describe('Acciones de Cierre Financiero', () => {
    it('debe emitir procesar al seleccionar COMPROBANTE', () => {
      spyOn(component.procesar, 'emit');
      component.isComboOpen.set(true);

      component.ejecutarAccionCombo(ACCIONES_CIERRE.COMPROBANTE);

      expect(component.isComboOpen()).toBeFalse();
      expect(component.procesar.emit).toHaveBeenCalled();
    });

    it('debe emitir omitir(true) al seleccionar COMPROMISO', () => {
      spyOn(component.omitir, 'emit');
      component.isComboOpen.set(true);

      component.ejecutarAccionCombo(ACCIONES_CIERRE.COMPROMISO);

      expect(component.isComboOpen()).toBeFalse();
      expect(component.omitir.emit).toHaveBeenCalledWith(true);
    });

    it('debe emitir omitir(false) al seleccionar OMITIR', () => {
      spyOn(component.omitir, 'emit');
      component.isComboOpen.set(true);

      component.ejecutarAccionCombo(ACCIONES_CIERRE.OMITIR);

      expect(component.isComboOpen()).toBeFalse();
      expect(component.omitir.emit).toHaveBeenCalledWith(false);
    });
  });

  describe('Edición de Precios Inline', () => {
    it('debe iniciar la edición temporal de un item', () => {
      component.startEdit(0, false, 50, 30);
      expect(component.editingIndex()).toBe(0);
      expect(component.isEditingBackend()).toBeFalse();
      expect(component.tempPrice()).toBe(50);
      expect(component.tempHonorary()).toBe(30);
    });

    it('debe confirmar la edición y emitir precioCambiado', () => {
      spyOn(component.precioCambiado, 'emit');
      component.startEdit(0, false, 50, 30);
      component.tempPrice.set(65);
      component.tempHonorary.set(35);

      component.confirmEdit();

      expect(component.precioCambiado.emit).toHaveBeenCalledWith({
        index: 0,
        isBackend: false,
        newPrice: 65,
        newHonorary: 35
      });
      expect(component.editingIndex()).toBeNull();
    });

    it('debe cancelar la edición limpiando los estados temporales', () => {
      component.startEdit(0, false, 50, 30);
      component.cancelEdit();
      expect(component.editingIndex()).toBeNull();
      expect(component.tempPrice()).toBe(0);
      expect(component.tempHonorary()).toBe(0);
    });
  });

  describe('Regla Clínica: Condicionalidad de Requiere Informe', () => {
    it('NO debe marcar itemRequiereInforme si el informe médico especializado no está en el carrito/cuenta', () => {
      const rxItem = {
        _index: 0,
        _isBackend: false,
        descripcion: 'RADIOGRAFÍA TÓRAX',
        tipoServicioId: 3,
        isImagingStudy: true,
        requiereInforme: false
      };
      expect(component.hasInformeInCart()).toBeFalse();
      expect(component.itemRequiereInforme(rxItem)).toBeFalse();
    });

    it('SÍ debe marcar itemRequiereInforme si el informe médico especializado fue ingresado al carrito/cuenta', () => {
      const rxItem = {
        _index: 0,
        _isBackend: false,
        descripcion: 'RADIOGRAFÍA TÓRAX',
        tipoServicioId: 3,
        isImagingStudy: true,
        requiereInforme: true
      };
      const informeItem = {
        _index: 1,
        _isBackend: false,
        descripcion: 'INFORME MÉDICO ESPECIALIZADO',
        tipoServicioId: 6,
        esServicioInforme: true
      };
      mockBillingFacade.serviciosCargados.set([rxItem, informeItem]);
      expect(component.hasInformeInCart()).toBeTrue();
      expect(component.itemRequiereInforme(rxItem)).toBeTrue();
    });

    it('NUNCA debe marcar itemRequiereInforme para el propio informe médico', () => {
      const informeItem = {
        _index: 0,
        _isBackend: false,
        descripcion: 'INFORME MÉDICO ESPECIALIZADO',
        tipoServicioId: 6,
        esServicioInforme: true
      };
      mockBillingFacade.serviciosCargados.set([informeItem]);
      expect(component.itemRequiereInforme(informeItem)).toBeFalse();
    });
  });

  describe('Resumen de Saldo Pendiente (Falta por Pagar)', () => {
    it('debe calcular y resaltar el monto que falta por pagar en USD y Bs cuando hay abono parcial', () => {
      mockBillingFacade.totalCargadoUSD.set(10);
      mockBillingFacade.totalCargadoBS.set(9263.6);
      mockBillingFacade.totalFacturadoUSD.set(3000 / 926.36);
      mockBillingFacade.tasaCambioDia.set(926.36);
      fixture.detectChanges();

      expect(component.saldoPendienteUSD()).toBeCloseTo(6.7615, 3);
      expect(component.saldoPendienteBS()).toBeCloseTo(6263.6, 2);
      expect(component.estaSaldado()).toBeFalse();

      const card = fixture.debugElement.query(By.css('[data-testid="card-falta-por-pagar"]'));
      expect(card).toBeTruthy();
      expect(card.nativeElement.textContent).toContain('Pendiente');
      expect(card.nativeElement.className).toContain('border-amber-400/40');
    });

    it('debe mostrar estado Saldado cuando el abonado cubre el total cargado', () => {
      mockBillingFacade.totalCargadoUSD.set(50);
      mockBillingFacade.totalFacturadoUSD.set(50);
      fixture.detectChanges();

      expect(component.saldoPendienteUSD()).toBe(0);
      expect(component.saldoPendienteBS()).toBe(0);
      expect(component.estaSaldado()).toBeTrue();

      const card = fixture.debugElement.query(By.css('[data-testid="card-falta-por-pagar"]'));
      expect(card.nativeElement.textContent).toContain('Saldado');
      expect(card.nativeElement.className).toContain('border-emerald-500/30');
    });

    it('debe retornar 0 sin marcar saldado cuando el carrito está vacío', () => {
      mockBillingFacade.totalCargadoUSD.set(0);
      mockBillingFacade.totalFacturadoUSD.set(0);
      fixture.detectChanges();

      expect(component.saldoPendienteUSD()).toBe(0);
      expect(component.estaSaldado()).toBeFalse();
    });
  });
});
