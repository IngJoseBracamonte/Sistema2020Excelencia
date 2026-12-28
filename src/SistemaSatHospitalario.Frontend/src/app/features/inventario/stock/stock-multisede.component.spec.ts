import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StockMultisedeComponent } from './stock-multisede.component';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { InventoryService } from '../../../core/services/inventory.service';
import { MultiSedeService } from '../../../core/services/multi-sede.service';
import { ServerTimeService } from '../../../core/services/server-time.service';
import { of } from 'rxjs';

describe('StockMultisedeComponent', () => {
  let component: StockMultisedeComponent;
  let fixture: ComponentFixture<StockMultisedeComponent>;
  let inventoryServiceMock: any;
  let multiSedeServiceMock: any;

  beforeEach(async () => {
    inventoryServiceMock = {
      getInsumos: jasmine.createSpy('getInsumos').and.returnValue(of([
        { id: '1', codigo: 'INS01', nombre: 'Gasas Esteriles', stockActual: 10, unidadMedidaBase: 'UNIDAD' }
      ])),
      getCategorias: jasmine.createSpy('getCategorias').and.returnValue(of([])),
      exportarReporteInventario: jasmine.createSpy('exportarReporteInventario').and.returnValue(of(new Blob())),
      getStockConsolidado: jasmine.createSpy('getStockConsolidado').and.returnValue(of([
        { insumoId: '1', codigo: 'INS01', nombre: 'Gasas Esteriles', stockActual: 25, unidadMedidaBase: 'UNIDAD', stockMinimo: 5 }
      ])),
      getStockSedeById: jasmine.createSpy('getStockSedeById').and.returnValue(of([])),
      getKardex: jasmine.createSpy('getKardex').and.returnValue(of({
        initialBalance: 10,
        totalEntradas: 20,
        totalSalidas: 5,
        finalBalance: 25,
        movimientos: [
          {
            id: 'm1',
            insumoId: '1',
            insumoNombre: 'Gasas Esteriles',
            insumoCodigo: 'INS01',
            sedeId: 's1',
            sedeNombre: 'Emergencia',
            tipoMovimiento: 'TransferenciaEntrada',
            cantidadBase: 20,
            unidadMedida: 'UNIDAD',
            usuario: 'Admin',
            motivo: 'Reposición',
            fecha: new Date().toISOString()
          }
        ]
      })),
      exportarKardexExcel: jasmine.createSpy('exportarKardexExcel').and.returnValue(of(new Blob()))
    };

    multiSedeServiceMock = {
      getSedes: jasmine.createSpy('getSedes').and.returnValue(of([
        { id: 's1', codigo: 'EMG', nombre: 'Emergencia', esPrincipal: false, activo: true },
        { id: 's2', codigo: 'PRN', nombre: 'Almacén Principal', esPrincipal: true, activo: true }
      ]))
    };

    await TestBed.configureTestingModule({
      imports: [StockMultisedeComponent, HttpClientTestingModule],
      providers: [
        { provide: InventoryService, useValue: inventoryServiceMock },
        { provide: MultiSedeService, useValue: multiSedeServiceMock },
        { provide: ServerTimeService, useValue: { getServerDate: () => of('2026-12-24') } }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(StockMultisedeComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente', () => {
    expect(component).toBeTruthy();
  });

  it('debe inicializar el rango del Kárdex con la fecha calendario del servidor', () => {
    expect(component.kardexFechaDesde()).toBe('2026-12-24');
    expect(component.kardexFechaHasta()).toBe('2026-12-24');
  });

  it('debe cargar stock consolidado global al seleccionar TODAS', () => {
    component.onSedeChange('TODAS');
    expect(inventoryServiceMock.getStockConsolidado).toHaveBeenCalled();
    expect(component.stockItems()).toHaveSize(1);
    expect(component.stockItems()[0].stockActual).toBe(25);
  });

  it('debe filtrar stock diferente de cero e incluir saldos negativos', () => {
    component.stockItems.set([
      { insumoId: 'pos', codigo: 'POS', nombre: 'Stock positivo', unidadMedidaBase: 'UND', stockActual: 5 },
      { insumoId: 'zero', codigo: 'ZERO', nombre: 'Stock en cero', unidadMedidaBase: 'UND', stockActual: 0 },
      { insumoId: 'neg', codigo: 'NEG', nombre: 'Stock negativo', unidadMedidaBase: 'UND', stockActual: -2 }
    ]);
    component.filtroStock.set('diferente-de-cero');

    expect(component.filteredStock().map(item => item.insumoId)).toEqual(['pos', 'neg']);
  });

  it('debe filtrar solo stock positivo cuando se selecciona Stock mayor que 0', () => {
    component.stockItems.set([
      { insumoId: 'pos', codigo: 'POS', nombre: 'Stock positivo', unidadMedidaBase: 'UND', stockActual: 5 },
      { insumoId: 'zero', codigo: 'ZERO', nombre: 'Stock en cero', unidadMedidaBase: 'UND', stockActual: 0 },
      { insumoId: 'neg', codigo: 'NEG', nombre: 'Stock negativo', unidadMedidaBase: 'UND', stockActual: -2 }
    ]);
    component.filtroStock.set('positivo');

    expect(component.filteredStock().map(item => item.insumoId)).toEqual(['pos']);
  });

  it('debe cambiar de pestaña a Kardex y cargar los movimientos', () => {
    component.onTabChange('kardex');
    expect(component.activeTab()).toBe('kardex');
    expect(inventoryServiceMock.getKardex).toHaveBeenCalled();
    expect(component.kardexResult()?.finalBalance).toBe(25);
  });

  it('debe exportar el Kárdex con los filtros seleccionados', () => {
    component.kardexSedeId.set('s1');
    component.kardexInsumoId.set('1');
    component.kardexFechaDesde.set('2025-01-01');
    component.kardexFechaHasta.set('2025-01-31');

    component.exportarKardexExcel();

    expect(inventoryServiceMock.exportarKardexExcel).toHaveBeenCalledWith(
      's1',
      '1',
      '2025-01-01',
      '2025-01-31'
    );
    expect(component.isKardexExporting()).toBeFalse();
  });
});
