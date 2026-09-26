import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { FormsModule } from '@angular/forms';
import { of, throwError } from 'rxjs';
import { CuentasPorPagarComponent } from './cuentas-por-pagar.component';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { OrdenCompraInventario, PagoProveedor, MONEDA_USD_ID, MONEDA_BS_ID } from '../../../core/models/cuentas-por-pagar.model';

describe('CuentasPorPagarComponent', () => {
  let component: CuentasPorPagarComponent;
  let fixture: ComponentFixture<CuentasPorPagarComponent>;
  let mockCuentasService: jasmine.SpyObj<CuentasPorPagarService>;
  let mockSettingsService: jasmine.SpyObj<SettingsService>;
  let mockCatalogService: jasmine.SpyObj<CatalogService>;

  const mockOrdenes: OrdenCompraInventario[] = [
    {
      id: 'ord-1',
      numeroFactura: 'FAC-1001',
      proveedorId: 'prov-1',
      proveedorNombre: 'DROGUERIA CENTRAL',
      fechaEmision: '2026-09-20T10:00:00Z',
      montoTotalUSD: 100.00,
      totalAbonadoUSD: 40.00,
      saldoPendienteUSD: 60.00,
      montoTotalBs: 5000.00,
      porcentajeRetencionIva: 75,
      montoIvaRetenidoUSD: 12.00,
      montoTotalFacturaUSD: 112.00,
      estado: 'PorPagar',
      observaciones: 'Compra de medicamentos',
      pagos: []
    },
    {
      id: 'ord-2',
      numeroFactura: 'FAC-1002',
      proveedorId: 'prov-2',
      proveedorNombre: 'FARMACEUTICA DEL ESTE',
      fechaEmision: '2026-09-21T11:00:00Z',
      montoTotalUSD: 50.00,
      totalAbonadoUSD: 50.00,
      saldoPendienteUSD: 0.00,
      montoTotalBs: 2500.00,
      porcentajeRetencionIva: 0,
      montoIvaRetenidoUSD: 0,
      montoTotalFacturaUSD: 50.00,
      estado: 'Pagado',
      observaciones: 'Saldada',
      pagos: []
    }
  ];

  const mockPagos: PagoProveedor[] = [
    {
      id: 'pago-1',
      ordenCompraId: 'ord-1',
      numeroFactura: 'FAC-1001',
      proveedorNombre: 'DROGUERIA CENTRAL',
      fechaPago: '2026-09-22T14:30:00Z',
      montoAbonadoUSD: 40.00,
      tasaCambio: 50.00,
      montoAbonadoBs: 2000.00,
      metodoPago: 'TRANSFERENCIA (Bs.)',
      referencia: 'REF-789012',
      usuarioId: 'admin'
    }
  ];

  const mockMetodos = [
    { id: '1', nombre: 'EFECTIVO USD ($)', valor: '1', grupoMoneda: 1, activo: true },
    { id: '2', nombre: 'PAGO MÓVIL (Bs.)', valor: '2', grupoMoneda: 2, activo: true }
  ];

  beforeEach(async () => {
    mockCuentasService = jasmine.createSpyObj('CuentasPorPagarService', [
      'getOrdenes',
      'getHistorialPagos',
      'registrarPago'
    ]);
    mockSettingsService = jasmine.createSpyObj('SettingsService', [], {
      tasa$: of(50.00)
    });
    mockCatalogService = jasmine.createSpyObj('CatalogService', [
      'getPaymentMethods'
    ]);

    mockCuentasService.getOrdenes.and.returnValue(of(mockOrdenes));
    mockCuentasService.getHistorialPagos.and.returnValue(of(mockPagos));
    mockCatalogService.getPaymentMethods.and.returnValue(of(mockMetodos));

    await TestBed.configureTestingModule({
      imports: [HttpClientTestingModule, FormsModule, CuentasPorPagarComponent],
      providers: [
        { provide: CuentasPorPagarService, useValue: mockCuentasService },
        { provide: SettingsService, useValue: mockSettingsService },
        { provide: CatalogService, useValue: mockCatalogService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(CuentasPorPagarComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar listas y configuraciones', () => {
    expect(component).toBeTruthy();
    expect(component.ordenes()).toHaveSize(2);
    expect(component.tasaOficial()).toBe(50.00);
    expect(component.metodosPago()).toHaveSize(2);
  });

  it('debe calcular KPIs de Por Pagar Total y Abonado Acumulado en USD', () => {
    expect(component.totalPorPagarUSD()).toBe(60.00);
    expect(component.totalPagadoUSD()).toBe(90.00);
  });

  it('debe filtrar ordenes por estado y recargar datos', () => {
    component.setEstadoFilter('Pagado');
    expect(component.estadoFilter()).toBe('Pagado');
    expect(mockCuentasService.getOrdenes).toHaveBeenCalledWith('Pagado', '', '', '');
  });

  it('debe cambiar de pestaña a historial y cargar pagos de auditoría', () => {
    component.setTab('historial');
    expect(component.activeTab()).toBe('historial');
    expect(mockCuentasService.getHistorialPagos).toHaveBeenCalledWith('', '', '');
    expect(component.historialPagos()).toHaveSize(1);
  });

  it('debe sanitizar numeros con coma y punto mediante parseNumeric', () => {
    expect(component.parseNumeric('123,45')).toBe(123.45);
    expect(component.parseNumeric('100.50')).toBe(100.50);
    expect(component.parseNumeric(null)).toBe(0);
    expect(component.parseNumeric('')).toBe(0);
    expect(component.parseNumeric('invalido')).toBe(0);
  });

  describe('Modal de Pagos y Conversión Multidivisa', () => {
    it('debe abrir modal preseleccionando la orden y calculando saldo pendiente', () => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);

      expect(component.showPaymentModal()).toBeTrue();
      expect(component.selectedOrden()).toEqual(orden);
      expect(component.tasaCambioInput()).toBe(50.00);
      expect(component.montoAbonarInput()).toBe(orden.saldoPendienteUSD);
      expect(component.saldoRestanteCalculado()).toBe(0);
    });

    it('debe convertir reactivamente a USD y saldo restante cuando el metodo es en Bs', () => {
      const orden = mockOrdenes[0]; // Saldo: $60.00
      component.openPaymentModal(orden);

      // Cambiar a método en Bs (id: '2', Pago Móvil)
      component.onMetodoPagoChange('2');
      expect(component.esMetodoBs()).toBeTrue();

      // Monto equivalente inicial en Bs = 60 * 50 = 3000 Bs
      expect(component.montoAbonarInput()).toBe(3000.00);

      // Si el usuario ingresa 1500 Bs con tasa 50:
      component.onMontoAbonarChange('1500');
      expect(component.montoAbonoUSDCalculado()).toBe(30.00); // 1500 / 50 = 30 USD
      expect(component.saldoRestanteCalculado()).toBe(30.00); // 60 - 30 = 30 USD
    });

    it('debe validar que el monto y la tasa sean mayores a cero', () => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);

      component.montoAbonarInput.set(0);
      component.confirmarPago();
      expect(component.errorMessage()).toContain('mayor a cero');

      component.montoAbonarInput.set(10);
      component.tasaCambioInput.set(0);
      component.confirmarPago();
      expect(component.errorMessage()).toContain('tasa de cambio debe ser mayor a cero');
    });

    it('debe validar que la referencia no este en blanco', () => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);
      component.montoAbonarInput.set(10);
      component.tasaCambioInput.set(50);
      component.referenciaInput.set('   ');

      component.confirmarPago();
      expect(component.errorMessage()).toContain('número de referencia');
    });

    it('debe validar que el abono no exceda el saldo pendiente', () => {
      const orden = mockOrdenes[0]; // Saldo $60.00
      component.openPaymentModal(orden);
      component.montoAbonarInput.set(100.00); // Excede $60
      component.referenciaInput.set('REF-1234');

      component.confirmarPago();
      expect(component.errorMessage()).toContain('supera el saldo pendiente');
    });

    it('debe registrar el pago con exito y tolerar diferencias de redondeo <= 0.005', fakeAsync(() => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);

      mockCuentasService.registrarPago.and.returnValue(of({
        id: 'pago-nuevo',
        ordenCompraId: orden.id,
        numeroFactura: orden.numeroFactura,
        proveedorNombre: orden.proveedorNombre,
        fechaPago: new Date().toISOString(),
        montoAbonadoUSD: 60.00,
        tasaCambio: 50.00,
        montoAbonadoBs: 3000.00,
        metodoPago: 'EFECTIVO USD ($)',
        referencia: 'REF-COMPLETA',
        usuarioId: 'admin'
      }));

      component.montoAbonarInput.set(59.998); // Redondeo dentro de tolerancia <= 0.005
      component.referenciaInput.set('REF-COMPLETA');
      component.observacionesInput.set('Cancelación completa');

      component.confirmarPago();

      expect(mockCuentasService.registrarPago).toHaveBeenCalledWith(jasmine.objectContaining({
        ordenCompraId: orden.id,
        montoAbonadoUSD: 60.00, // Ajustado exactamente al saldo
        referencia: 'REF-COMPLETA'
      }));

      expect(component.successMessage()).toContain('exitosamente');
      tick(1300);
      expect(component.showPaymentModal()).toBeFalse();
    }));

    it('debe manejar errores de la API al registrar el pago', () => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);
      component.montoAbonarInput.set(20.00);
      component.referenciaInput.set('REF-FAIL');

      mockCuentasService.registrarPago.and.returnValue(
        throwError(() => ({ error: { message: 'Fallo de conectividad con banco' } }))
      );

      component.confirmarPago();

      expect(component.isSubmittingPago()).toBeFalse();
      expect(component.errorMessage()).toBe('Fallo de conectividad con banco');
    });
  });
});
