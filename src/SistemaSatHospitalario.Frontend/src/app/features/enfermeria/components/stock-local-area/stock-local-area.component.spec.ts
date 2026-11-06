import { ComponentFixture, TestBed, fakeAsync, tick } from '@angular/core/testing';
import { StockLocalAreaComponent, StockSedeItem } from './stock-local-area.component';
import { InventoryService } from '../../../../core/services/inventory.service';
import { MultiSedeService } from '../../../../core/services/multi-sede.service';
import { of } from 'rxjs';

describe('StockLocalAreaComponent - Acta de Entrega y Stock', () => {
  let component: StockLocalAreaComponent;
  let fixture: ComponentFixture<StockLocalAreaComponent>;
  let inventoryServiceMock: jasmine.SpyObj<InventoryService>;
  let multiSedeServiceMock: jasmine.SpyObj<MultiSedeService>;

  const mockStock: StockSedeItem[] = [
    {
      insumoId: 'ins-01',
      codigo: 'MED-001',
      nombre: 'Paracetamol 500mg',
      unidadMedidaBase: 'TABLETA',
      stockActual: 100
    },
    {
      insumoId: 'ins-02',
      codigo: 'MED-002',
      nombre: 'Ibuprofeno 400mg',
      unidadMedidaBase: 'TABLETA',
      stockActual: 50
    }
  ];

  beforeEach(async () => {
    inventoryServiceMock = jasmine.createSpyObj('InventoryService', ['getStockSedeById']);
    multiSedeServiceMock = jasmine.createSpyObj('MultiSedeService', ['getSedes']);

    inventoryServiceMock.getStockSedeById.and.returnValue(of(mockStock));
    multiSedeServiceMock.getSedes.and.returnValue(of([
      { id: '10000000-0000-0000-0000-000000000002', codigo: 'EMERGENCIA', nombre: 'Emergencia', esPrincipal: false, activo: true }
    ]));

    await TestBed.configureTestingModule({
      imports: [StockLocalAreaComponent],
      providers: [
        { provide: InventoryService, useValue: inventoryServiceMock },
        { provide: MultiSedeService, useValue: multiSedeServiceMock }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(StockLocalAreaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse exitosamente e inicializar valores por defecto', () => {
    expect(component).toBeTruthy();
    expect(component.showActaModal()).toBeFalse();
  });

  it('debe abrir el modal del acta con fecha y hora actual generada', () => {
    component.abrirModalActa();
    expect(component.showActaModal()).toBeTrue();
    expect(component.fechaHoraActa()).toBeTruthy();
    expect(component.fechaHoraActa().length).toBeGreaterThan(0);
  });

  it('debe cerrar el modal y ejecutar window.print sin abrir popups about:blank al imprimir el acta', fakeAsync(() => {
    spyOn(window, 'print');
    spyOn(window, 'open');

    component.abrirModalActa();
    expect(component.showActaModal()).toBeTrue();

    component.usuarioEntregaNombre.set('Lic. Maria Perez');
    component.usuarioEntregaCedula.set('V-12345678');
    component.usuarioRecibeNombre.set('Lic. Juan Gomez');
    component.usuarioRecibeCedula.set('V-87654321');

    component.imprimirActa();

    // El modal debe cerrarse de inmediato para no superponerse con la vista de impresión
    expect(component.showActaModal()).toBeFalse();

    // No debe abrir pestañas en blanco (about:blank)
    expect(window.open).not.toHaveBeenCalled();

    // Avanza el temporizador para la llamada a print()
    tick(200);

    expect(window.print).toHaveBeenCalledTimes(1);
  }));

  it('debe filtrar los insumos en base al término de búsqueda', () => {
    component.stockItems.set(mockStock);
    component.searchTerm.set('ibuprofeno');
    fixture.detectChanges();

    const filtrados = component.filteredStock();
    expect(filtrados).toHaveSize(1);
    expect(filtrados[0].codigo).toBe('MED-002');
  });

  it('debe resolver la sede correctamente al cambiar el nombre del área', () => {
    component.areaNombre = 'Área de Cirugía y Quirófano';
    expect(component.areaNombreSignal()).toContain('CIRUGÍA');
    expect(component.sedeIdSignal()).toBe('10000000-0000-0000-0000-000000000005');
  });

  it('debe renderizar el contenedor de impresión (.print-only-container) con el membrete, tabla y firmas', () => {
    component.stockItems.set(mockStock);
    component.usuarioEntregaNombre.set('Lic. Maria Perez');
    component.usuarioEntregaCedula.set('V-12345678');
    component.usuarioRecibeNombre.set('Lic. Carlos Gomez');
    component.usuarioRecibeCedula.set('V-87654321');
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    const printContainer = compiled.querySelector('.print-only-container');
    expect(printContainer).toBeTruthy();

    const text = printContainer?.textContent || '';
    expect(text).toContain('ACTA DE ENTREGA – RECEPCIÓN DE INVENTARIO DE TURNO');
    expect(text).toContain('Paracetamol 500mg');
    expect(text).toContain('Ibuprofeno 400mg');
    expect(text).toContain('Lic. Maria Perez');
    expect(text).toContain('Lic. Carlos Gomez');
  });
});
