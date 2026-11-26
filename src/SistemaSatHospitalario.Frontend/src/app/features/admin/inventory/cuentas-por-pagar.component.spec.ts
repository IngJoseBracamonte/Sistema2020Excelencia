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
      'getResumenProveedores',
      'registrarPagoAgrupado',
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
    mockCuentasService.getResumenProveedores.and.returnValue(of([]));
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

  describe('Pagos Agrupados por Proveedor', () => {
    it('debe cambiar a pestaña de proveedores agrupados y calcular totalPorPagarUSD', () => {
      mockCuentasService.getResumenProveedores.and.returnValue(of([
        {
          proveedorId: 'prov-1',
          proveedorNombre: 'DROGUERIA CENTRAL',
          proveedorRif: 'J-30111222-1',
          cantidadFacturasPendientes: 2,
          montoTotalFacturadoUSD: 250,
          totalAbonadoUSD: 50,
          saldoPendienteTotalUSD: 200,
          saldoPendienteTotalBs: 10000,
          fechaFacturaMasAntigua: '2026-09-15T10:00:00Z',
          facturasPendientes: [mockOrdenes[0]]
        }
      ]));

      component.setTab('proveedores');

      expect(component.activeTab()).toBe('proveedores');
      expect(mockCuentasService.getResumenProveedores).toHaveBeenCalledWith('', '', '');
      expect(component.resumenProveedores()).toHaveSize(1);
      expect(component.totalPorPagarUSD()).toBe(200);
    });

    it('debe permitir seleccionar múltiples facturas solo del mismo proveedor y abrir el modal agrupado', () => {
      const ordenMismoProv: OrdenCompraInventario = {
        ...mockOrdenes[0],
        id: 'ord-3',
        numeroFactura: 'FAC-1003',
        saldoPendienteUSD: 40
      };
      const ordenOtroProv: OrdenCompraInventario = {
        ...mockOrdenes[0],
        id: 'ord-4',
        proveedorId: 'prov-otro',
        proveedorNombre: 'OTRO PROV',
        numeroFactura: 'FAC-1004',
        saldoPendienteUSD: 90
      };

      component.ordenes.set([mockOrdenes[0], ordenMismoProv, ordenOtroProv]);
      component.toggleOrderBatchSelection(mockOrdenes[0]);

      expect(component.canSelectOrderForBatch(ordenMismoProv)).toBeTrue();
      expect(component.canSelectOrderForBatch(ordenOtroProv)).toBeFalse();

      component.toggleOrderBatchSelection(ordenMismoProv);
      expect(component.selectedOrderIdsForBatch()).toHaveSize(2);
      expect(component.batchSelectionTotalUSD()).toBe(100);

      component.openBatchPaymentFromSelection();
      expect(component.showBatchPaymentModal()).toBeTrue();
      expect(component.batchOrdenesPreseleccionadas()).toEqual(['ord-1', 'ord-3']);
    });

    it('debe limpiar selección y recargar datos al emitirse onPagoAgrupadoRegistrado', () => {
      spyOn(component, 'cargarDatos');
      component.selectedOrderIdsForBatch.set(['ord-1']);
      component.showBatchPaymentModal.set(true);

      component.onPagoAgrupadoRegistrado({
        id: 'lote-1',
        proveedorId: 'prov-1',
        proveedorNombre: 'DROGUERIA CENTRAL',
        fechaPago: '2026-10-20T10:00:00Z',
        montoTotalUSD: 60,
        tasaCambio: 50,
        montoTotalBs: 3000,
        metodoPago: 'TRANSFERENCIA (Bs.)',
        referencia: 'TRF-100',
        usuarioId: 'admin',
        facturasAplicadas: [
          {
            ordenCompraId: 'ord-1',
            numeroFactura: 'FAC-1001',
            montoAplicadoUSD: 60,
            montoAplicadoBs: 3000,
            saldoRestanteUSD: 0,
            estadoResultante: 'Pagado'
          }
        ]
      });

      expect(component.showBatchPaymentModal()).toBeFalse();
      expect(component.selectedOrderIdsForBatch()).toHaveSize(0);
      expect(component.batchSuccessMessage()).toContain('Pago agrupado registrado');
      expect(component.cargarDatos).toHaveBeenCalled();
    });
  });
});
