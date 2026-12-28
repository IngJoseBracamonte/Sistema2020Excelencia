import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { CatalogEditorType, CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';

@Component({
  template: '',
  standalone: true
})
class TestCatalogEditComponent extends BaseCatalogEditComponent {
  public currentType: CatalogEditorType = CATALOG_EDITOR_TYPES.CIRUGIA;

  protected override get catalogType(): CatalogEditorType {
    return this.currentType;
  }

  public testExtractErrorMessage(err: unknown, fallback: string): string {
    return this.extractErrorMessage(err, fallback);
  }

  public testResetBaseForm(): void {
    this.resetBaseForm();
  }

  public testPopulateForm(item: any): void {
    this.populateForm(item);
  }

  public testGetItemPayload(): any {
    return this.getItemPayload();
  }
}

describe('BaseCatalogEditComponent (SonarCloud & TDD Clean Code)', () => {
  let fixture: ComponentFixture<TestCatalogEditComponent>;
  let component: TestCatalogEditComponent;
  let mockCatalogService: jasmine.SpyObj<CatalogService>;
  let mockInventoryService: jasmine.SpyObj<InventoryService>;
  let mockMedicoService: jasmine.SpyObj<MedicoService>;
  let mockBillingFacade: any;

  beforeEach(async () => {
    mockCatalogService = jasmine.createSpyObj('CatalogService', ['getItemById', 'getItems', 'createItem', 'updateItem']);
    mockCatalogService.getItems.and.returnValue(of([]));

    mockInventoryService = jasmine.createSpyObj('InventoryService', ['getRecetas', 'getInsumos', 'createOrUpdateRecipe']);
    mockInventoryService.getInsumos.and.returnValue(of([]));
    mockInventoryService.getRecetas.and.returnValue(of([]));

    mockMedicoService = jasmine.createSpyObj('MedicoService', ['getAll']);
    mockMedicoService.getAll.and.returnValue(of([]));

    mockBillingFacade = {};

    await TestBed.configureTestingModule({
      imports: [TestCatalogEditComponent],
      providers: [
        { provide: CatalogService, useValue: mockCatalogService },
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: MedicoService, useValue: mockMedicoService },
        { provide: BillingFacadeService, useValue: mockBillingFacade }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(TestCatalogEditComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  describe('generateCodeCandidate & autoGenerateCode', () => {
    it('debería generar prefijos correspondientes a cada tipo de catálogo usando CSPRNG', () => {
      const typePrefixExpectations: [CatalogEditorType, string][] = [
        [CATALOG_EDITOR_TYPES.CIRUGIA, 'CIR-'],
        [CATALOG_EDITOR_TYPES.CONSULTA, 'CONS-'],
        [CATALOG_EDITOR_TYPES.LABORATORIO, 'LAB-'],
        [CATALOG_EDITOR_TYPES.TOMOGRAFIA, 'TOMO-'],
        [CATALOG_EDITOR_TYPES.RX, 'RX-'],
        [CATALOG_EDITOR_TYPES.MEDICAMENTO, 'MED-'],
        [CATALOG_EDITOR_TYPES.PROCEDIMIENTO, 'PROC-'],
        [CATALOG_EDITOR_TYPES.HOSPITALARIO, 'HOSP-'],
        ['OTRO' as CatalogEditorType, 'SRV-']
      ];

      for (const [type, expectedPrefix] of typePrefixExpectations) {
        component.currentType = type;
        const candidate = component.generateCodeCandidate();
        expect(candidate.startsWith(expectedPrefix)).toBeTrue();
        const parts = candidate.split('-');
        expect(parts).toHaveSize(2);
        const suffixNum = Number.parseInt(parts[1], 10);
        expect(Number.isNaN(suffixNum)).toBeFalse();
        expect(suffixNum).toBeGreaterThanOrEqual(1000);
        expect(suffixNum).toBeLessThanOrEqual(9999);
      }
    });

    it('debería asignar el código candidato al invocar autoGenerateCode', () => {
      component.currentType = CATALOG_EDITOR_TYPES.CIRUGIA;
      component.autoGenerateCode();
      const code = component.codigo();
      expect(code.startsWith('CIR-')).toBeTrue();
      expect(code.length).toBeGreaterThan(4);
    });
  });

  describe('extractErrorMessage (Resiliencia en Errores de API)', () => {
    it('debería retornar el mensaje fallback cuando el error es nulo o indefinido', () => {
      expect(component.testExtractErrorMessage(null, 'Error genérico')).toBe('Error genérico');
      expect(component.testExtractErrorMessage(undefined, 'Error genérico')).toBe('Error genérico');
    });

    it('debería retornar la cadena directa si err o err.error es string', () => {
      expect(component.testExtractErrorMessage('Fallo de red', 'Fallback')).toBe('Fallo de red');
      expect(component.testExtractErrorMessage({ error: 'Recurso no encontrado' }, 'Fallback')).toBe('Recurso no encontrado');
    });

    it('debería extraer message, Message, detail o title del cuerpo del error', () => {
      expect(component.testExtractErrorMessage({ error: { message: 'El código ya existe' } }, 'Fallback')).toBe('El código ya existe');
      expect(component.testExtractErrorMessage({ error: { Message: 'Error en base de datos' } }, 'Fallback')).toBe('Error en base de datos');
      expect(component.testExtractErrorMessage({ error: { detail: 'Detalle de excepción' } }, 'Fallback')).toBe('Detalle de excepción');
      expect(component.testExtractErrorMessage({ error: { title: 'Petición incorrecta' } }, 'Fallback')).toBe('Petición incorrecta');
    });

    it('debería extraer el primer mensaje del diccionario de errores de validación', () => {
      const errorResponse = {
        error: {
          errors: {
            Codigo: ['El código es obligatorio', 'Debe tener longitud mínima']
          }
        }
      };
      expect(component.testExtractErrorMessage(errorResponse, 'Fallback')).toBe('El código es obligatorio');
    });

    it('debería extraer err.message si existe a nivel de raíz', () => {
      expect(component.testExtractErrorMessage({ message: 'Http failure response' }, 'Fallback')).toBe('Http failure response');
    });
  });

  describe('carga y persistencia BOM', () => {
    it('hidrata la BOM directamente desde el DTO y no descarga la tabla general de recetas', () => {
      const item = new CatalogItem({
        id: 'combo-1',
        codigo: 'KIT01',
        descripcion: 'Combo de prueba',
        RecetaInsumos: [{
          InsumoId: 'ins-1',
          InsumoCodigo: 'INS-1',
          InsumoNombre: 'Componente',
          Cantidad: 2,
          UnidadMedidaConsumo: 'UNIDAD'
        }]
      });

      component.testPopulateForm(item);

      expect(component.bomLines()).toEqual([{
        insumoId: 'ins-1',
        insumoCodigo: 'INS-1',
        insumoNombre: 'Componente',
        cantidad: 2,
        unidadMedida: 'UNIDAD'
      }]);
      expect(mockInventoryService.getRecetas).not.toHaveBeenCalled();
    });
  });

  describe('mostrarEnCompromiso Signal & Lifecycle', () => {
    it('debería inicializar y resetear mostrarEnCompromiso a false por defecto', () => {
      component.mostrarEnCompromiso.set(true);
      component.testResetBaseForm();
      expect(component.mostrarEnCompromiso()).toBeFalse();
    });

    it('debería cargar mostrarEnCompromiso desde el item en populateForm', () => {
      component.testPopulateForm({
        id: '123',
        descripcion: 'Consulta Médica',
        codigo: 'CONS-001',
        precioUsd: 50,
        mostrarEnCompromiso: true
      });
      expect(component.mostrarEnCompromiso()).toBeTrue();
    });

    it('debería incluir mostrarEnCompromiso en getItemPayload', () => {
      component.mostrarEnCompromiso.set(true);
      const payload = component.testGetItemPayload();
      expect(payload.mostrarEnCompromiso).toBeTrue();
    });
  });
});
