import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { CatalogoComponent } from './catalogo.component';
import { InventoryService } from '../../../core/services/inventory.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { Insumo, CategoriaInsumo, PrincipioActivo } from '../../../core/models/inventory.model';

describe('CatalogoComponent', () => {
  let component: CatalogoComponent;
  let fixture: ComponentFixture<CatalogoComponent>;
  let mockInventoryService: jasmine.SpyObj<InventoryService>;
  let mockCatalogLookup: jasmine.SpyObj<CatalogLookupService>;

  const mockInsumos: Insumo[] = [
    { id: 'ins-1', codigo: 'INS-01', nombre: 'Paracetamol 500mg', stockActual: 100, unidadMedidaBase: 'Unidad', costoUnitarioBaseUSD: 0.5, categoriaInsumoId: 'cat-1', categoria: 'Medicamento' },
    { id: 'ins-2', codigo: 'INS-02', nombre: 'Gasa Estéril', stockActual: 200, unidadMedidaBase: 'Unidad', costoUnitarioBaseUSD: 0.2, categoriaInsumoId: 'cat-2', categoria: 'Descartable' }
  ];

  const mockCategoriasLookup = [
    { id: 'cat-1', nombre: 'Medicamento', codigo: 'MED' },
    { id: 'cat-2', nombre: 'Descartable', codigo: 'DESC' }
  ];

  const mockCategoriasService: CategoriaInsumo[] = [
    { id: 'cat-1', nombre: 'Medicamento', codigo: 'MED', activo: true, fechaCreacion: new Date().toISOString() },
    { id: 'cat-2', nombre: 'Descartable', codigo: 'DESC', activo: true, fechaCreacion: new Date().toISOString() }
  ];

  const mockPrincipiosActivos: PrincipioActivo[] = [
    { id: 'pa-1', nombre: 'Acetaminofén', activo: true }
  ];

  beforeEach(async () => {
    mockInventoryService = jasmine.createSpyObj('InventoryService', [
      'getInsumos',
      'getPrincipiosActivos',
      'getCategorias',
      'createInsumo',
      'updateInsumo',
      'createCategoria',
      'updateCategoria',
      'deleteCategoria'
    ]);

    mockCatalogLookup = jasmine.createSpyObj('CatalogLookupService', [
      'loadCategoriasInsumo'
    ]);

    mockInventoryService.getInsumos.and.returnValue(of(mockInsumos));
    mockInventoryService.getPrincipiosActivos.and.returnValue(of(mockPrincipiosActivos));
    mockInventoryService.getCategorias.and.returnValue(of(mockCategoriasService));
    mockCatalogLookup.loadCategoriasInsumo.and.returnValue(of(mockCategoriasLookup));

    await TestBed.configureTestingModule({
      imports: [CatalogoComponent],
      providers: [
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: CatalogLookupService, useValue: mockCatalogLookup }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(CatalogoComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente y cargar la lista de categorías e insumos', () => {
    expect(component).toBeTruthy();
    expect(component.insumos()).toHaveSize(2);
    expect(component.categoriasInsumoList()).toHaveSize(2);
    expect(component.principiosActivosList()).toHaveSize(1);
  });

  it('debe preseleccionar dinámicamente el GUID de "Medicamento" como categoriaInsumoId', () => {
    expect(component.insumoForm().categoriaInsumoId).toBe('cat-1');
  });

  it('debe recurrir al fallback de inventoryService si catalogLookup devuelve arreglo vacío', () => {
    mockCatalogLookup.loadCategoriasInsumo.and.returnValue(of([]));
    component.loadData();

    expect(mockInventoryService.getCategorias).toHaveBeenCalled();
    expect(component.categoriasInsumoList()).toHaveSize(2);
  });

  it('debe recurrir al fallback de inventoryService si catalogLookup falla con error', () => {
    mockCatalogLookup.loadCategoriasInsumo.and.returnValue(throwError(() => new Error('Error de red')));
    component.loadData();

    expect(mockInventoryService.getCategorias).toHaveBeenCalled();
    expect(component.categoriasInsumoList()).toHaveSize(2);
  });

  it('debe asignar categoriaInsumoId al editar un insumo existente', () => {
    component.openEditForm(mockInsumos[1]);
    expect(component.insumoForm().categoriaInsumoId).toBe('cat-2');
  });

  it('debe enviar categoriaInsumoId en el DTO al crear un insumo', () => {
    mockInventoryService.createInsumo.and.returnValue(of(mockInsumos[0]));

    component.insumoForm.set({
      codigo: 'TEST-01',
      nombre: 'Test Insumo',
      unidadMedidaBase: 'UNIDAD',
      costoUnitarioBaseUSD: 1.5,
      permiteFraccionamiento: true,
      categoriaInsumoId: 'cat-1',
      stockInicial: 10,
      stockMinimo: 0
    });

    component.saveInsumo();

    expect(mockInventoryService.createInsumo).toHaveBeenCalledWith(
      jasmine.objectContaining({ categoriaInsumoId: 'cat-1' })
    );
  });

  it('debe enviar categoriaInsumoId en el DTO al actualizar un insumo', () => {
    mockInventoryService.updateInsumo.and.returnValue(of(mockInsumos[0]));

    component.openEditForm(mockInsumos[0]);
    component.saveInsumo();

    expect(mockInventoryService.updateInsumo).toHaveBeenCalledWith(
      'ins-1',
      jasmine.objectContaining({ categoriaInsumoId: 'cat-1' })
    );
  });
});
