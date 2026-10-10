import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { HistorialesComponent } from './historiales.component';
import { InventoryService } from '../../../core/services/inventory.service';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { MultiSedeService } from '../../../core/services/multi-sede.service';

describe('HistorialesComponent - Trazabilidad y Kárdex de Inventario', () => {
  let component: HistorialesComponent;
  let fixture: ComponentFixture<HistorialesComponent>;

  let inventoryServiceSpy: jasmine.SpyObj<InventoryService>;
  let cxpServiceSpy: jasmine.SpyObj<CuentasPorPagarService>;
  let multiSedeServiceSpy: jasmine.SpyObj<MultiSedeService>;

  beforeEach(async () => {
    inventoryServiceSpy = jasmine.createSpyObj('InventoryService', [
      'getTiposMovimiento',
      'getHistorialMovimientos'
    ]);
    cxpServiceSpy = jasmine.createSpyObj('CuentasPorPagarService', [
      'getOrdenes',
      'getFacturas'
    ]);
    multiSedeServiceSpy = jasmine.createSpyObj('MultiSedeService', [
      'getPedidosHistorial'
    ]);

    inventoryServiceSpy.getTiposMovimiento.and.returnValue(of([
      { id: '1', nombre: 'Ingreso' },
      { id: '2', nombre: 'Descarte' },
      { id: '3', nombre: 'Consumo' }
    ]));
    inventoryServiceSpy.getHistorialMovimientos.and.returnValue(of([
      { id: 'mov-1', insumoNombre: 'Paracetamol', cantidad: 50, tipoMovimiento: 'Ingreso' }
    ]));
    cxpServiceSpy.getOrdenes.and.returnValue(of([
      { id: 'oc-1', proveedorNombre: 'Droguería Central', totalUSD: 500 }
    ] as any));
    cxpServiceSpy.getFacturas.and.returnValue(of([
      { id: 'fac-1', numeroFactura: 'FAC-991', saldoPendienteUSD: 200 }
    ] as any));
    multiSedeServiceSpy.getPedidosHistorial.and.returnValue(of([
      { id: 'ped-1', numeroPedido: 'PED-2026-001', estado: 'Completado' }
    ] as any));

    await TestBed.configureTestingModule({
      imports: [HistorialesComponent],
      providers: [
        { provide: InventoryService, useValue: inventoryServiceSpy },
        { provide: CuentasPorPagarService, useValue: cxpServiceSpy },
        { provide: MultiSedeService, useValue: multiSedeServiceSpy }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(HistorialesComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar en el tab "ingresos"', () => {
    expect(component).toBeTruthy();
    expect(component.activeTab()).toBe('ingresos');
    expect(inventoryServiceSpy.getHistorialMovimientos).toHaveBeenCalledWith('Ingreso', '', '', '');
    expect(component.historialIngresos()).toHaveSize(1);
  });

  it('debe cambiar de tab a "compras" y cargar las órdenes de compra', () => {
    component.setTab('compras');

    expect(component.activeTab()).toBe('compras');
    expect(cxpServiceSpy.getOrdenes).toHaveBeenCalled();
    expect(component.historialCompras()).toHaveSize(1);
  });

  it('debe cambiar de tab a "pedidos" y cargar el historial de pedidos inter-sede', () => {
    component.setTab('pedidos');

    expect(component.activeTab()).toBe('pedidos');
    expect(multiSedeServiceSpy.getPedidosHistorial).toHaveBeenCalled();
    expect(component.historialPedidos()).toHaveSize(1);
    expect(component.historialPedidos()[0].numeroPedido).toBe('PED-2026-001');
  });

  it('debe cambiar de tab a "descartes" y cargar movimientos de descarte', () => {
    component.setTab('descartes');

    expect(component.activeTab()).toBe('descartes');
    expect(inventoryServiceSpy.getHistorialMovimientos).toHaveBeenCalledWith('Descarte', '', '', '');
    expect(component.historialDescartes()).toHaveSize(1);
  });

  it('debe cambiar de tab a "cxp" y cargar las cuentas por pagar', () => {
    component.setTab('cxp');

    expect(component.activeTab()).toBe('cxp');
    expect(cxpServiceSpy.getFacturas).toHaveBeenCalled();
    expect(component.historialCxp()).toHaveSize(1);
  });

  it('debe limpiar filtros y recargar el tab activo con resetFilters', () => {
    component.fechaDesde.set('2026-01-01');
    component.fechaHasta.set('2026-01-31');
    component.searchQuery.set('Antibiótico');

    component.resetFilters();

    expect(component.fechaDesde()).toBe('');
    expect(component.fechaHasta()).toBe('');
    expect(component.searchQuery()).toBe('');
    expect(inventoryServiceSpy.getHistorialMovimientos).toHaveBeenCalled();
  });
});
