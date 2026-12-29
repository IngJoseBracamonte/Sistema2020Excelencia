import { ComponentFixture, TestBed } from '@angular/core/testing';
import { EditServicioComponent } from './edit-servicio.component'
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { of } from 'rxjs';
import { formatAndSanitizeCatalogItem } from '../models/catalog-edit.models';
import { signal } from '@angular/core';

describe('EditServicioComponent (Base Service Catalog Editor)', () => {
  let component: EditServicioComponent;
  let fixture: ComponentFixture<EditServicioComponent>;

  let mockCatalogService: any;
  let mockInventoryService: any;
  let mockBillingFacade: any;
  let mockMedicoService: any;

  const mockServicioItem: CatalogItem = {
    id: 'serv-001',
    codigo: 'SERV-001',
    descripcion: 'Atención Médica General',
    precioUsd: 30,
    tipo: 'SERVICIO',
    editorType: 'SERVICIO',
    activo: true,
    sugerenciasIds: ['serv-002']
  } as unknown as CatalogItem;

  beforeEach(async () => {
    mockCatalogService = {
      getItemById: jasmine.createSpy('getItemById').and.returnValue(of(mockServicioItem)),
      getUnifiedCatalog: jasmine.createSpy('getUnifiedCatalog').and.returnValue(of([mockServicioItem])),
      getItems: jasmine.createSpy('getItems').and.returnValue(of([mockServicioItem])),
      updateItem: jasmine.createSpy('updateItem').and.returnValue(of(true)),
      createItem: jasmine.createSpy('createItem').and.returnValue(of('serv-001'))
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
      imports: [EditServicioComponent],
      providers: [
        { provide: CatalogService, useValue: mockCatalogService },
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: BillingFacadeService, useValue: mockBillingFacade },
        { provide: MedicoService, useValue: mockMedicoService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(EditServicioComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debería instanciar correctamente el componente de edición de Servicio Base', () => {
    expect(component).toBeTruthy();
  });

  it('debería iniciar los nuevos servicios como Servicio General y no como consulta', () => {
    expect(component.naturalezaServicio()).toBe('SERVICIO_GENERAL');
    expect(component.tipoServicioId()).toBe(0);
    expect((component as any).getItemPayload().tipo).toBe('SERVICIO');
    expect((component as any).getItemPayload().tipoServicioId).toBe(0);
  });

  it('debería poblar la información del servicio base al cargar un ID', () => {
    (component as any).loadItem('serv-001');

    expect(component.nombre()).toBe('Atención Médica General');
    expect(component.codigo()).toBe('SERV-001');
    expect(component.precioBaseUsd()).toBe(30);
    expect(component.selectedSugerenciasIds()).toEqual(['serv-002']);
  });

  it('debería guardar un nuevo servicio base con tipo SERVICIO', () => {
    spyOn(component.saved, 'emit');
    spyOn(component.closed, 'emit');

    component.nombre.set('Servicio General Diagnóstico');
    component.codigo.set('SERV-DIAG-01');
    component.precioBaseUsd.set(50);
    component.activo.set(true);

    component.save();

    expect(mockCatalogService.createItem).toHaveBeenCalledWith(jasmine.objectContaining({
      descripcion: 'Servicio General Diagnóstico',
      codigo: 'SERV-DIAG-01',
      precioUsd: 50,
      tipo: 'SERVICIO',
      tipoServicioId: 0,
      requiereInventario: false,
      activo: true
    }));
    expect(component.saved.emit).toHaveBeenCalled();
  });

  it('debería permitir guardar un servicio informe con precio base menor al honorario médico porque se suman al facturar', () => {
    spyOn(component.saved, 'emit');
    spyOn(component.closed, 'emit');

    component.setNaturalezaServicio('INFORME'); // Informe Médico
    component.nombre.set('ECOGRAFIA ABDOMINAL');
    component.codigo.set('SRV-4068');
    component.precioBaseUsd.set(20);
    component.honorarioBase.set(30);
    component.activo.set(true);

    component.save();

    expect(component.errorMessage()).toBeNull();
    expect(mockCatalogService.createItem).toHaveBeenCalledWith(jasmine.objectContaining({
      descripcion: 'ECOGRAFIA ABDOMINAL',
      codigo: 'SRV-4068',
      precioUsd: 20,
      honorarioBase: 30,
      tipo: 'INFORME',
      tipoServicioId: 6,
      esServicioInforme: true,
      activo: true
    }));
    expect(component.saved.emit).toHaveBeenCalled();
  });

  it('debe enviar los componentes BOM y activar inventario sin etiquetar el servicio como consulta', () => {
    component.nombre.set('KIT DE PRUEBA');
    component.codigo.set('KIT01');
    component.precioBaseUsd.set(25);
    component.bomLines.set([{
      insumoId: 'ins-001',
      insumoCodigo: 'INS-001',
      insumoNombre: 'COMPONENTE',
      cantidad: 2,
      unidadMedida: 'UNIDAD'
    }]);

    const payload = (component as any).getItemPayload();
    const sanitized = formatAndSanitizeCatalogItem(payload, 'SERVICIO');

    expect(payload.tipo).toBe('SERVICIO');
    expect(payload.tipoServicioId).toBe(5);
    expect(payload.requiereInventario).toBeTrue();
    expect(sanitized.recetaInsumos).toEqual([{ insumoId: 'ins-001', cantidad: 2, unidadMedidaConsumo: 'UNIDAD' }]);
  });

  it('preserva el TipoServicioId histórico al editar un combo BOM', () => {
    component.isEditing.set(true);
    (component as any).populateForm(new CatalogItem({
      id: 'combo-historico',
      codigo: 'KIT01',
      descripcion: 'Combo histórico',
      tipo: 'SERVICIO',
      editorType: 'SERVICIO',
      tipoServicioId: 1,
      categoryId: 0,
      esComboBom: false,
      requiereInventario: false,
      recetaInsumos: [{ insumoId: 'ins-001', cantidad: 2, unidadMedidaConsumo: 'UNIDAD' }]
    }));

    const payload = (component as any).getItemPayload();
    expect(payload.tipo).toBe('SERVICIO');
    expect(payload.tipoServicioId).toBe(1);
    expect(payload.requiereInventario).toBeTrue();
  });

  it('mantiene el servicio general sin BOM fuera de consultas por defecto', () => {
    component.nombre.set('Servicio General');
    component.codigo.set('SRV-GEN-01');
    component.precioBaseUsd.set(20);

    const payload = (component as any).getItemPayload();
    expect(payload.tipo).toBe('SERVICIO');
    expect(payload.tipoServicioId).toBe(0);
    expect(payload.requiereInventario).toBeFalse();
  });
});
