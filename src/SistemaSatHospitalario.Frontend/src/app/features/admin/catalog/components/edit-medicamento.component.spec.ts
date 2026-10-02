import { ComponentFixture, TestBed } from '@angular/core/testing';
import { EditMedicamentoComponent } from './edit-medicamento.component';
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { of, throwError } from 'rxjs';
import { signal } from '@angular/core';

describe('EditMedicamentoComponent (Pharma & Inventory Flow)', () => {
  let component: EditMedicamentoComponent;
  let fixture: ComponentFixture<EditMedicamentoComponent>;

  let mockCatalogService: any;
  let mockInventoryService: any;
  let mockBillingFacade: any;
  let mockMedicoService: any;

  const mockMedItem: CatalogItem = {
    id: 'med-001',
    codigo: 'MED-IBU-400',
    descripcion: 'Ibuprofeno 400mg Comprimidos',
    precioUsd: 2.5,
    honorarioBase: 0,
    tipo: 'MEDICAMENTO',
    activo: true,
    sugerenciasIds: []
  } as unknown as CatalogItem;

  beforeEach(async () => {
    mockCatalogService = {
      getItemById: jasmine.createSpy('getItemById').and.returnValue(of(mockMedItem)),
      getUnifiedCatalog: jasmine.createSpy('getUnifiedCatalog').and.returnValue(of([mockMedItem])),
      getItems: jasmine.createSpy('getItems').and.returnValue(of([])),
      updateItem: jasmine.createSpy('updateItem').and.returnValue(of(true)),
      createItem: jasmine.createSpy('createItem').and.returnValue(of('med-001'))
    };

    mockInventoryService = {
      getInsumos: jasmine.createSpy('getInsumos').and.returnValue(of([])),
      getRecetas: jasmine.createSpy('getRecetas').and.returnValue(of([]))
    };

    mockBillingFacade = {
      tasaCambioDia: signal(36.5)
    };

    mockMedicoService = {
      getAll: jasmine.createSpy('getAll').and.returnValue(of([]))
    };

    await TestBed.configureTestingModule({
      imports: [EditMedicamentoComponent],
      providers: [
        { provide: CatalogService, useValue: mockCatalogService },
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: BillingFacadeService, useValue: mockBillingFacade },
        { provide: MedicoService, useValue: mockMedicoService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EditMedicamentoComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debería instanciar el componente de farmacia e insumos', () => {
    expect(component).toBeTruthy();
  });

  it('debería cargar el medicamento y poblar campos básicos', () => {
    (component as any).loadItem('med-001');

    expect(component.nombre()).toBe('Ibuprofeno 400mg Comprimidos');
    expect(component.codigo()).toBe('MED-IBU-400');
    expect(component.precioBaseUsd()).toBe(2.5);
  });

  it('debería validar campos obligatorios y mostrar mensaje de error contextual si falta nombre, código o precio <= 0', () => {
    component.nombre.set('');
    component.codigo.set('MED-KIT-01');
    component.precioBaseUsd.set(10);
    component.save();

    expect(component.errorMessage()).toContain('nombre');
    expect(component.isSaving()).toBeFalse();
    expect(mockCatalogService.createItem).not.toHaveBeenCalled();

    component.nombre.set('Kit de Higiene');
    component.codigo.set('');
    component.precioBaseUsd.set(10);
    component.save();

    expect(component.errorMessage()).toContain('código');
    expect(component.isSaving()).toBeFalse();
    expect(mockCatalogService.createItem).not.toHaveBeenCalled();

    component.nombre.set('Kit de Higiene');
    component.codigo.set('MED-KIT-01');
    component.precioBaseUsd.set(0);
    component.save();

    expect(component.errorMessage()).toContain('precio base');
    expect(component.isSaving()).toBeFalse();
    expect(mockCatalogService.createItem).not.toHaveBeenCalled();
  });

  it('debería enviar recetaInsumos mapeados desde bomLines con las 4 líneas al crear un Kit', () => {
    component.nombre.set('Kit de Higiene Personal');
    component.codigo.set('KIT-HIG-01');
    component.precioBaseUsd.set(15.5);

    component.bomLines.set([
      { insumoId: 'guid-1', insumoCodigo: 'CLE00870', insumoNombre: 'JABON DE BAÑO', cantidad: 1, unidadMedida: 'Unidad' },
      { insumoId: 'guid-2', insumoCodigo: 'CLE00990', insumoNombre: 'PAPEL HIGIENICO', cantidad: 1, unidadMedida: 'Unidad' },
      { insumoId: 'guid-3', insumoCodigo: 'CLE00860', insumoNombre: 'CEPILLO DE DIENTES', cantidad: 1, unidadMedida: 'Unidad' },
      { insumoId: 'guid-4', insumoCodigo: 'CLE00960', insumoNombre: 'CREMA DENTAL', cantidad: 1, unidadMedida: 'Unidad' }
    ]);

    component.save();

    expect(mockCatalogService.createItem).toHaveBeenCalled();
    const payload = mockCatalogService.createItem.calls.mostRecent().args[0];
    expect(payload.descripcion).toBe('Kit de Higiene Personal');
    expect(payload.codigo).toBe('KIT-HIG-01');
    expect(payload.precioUsd).toBe(15.5);
    expect(payload.recetaInsumos).toBeDefined();
    expect(payload.recetaInsumos).toHaveSize(4);
    expect(payload.recetaInsumos[0].insumoId).toBe('guid-1');
    expect(payload.recetaInsumos[0].cantidad).toBe(1);
    expect(payload.recetaInsumos[0].unidadMedidaConsumo).toBe('Unidad');
  });

  it('debería capturar errores HTTP del backend y desplegar errorMessage en el modal sin cerrarlo', () => {
    mockCatalogService.createItem.and.returnValue(throwError(() => ({
      error: { message: 'Field Activo does not have a default value' }
    })));

    spyOn(component.closed, 'emit');

    component.nombre.set('Kit de Higiene Personal');
    component.codigo.set('KIT-HIG-01');
    component.precioBaseUsd.set(15.5);

    component.save();

    expect(component.isSaving()).toBeFalse();
    expect(component.errorMessage()).toBe('Field Activo does not have a default value');
    expect(component.closed.emit).not.toHaveBeenCalled();
  });
});
