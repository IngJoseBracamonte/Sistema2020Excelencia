import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { ModalPagoProveedorComponent } from './modal-pago-proveedor.component';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { OrdenCompraInventario, CatalogoMetodoPagoDto, MONEDA_USD_ID, MONEDA_BS_ID } from '../../../core/models/cuentas-por-pagar.model';
import { of, throwError } from 'rxjs';

describe('ModalPagoProveedorComponent', () => {
  let component: ModalPagoProveedorComponent;
  let fixture: ComponentFixture<ModalPagoProveedorComponent>;
  let mockCuentasService: jasmine.SpyObj<CuentasPorPagarService>;

  const mockMetodosPago: CatalogoMetodoPagoDto[] = [
    { id: '1', nombre: 'Transferencia USD', monedaId: MONEDA_USD_ID, activo: true },
    { id: '2', nombre: 'Pago Móvil Bs', monedaId: MONEDA_BS_ID, activo: true }
  ];

  const mockOrden: OrdenCompraInventario = {
    id: 'ord-101',
    numeroFactura: 'FAC-2026-001',
    proveedorId: 'prov-1',
    proveedorNombre: 'Droguería Central C.A.',
    fechaEmision: '2026-10-14T10:00:00Z',
    tasaCambio: 50.00,
    montoTotalUSD: 100.00,
    totalAbonadoUSD: 40.00,
    saldoPendienteUSD: 60.00,
    estado: 'PorPagar',
    pagos: []
  };

  beforeEach(async () => {
    mockCuentasService = jasmine.createSpyObj('CuentasPorPagarService', ['registrarPago']);

    await TestBed.configureTestingModule({
      imports: [ModalPagoProveedorComponent],
      providers: [
        { provide: CuentasPorPagarService, useValue: mockCuentasService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ModalPagoProveedorComponent);
    component = fixture.componentInstance;
  });

  it('debe crearse correctamente', () => {
    expect(component).toBeTruthy();
  });

  it('debe inicializar el formulario con los datos de la orden', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('tasaOficial', 50.00);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    expect(component.tasaCambioInput()).toBe(50.00);
    expect(component.metodoPagoInput()).toBe('1');
    expect(component.montoAbonarInput()).toBe(60.00);
    expect(component.saldoRestanteCalculado()).toBe(0);
  });

  it('debe recalcular dinámicamente cuando el método de pago es en Bolívares (Bs)', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('tasaOficial', 50.00);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    // Cambiar a Pago Móvil (Bs)
    component.onMetodoPagoChange('2');
    expect(component.esMetodoBs()).toBeTrue();
    expect(component.montoAbonarInput()).toBe(3000.00); // 60 USD * 50 = 3000 Bs

    // Si el usuario ingresa 1500 Bs
    component.onMontoAbonarChange('1500');
    expect(component.montoAbonoUSDCalculado()).toBe(30.00); // 1500 / 50 = 30 USD
    expect(component.saldoRestanteCalculado()).toBe(30.00); // 60 - 30 = 30 USD
  });

  it('debe validar que el monto y la tasa sean mayores a cero', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    component.montoAbonarInput.set(0);
    component.confirmarPago();
    expect(component.errorMessage()).toContain('mayor a cero');

    component.montoAbonarInput.set(10);
    component.tasaCambioInput.set(0);
    component.confirmarPago();
    expect(component.errorMessage()).toContain('tasa de cambio debe ser mayor a cero');
  });

  it('debe validar que la referencia no esté en blanco', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    component.montoAbonarInput.set(10);
    component.tasaCambioInput.set(50);
    component.referenciaInput.set('   ');

    component.confirmarPago();
    expect(component.errorMessage()).toContain('número de referencia');
  });

  it('debe validar que el abono no exceda el saldo pendiente', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    component.montoAbonarInput.set(100.00); // Excede $60
    component.referenciaInput.set('REF-999');

    component.confirmarPago();
    expect(component.errorMessage()).toContain('supera el saldo pendiente');
  });

  it('debe registrar el pago con éxito y tolerar diferencias mínimas de redondeo', fakeAsync(() => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    mockCuentasService.registrarPago.and.returnValue(of({
      id: 'pago-1',
      ordenCompraId: mockOrden.id,
      numeroFactura: mockOrden.numeroFactura,
      proveedorNombre: mockOrden.proveedorNombre,
      fechaPago: new Date().toISOString(),
      montoAbonadoUSD: 60.00,
      tasaCambio: 50.00,
      montoAbonadoBs: 3000.00,
      metodoPago: 'Transferencia USD',
      referencia: 'REF-FULL',
      usuarioId: 'admin'
    }));

    let pagoEmitido = false;
    let modalCerrado = false;
    component.pagoRegistrado.subscribe(() => pagoEmitido = true);
    component.closeModal.subscribe(() => modalCerrado = true);

    component.montoAbonarInput.set(59.998); // Dentro de tolerancia <= 0.005
    component.referenciaInput.set('REF-FULL');
    component.observacionesInput.set('Liquidación total');

    component.confirmarPago();

    expect(mockCuentasService.registrarPago).toHaveBeenCalledWith(jasmine.objectContaining({
      ordenCompraId: mockOrden.id,
      montoAbonadoUSD: 60.00,
      referencia: 'REF-FULL'
    }));
    expect(component.successMessage()).toContain('exitosamente');

    tick(1300);
    expect(pagoEmitido).toBeTrue();
    expect(modalCerrado).toBeTrue();
  }));

  it('debe manejar errores de la API al registrar el pago', () => {
    fixture.componentRef.setInput('orden', mockOrden);
    fixture.componentRef.setInput('metodosPago', mockMetodosPago);
    fixture.detectChanges();

    component.montoAbonarInput.set(20.00);
    component.referenciaInput.set('REF-ERR');

    mockCuentasService.registrarPago.and.returnValue(
      throwError(() => ({ error: { message: 'Fallo de conectividad con banco' } }))
    );

    component.confirmarPago();

    expect(component.isSubmittingPago()).toBeFalse();
    expect(component.errorMessage()).toBe('Fallo de conectividad con banco');
  });

  it('debe emitir closeModal al invocar close()', () => {
    let cerrado = false;
    component.closeModal.subscribe(() => cerrado = true);
    component.close();
    expect(cerrado).toBeTrue();
  });
});
