import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ReposicionInventarioComponent } from './reposicion-inventario.component';
import { InventoryService } from '../../core/services/inventory.service';
import { MultiSedeService } from '../../core/services/multi-sede.service';
import { of } from 'rxjs';
import { Insumo, ItemTransferenciaReposicion } from '../../core/models/inventory.model';

describe('ReposicionInventarioComponent', () => {
  let component: ReposicionInventarioComponent;
  let fixture: ComponentFixture<ReposicionInventarioComponent>;
  let mockInventoryService: jasmine.SpyObj<InventoryService>;
  let mockMultiSedeService: jasmine.SpyObj<MultiSedeService>;

  const mockInsumos: Insumo[] = [
    { id: 'ins-1', codigo: 'INS01', nombre: 'Guantes Quirúrgicos 7.5', stockActual: 100, unidadMedidaBase: 'Unidad', costoUnitarioBaseUSD: 1.5 },
    { id: 'ins-2', codigo: 'INS02', nombre: 'Jeringa Descartable 10ml', stockActual: 50, unidadMedidaBase: 'Unidad', costoUnitarioBaseUSD: 0.5 }
  ];

  const mockSedes = [
    { id: 'sede-1', codigo: 'SED-01', nombre: 'Almacén Principal', esPrincipal: true, activo: true },
    { id: 'sede-2', codigo: 'SED-02', nombre: 'Emergencia Adultos', esPrincipal: false, activo: true }
  ];

  beforeEach(async () => {
    mockInventoryService = jasmine.createSpyObj('InventoryService', [
      'getInsumos',
      'getReposicionesHistorial',
      'procesarReposicion'
    ]);
    mockMultiSedeService = jasmine.createSpyObj('MultiSedeService', [
      'getSedes',
      'getAreasClinicas'
    ]);

    mockInventoryService.getInsumos.and.returnValue(of(mockInsumos));
    mockInventoryService.getReposicionesHistorial.and.returnValue(of([]));
    mockInventoryService.procesarReposicion.and.returnValue(of({ success: true }));
    mockMultiSedeService.getSedes.and.returnValue(of(mockSedes));
    mockMultiSedeService.getAreasClinicas.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [ReposicionInventarioComponent],
      providers: [
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: MultiSedeService, useValue: mockMultiSedeService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ReposicionInventarioComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar catálogos', () => {
    expect(component).toBeTruthy();
    expect(component.catalogoInsumos().length).toBe(2);
    expect(component.sedes().length).toBe(2);
  });

  it('debe permitir agregar un insumo con su observación individual a la lista de transferencia', () => {
    // Seleccionar insumo
    component.seleccionarInsumo(mockInsumos[0]);
    component.cantidadActual = 3;
    component.observacionActual = 'Caja abierta para reposición';

    component.agregarItem();

    expect(component.itemsTransferencia().length).toBe(1);
    expect(component.itemsTransferencia()[0].insumoId).toBe('ins-1');
    expect(component.itemsTransferencia()[0].cantidad).toBe(3);
    expect(component.itemsTransferencia()[0].observaciones).toBe('Caja abierta para reposición');

    // Inputs temporales deben limpiarse tras agregar
    expect(component.insumoSeleccionado()).toBeNull();
    expect(component.cantidadActual).toBe(1);
    expect(component.observacionActual).toBe('');
  });

  it('debe permitir eliminar un ítem de la lista de transferencia', () => {
    component.seleccionarInsumo(mockInsumos[0]);
    component.agregarItem();

    component.seleccionarInsumo(mockInsumos[1]);
    component.agregarItem();

    expect(component.itemsTransferencia().length).toBe(2);

    component.eliminarItem(0);

    expect(component.itemsTransferencia().length).toBe(1);
    expect(component.itemsTransferencia()[0].insumoId).toBe('ins-2');
  });

  it('debe permitir actualizar la observación individual de un ítem existente en la lista', () => {
    component.seleccionarInsumo(mockInsumos[0]);
    component.observacionActual = 'Nota original';
    component.agregarItem();

    component.actualizarObservacionItem(0, 'Nota corregida por el supervisor');

    expect(component.itemsTransferencia()[0].observaciones).toBe('Nota corregida por el supervisor');
  });

  it('debe procesar la reposición enviando el array de N ítems con sus observaciones individuales', () => {
    // Configurar sedes
    component.sedeOrigenId = 'sede-1';
    component.sedeDestinoId = 'sede-2';
    component.motivoOperacion = 'Devolución por Talla / Calibre Incorrecto';

    // Agregar 2 ítems
    component.seleccionarInsumo(mockInsumos[0]);
    component.cantidadActual = 2;
    component.observacionActual = 'Talla 7.5 devuelta';
    component.agregarItem();

    component.seleccionarInsumo(mockInsumos[1]);
    component.cantidadActual = 10;
    component.observacionActual = 'Excedente de quirófano';
    component.agregarItem();

    component.ejecutarReposicion();

    expect(mockInventoryService.procesarReposicion).toHaveBeenCalledWith(jasmine.objectContaining({
      sedeOrigenId: 'sede-1',
      sedeDestinoId: 'sede-2',
      motivo: 'Devolución por Talla / Calibre Incorrecto',
      items: jasmine.arrayContaining([
        jasmine.objectContaining({ insumoId: 'ins-1', cantidad: 2, observaciones: 'Talla 7.5 devuelta' }),
        jasmine.objectContaining({ insumoId: 'ins-2', cantidad: 10, observaciones: 'Excedente de quirófano' })
      ])
    }));

    // La lista de ítems debe quedar limpia tras el éxito
    expect(component.itemsTransferencia().length).toBe(0);
  });

  it('debe rechazar la ejecución si la lista de ítems está vacía', () => {
    component.itemsTransferencia.set([]);
    component.ejecutarReposicion();

    expect(mockInventoryService.procesarReposicion).not.toHaveBeenCalled();
    expect(component.esErrorFeedback()).toBeTrue();
    expect(component.mensajeFeedback()).toContain('Debe agregar al menos un insumo');
  });

  it('debe rechazar la ejecución si sede origen y destino son iguales', () => {
    component.sedeOrigenId = 'sede-1';
    component.sedeDestinoId = 'sede-1';

    component.seleccionarInsumo(mockInsumos[0]);
    component.agregarItem();

    component.ejecutarReposicion();

    expect(mockInventoryService.procesarReposicion).not.toHaveBeenCalled();
    expect(component.esErrorFeedback()).toBeTrue();
    expect(component.mensajeFeedback()).toContain('distintas');
  });
});
