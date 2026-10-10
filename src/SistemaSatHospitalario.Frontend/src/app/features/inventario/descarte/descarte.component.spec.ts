import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { DescarteComponent } from './descarte.component';
import { InventoryService } from '../../../core/services/inventory.service';
import { MultiSedeService } from '../../../core/services/multi-sede.service';
import { Insumo } from '../../../core/models/inventory.model';

describe('DescarteComponent - Módulo de Bajas e Inventario', () => {
  let component: DescarteComponent;
  let fixture: ComponentFixture<DescarteComponent>;

  let inventoryServiceSpy: jasmine.SpyObj<InventoryService>;
  let multiSedeServiceSpy: jasmine.SpyObj<MultiSedeService>;

  const mockInsumos: Insumo[] = [
    {
      id: 'ins-01',
      nombre: 'AMPOLLA ATROPINA 1MG',
      codigo: 'MED-ATR-01',
      stockActual: 10,
      stockMinimo: 2,
      permiteFraccionamiento: false,
      unidadMedidaBase: 'AMP'
    } as unknown as Insumo,
    {
      id: 'ins-02',
      nombre: 'SOLUCION FISIOLOGICA 0.9% 500ML',
      codigo: 'SOL-FIS-02',
      stockActual: 50,
      stockMinimo: 5,
      permiteFraccionamiento: true,
      unidadMedidaBase: 'ML'
    } as unknown as Insumo
  ];

  beforeEach(async () => {
    inventoryServiceSpy = jasmine.createSpyObj('InventoryService', [
      'getInsumos',
      'getMovements',
      'getMotivosDescarte',
      'registrarDescarte'
    ]);
    multiSedeServiceSpy = jasmine.createSpyObj('MultiSedeService', ['getSedes']);

    inventoryServiceSpy.getInsumos.and.returnValue(of(mockInsumos));
    inventoryServiceSpy.getMovements.and.returnValue(of([]));
    inventoryServiceSpy.getMotivosDescarte.and.returnValue(of([
      { id: 'mot-1', nombre: 'Vencimiento de Lote', codigo: 'VENC' },
      { id: 'mot-2', nombre: 'Frasco Roto / Deterioro', codigo: 'ROT' }
    ]));
    multiSedeServiceSpy.getSedes.and.returnValue(of([
      { id: '10000000-0000-0000-0000-000000000001', nombre: 'Almacén Principal' } as any
    ]));

    await TestBed.configureTestingModule({
      imports: [DescarteComponent],
      providers: [
        { provide: InventoryService, useValue: inventoryServiceSpy },
        { provide: MultiSedeService, useValue: multiSedeServiceSpy }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(DescarteComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar motivos y sedes', () => {
    expect(component).toBeTruthy();
    expect(component.insumos()).toHaveSize(2);
    expect(component.motivosDescarte()).toHaveSize(2);
    expect(component.motivoDescarteId()).toBe('mot-1');
  });

  it('debe filtrar insumos al cambiar el término de búsqueda', () => {
    component.onSearchChange('ATROPINA');
    expect(component.filteredInsumos()).toHaveSize(1);
    expect(component.filteredInsumos()[0].codigo).toBe('MED-ATR-01');

    component.onSearchChange('');
    expect(component.filteredInsumos()).toHaveSize(0);
  });

  it('debe seleccionar un insumo y fijarlo en selectedInsumo', () => {
    component.selectInsumo(mockInsumos[0]);
    expect(component.selectedInsumo()).toEqual(mockInsumos[0]);
    expect(component.cantidadDescarte()).toBe(1);
  });

  it('debe rechazar descarte con decimales si el insumo es de Dosis Entera y no permite fraccionamiento', () => {
    component.selectedInsumo.set(mockInsumos[0]); // Atropina permiteFraccionamiento = false
    component.cantidadDescarte.set(1.5);
    component.motivoDescarte.set('Frasco partido a la mitad');

    component.submitDescarte();

    expect(component.errorMessage()).toContain('es de Dosis Entera y no permite fraccionamiento');
    expect(inventoryServiceSpy.registrarDescarte).not.toHaveBeenCalled();
  });

  it('debe rechazar descarte si la cantidad supera el stock actual disponible', () => {
    component.selectedInsumo.set(mockInsumos[0]); // Stock actual = 10
    component.cantidadDescarte.set(15);
    component.motivoDescarte.set('Lote dañado completo');

    component.submitDescarte();

    expect(component.errorMessage()).toContain('El stock disponible (10) es menor a la cantidad a descartar (15)');
    expect(inventoryServiceSpy.registrarDescarte).not.toHaveBeenCalled();
  });

  it('debe registrar el descarte exitosamente con DTO normalizado y notificar éxito', () => {
    component.selectedInsumo.set(mockInsumos[1]); // Solución Fisiológica stock 50
    component.cantidadDescarte.set(2);
    component.motivoDescarteId.set('mot-2');
    component.motivoDescarte.set('Empaque roto en traslado');

    inventoryServiceSpy.registrarDescarte.and.returnValue(of({ success: true } as any));

    component.submitDescarte();

    expect(inventoryServiceSpy.registrarDescarte).toHaveBeenCalledWith({
      insumoId: 'ins-02',
      sedeId: '10000000-0000-0000-0000-000000000001',
      cantidad: 2,
      motivo: 'Frasco Roto / Deterioro'
    });
    expect(component.successMessage()).toContain('Descarte de 2 unidad(es) de \'SOLUCION FISIOLOGICA 0.9% 500ML\' registrado con éxito');
    expect(component.selectedInsumo()).toBeNull();
  });
});
