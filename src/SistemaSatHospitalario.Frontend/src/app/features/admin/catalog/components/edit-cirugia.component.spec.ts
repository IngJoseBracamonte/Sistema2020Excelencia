import { ComponentFixture, TestBed } from '@angular/core/testing';
import { EditCirugiaComponent } from './edit-cirugia.component';
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { of } from 'rxjs';
import { signal } from '@angular/core';

describe('EditCirugiaComponent (Surgical & Operating Room Flow)', () => {
  let component: EditCirugiaComponent;
  let fixture: ComponentFixture<EditCirugiaComponent>;

  let mockCatalogService: any;
  let mockInventoryService: any;
  let mockBillingFacade: any;
  let mockMedicoService: any;

  const mockCirugiaItem: CatalogItem = {
    id: 'cir-001',
    codigo: 'CIR-APP-01',
    descripcion: 'Apendicectomía Laparoscópica',
    precioUsd: 450,
    precioBaseUsd: 450,
    honorarioBase: 150,
    tipo: 'CIRUGIA',
    activo: true,
    complejidad: 'ALTA',
    duracionEstimadaMinutos: 90,
    requiereAnestesia: true,
    tipoAnestesia: 'GENERAL',
    clasificacionRiesgo: 'ASA II',
    sugerenciasIds: []
  } as unknown as CatalogItem;

  beforeEach(async () => {
    mockCatalogService = {
      getItemById: jasmine.createSpy('getItemById').and.returnValue(of(mockCirugiaItem)),
      getItems: jasmine.createSpy('getItems').and.returnValue(of([])),
      updateItem: jasmine.createSpy('updateItem').and.returnValue(of(true)),
      createItem: jasmine.createSpy('createItem').and.returnValue(of('cir-001'))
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
      imports: [EditCirugiaComponent],
      providers: [
        { provide: CatalogService, useValue: mockCatalogService },
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: BillingFacadeService, useValue: mockBillingFacade },
        { provide: MedicoService, useValue: mockMedicoService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EditCirugiaComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debería instanciar el componente de edición quirúrgica', () => {
    expect(component).toBeTruthy();
  });

  it('debería cargar la intervención quirúrgica y poblar nombre, código y precio', () => {
    (component as any).loadItem('cir-001');

    expect(component.nombre()).toBe('Apendicectomía Laparoscópica');
    expect(component.codigo()).toBe('CIR-APP-01');
    expect(component.precioBaseUsd()).toBe(450);
  });

  it('debería sanitizar los datos antes de guardar con CATALOG_EDITOR_TYPES.CIRUGIA', () => {
    component.nombre.set('  Cirugia Test  ');
    component.codigo.set('  cir-test  ');
    component.precioBaseUsd.set(300);
    component.honorarioBase.set(100);

    component.save();

    expect(mockCatalogService.createItem).toHaveBeenCalledWith(jasmine.objectContaining({
      descripcion: 'Cirugia Test',
      codigo: 'CIR-TEST',
      precioUsd: 300,
      honorarioBase: 100,
      tipo: 'CIRUGIA',
      activo: true
    }));
  });
});

