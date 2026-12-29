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
      'registrarPago',
      'anularOrden',
      'restaurarOrden',
      'getOrdenesAnuladas',
      'exportarExcel'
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

  it('debe aplicar el rango de fechas en órdenes e historial y limpiar ambos extremos', () => {
    component.onFechaDesdeChange('2026-12-23');
    expect(component.fechaDesdeFilter()).toBe('2026-12-23');
    expect(mockCuentasService.getOrdenes).toHaveBeenCalledWith('PorPagar', '', '2026-12-23', '');

    component.onFechaHastaChange('2026-12-23');
    expect(component.fechaHastaFilter()).toBe('2026-12-23');
    expect(mockCuentasService.getOrdenes).toHaveBeenCalledWith('PorPagar', '', '2026-12-23', '2026-12-23');

    component.setTab('historial');
    component.onFechaDesdeChange('2026-12-22');
    expect(mockCuentasService.getHistorialPagos).toHaveBeenCalledWith('', '2026-12-22', '2026-12-23');

    component.limpiarFiltroFechas();
    expect(component.fechaDesdeFilter()).toBe('');
    expect(component.fechaHastaFilter()).toBe('');
    expect(component.tieneFiltroFechas()).toBeFalse();
    expect(mockCuentasService.getHistorialPagos).toHaveBeenCalledWith('', '', '');
  });

  it('debe mantener un rango coherente cuando Desde supera Hasta', () => {
    component.onFechaHastaChange('2026-12-22');
    component.onFechaDesdeChange('2026-12-23');

    expect(component.fechaDesdeFilter()).toBe('2026-12-23');
    expect(component.fechaHastaFilter()).toBe('2026-12-23');
  });

  describe('Modal de Pagos y Delegación', () => {
    it('debe abrir y cerrar el modal de abono vinculando la orden seleccionada', () => {
      const orden = mockOrdenes[0];
      component.openPaymentModal(orden);

      expect(component.showPaymentModal()).toBeTrue();
      expect(component.selectedOrden()).toEqual(orden);

      component.closePaymentModal();
      expect(component.showPaymentModal()).toBeFalse();
      expect(component.selectedOrden()).toBeNull();
    });

    it('debe recargar datos al emitirse el evento onPagoRegistrado', () => {
      spyOn(component, 'cargarDatos');
      component.onPagoRegistrado();
      expect(component.cargarDatos).toHaveBeenCalled();
    });
  });

  describe('Soft Delete (Borrar / Anular Orden)', () => {
    it('debe abrir el modal de anulación y ejecutar anularOrden recargando los datos', () => {
      const orden = mockOrdenes[0];
      mockCuentasService.anularOrden.and.returnValue(of({ ...orden, anulada: true, estado: 'Anulada' }));
      spyOn(component, 'cargarDatos');

      component.openAnularOrdenModal(orden);
      expect(component.showAnularOrdenModal()).toBeTrue();
      expect(component.ordenParaAnular()).toEqual(orden);

      component.motivoAnulacionInput.set('Factura duplicada por error');
      component.confirmarAnularOrden();

      expect(mockCuentasService.anularOrden).toHaveBeenCalledWith('ord-1', 'Factura duplicada por error');
      expect(component.showAnularOrdenModal()).toBeFalse();
      expect(component.cargarDatos).toHaveBeenCalled();
    });

    it('debe mostrar mensaje de error dentro del modal si el backend rechaza la anulación por stock consumido', () => {
      const orden = mockOrdenes[0];
      mockCuentasService.anularOrden.and.returnValue(
        throwError(() => ({ error: { message: 'No se puede anular la compra porque el stock ya fue consumido.' } }))
      );

      component.openAnularOrdenModal(orden);
      component.confirmarAnularOrden();

      expect(component.showAnularOrdenModal()).toBeTrue();
      expect(component.anularOrdenErrorMessage()).toBe('No se puede anular la compra porque el stock ya fue consumido.');
    });
  });
});
