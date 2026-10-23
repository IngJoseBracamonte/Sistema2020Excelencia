import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PaymentModuleComponent } from './payment-module.component';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { signal } from '@angular/core';

describe('PaymentModuleComponent - DB-Driven Currency & Payments Tests', () => {
  let component: PaymentModuleComponent;
  let fixture: ComponentFixture<PaymentModuleComponent>;

  const mockMetodos = [
    {
      id: 'met-1',
      name: 'Efectivo Dólar ($)',
      value: 'Efectivo Dolar',
      grupoMoneda: 1,
      isUSD: true,
      monedaCodigo: 'USD',
      monedaSimbolo: '$',
      monedaNombre: 'Dólar Estadounidense',
      esBaseUsd: true,
      activo: true,
      orden: 1
    },
    {
      id: 'met-2',
      name: 'Pago Móvil (Bs.)',
      value: 'Pago Movil',
      grupoMoneda: 2,
      isUSD: false,
      monedaCodigo: 'VES',
      monedaSimbolo: 'Bs.',
      monedaNombre: 'Bolívar Digital',
      esBaseUsd: false,
      activo: true,
      orden: 2
    }
  ];

  const mockBillingFacade = {
    catalogMetodosPago: signal(mockMetodos),
    pagos: signal<any[]>([]),
    tasaCambioDia: signal(40.0),
    reloadPaymentCatalogIfEmpty: jasmine.createSpy('reloadPaymentCatalogIfEmpty'),
    isMethodBs: jasmine.createSpy('isMethodBs').and.callFake((metodo: string) => {
      const found = mockMetodos.find(m => m.value === metodo || m.name === metodo);
      return found ? found.grupoMoneda === 2 : false;
    }),
    getMethodSymbol: jasmine.createSpy('getMethodSymbol').and.callFake((metodo: string) => {
      const found = mockMetodos.find(m => m.value === metodo || m.name === metodo);
      return found ? found.monedaSimbolo : '$';
    }),
    addPago: jasmine.createSpy('addPago'),
    removePago: jasmine.createSpy('removePago')
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [PaymentModuleComponent],
      providers: [
        { provide: BillingFacadeService, useValue: mockBillingFacade }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(PaymentModuleComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crear el componente y solicitar recarga del catálogo si aplica', () => {
    expect(component).toBeTruthy();
    expect(mockBillingFacade.reloadPaymentCatalogIfEmpty).toHaveBeenCalled();
  });

  it('debe detectar correctamente si el método es Bs. mediante el catálogo relacional', () => {
    component.currentPago.metodoPago = 'Pago Movil';
    expect(component.isBs()).toBeTrue();
    expect(component.isPaymentBs('Pago Movil')).toBeTrue();
    expect(component.getMethodSymbol('Pago Movil')).toBe('Bs.');

    component.currentPago.metodoPago = 'Efectivo Dolar';
    expect(component.isBs()).toBeFalse();
    expect(component.isPaymentBs('Efectivo Dolar')).toBeFalse();
    expect(component.getMethodSymbol('Efectivo Dolar')).toBe('$');
  });

  it('debe proyectar correctamente el equivalente USD en vivo para métodos en Bolívares', () => {
    component.currentPago.metodoPago = 'Pago Movil';
    component.currentPago.montoAbonadoMoneda = 200.0; // 200 Bs a tasa 40 = 5 USD
    expect(component.equivalenteUsdEnVivo()).toBe(5.0);
  });

  it('debe proyectar el mismo monto si el método es USD', () => {
    component.currentPago.metodoPago = 'Efectivo Dolar';
    component.currentPago.montoAbonadoMoneda = 150.0;
    expect(component.equivalenteUsdEnVivo()).toBe(150.0);
  });

  it('debe registrar el pago normalizado en USD y resetear el formulario', () => {
    component.currentPago.metodoPago = 'Pago Movil';
    component.currentPago.referenciaBancaria = 'REF-9988';
    component.currentPago.montoAbonadoMoneda = 400.0;

    component.agregarPago();

    expect(mockBillingFacade.addPago).toHaveBeenCalledWith({
      metodoPago: 'Pago Movil',
      referenciaBancaria: 'REF-9988',
      montoAbonadoMoneda: 400.0,
      equivalenteAbonadoBase: 10.0 // 400 / 40
    });

    expect(component.currentPago.referenciaBancaria).toBe('');
    expect(component.currentPago.montoAbonadoMoneda).toBe(0);
    expect(component.displayMonto).toBe('0,00');
  });
});
