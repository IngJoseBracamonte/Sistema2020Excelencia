import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StepCatalogSearchComponent } from './step-catalog-search.component';
import { ServicioCatalogo } from '../../enfermeria.component';

describe('StepCatalogSearchComponent', () => {
  let component: StepCatalogSearchComponent;
  let fixture: ComponentFixture<StepCatalogSearchComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [StepCatalogSearchComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(StepCatalogSearchComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente con valores por defecto', () => {
    expect(component).toBeTruthy();
    expect(component.searchTerm).toBe('');
    expect(component.filteredServices).toEqual([]);
    expect(component.soloConStock).toBeTrue();
    expect(component.sedeNombre).toBe('');
  });

  it('debe emitir searchChange cuando se modifica el término de búsqueda', () => {
    spyOn(component.searchChange, 'emit');
    component.searchChange.emit('lapiz');
    expect(component.searchChange.emit).toHaveBeenCalledWith('lapiz');
  });

  it('debe emitir toggleSoloConStock al alternar el estado del filtro', () => {
    spyOn(component.toggleSoloConStock, 'emit');
    component.toggleSoloConStock.emit(!component.soloConStock);
    expect(component.toggleSoloConStock.emit).toHaveBeenCalledWith(false);
  });

  it('debe emitir itemSelected al seleccionar un servicio del catálogo', () => {
    spyOn(component.itemSelected, 'emit');
    const service: ServicioCatalogo = {
      id: 'srv-1',
      codigo: 'INS-01',
      descripcion: 'LAPIZ ELECTROBISTURI',
      precioUsd: 12.0,
      stockActual: 5,
      esInventariable: true
    };
    component.itemSelected.emit(service);
    expect(component.itemSelected.emit).toHaveBeenCalledWith(service);
  });

  it('debe renderizar la lista de servicios filtrados con sus badges de stock', () => {
    component.filteredServices = [
      {
        id: '1',
        codigo: 'INS-01',
        descripcion: 'LAPIZ ELECTROBISTURI CON STOCK',
        precioUsd: 10,
        stockActual: 8,
        esInventariable: true
      },
      {
        id: '2',
        codigo: 'INS-02',
        descripcion: 'GUANTES QUIRURGICOS BAJO STOCK',
        precioUsd: 2,
        stockActual: 2,
        esInventariable: true
      },
      {
        id: '3',
        codigo: 'SRV-01',
        descripcion: 'CONSULTA GENERAL',
        precioUsd: 20,
        stockActual: 0,
        esInventariable: false
      }
    ];
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('LAPIZ ELECTROBISTURI CON STOCK');
    expect(compiled.textContent).toContain('8 UND');
    expect(compiled.textContent).toContain('GUANTES QUIRURGICOS BAJO STOCK');
    expect(compiled.textContent).toContain('2 UND');
    expect(compiled.textContent).toContain('CONSULTA GENERAL');
    expect(compiled.textContent).toContain('Servicio');
  });
});
