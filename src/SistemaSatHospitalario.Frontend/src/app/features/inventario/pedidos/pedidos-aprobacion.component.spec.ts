import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PedidosAprobacionComponent } from './pedidos-aprobacion.component';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { MultiSedeService, PedidoInterSede, Sede } from '../../../core/services/multi-sede.service';
import { InventoryService } from '../../../core/services/inventory.service';
import { Insumo } from '../../../core/models/inventory.model';
import { of, throwError } from 'rxjs';

describe('PedidosAprobacionComponent', () => {
  let component: PedidosAprobacionComponent;
  let fixture: ComponentFixture<PedidosAprobacionComponent>;
  let multiSedeServiceMock: jasmine.SpyObj<MultiSedeService>;
  let inventoryServiceMock: jasmine.SpyObj<InventoryService>;

  const mockSedes: Sede[] = [
    { id: 's-central', codigo: 'SEC', nombre: 'Almacén Central', esPrincipal: true, activo: true },
    { id: 's1', codigo: 'EME', nombre: 'Emergencia', esPrincipal: false, activo: true },
    { id: 's2', codigo: 'UCI', nombre: 'UCI Adultos', esPrincipal: false, activo: true }
  ];

  const mockInsumos: Insumo[] = [
    {
      id: 'ins-1',
      codigo: 'INS01',
      nombre: 'Omeprazol 40mg',
      stockActual: 20,
      costoUnitarioBaseUSD: 2.5
    } as unknown as Insumo
  ];

  const mockPedidosPendientes: PedidoInterSede[] = [
    {
      id: 'p1',
      correlativo: 'PED-2026-0001',
      sedeSolicitanteId: 's1',
      sedeSolicitanteNombre: 'Emergencia',
      sedeProveedoraId: 's-central',
      sedeProveedoraNombre: 'Almacén Central',
      estado: 'Solicitado',
      fechaCreacion: new Date('2026-03-01T10:00:00').toISOString(),
      usuarioCreador: 'enfermera1',
      observaciones: 'Requisición de urgencia',
      detalles: [
        {
          id: 'd1',
          insumoId: 'ins-1',
          insumoNombre: 'Omeprazol 40mg',
          insumoCodigo: 'INS01',
          cantidadSolicitada: 5,
          cantidadDespachada: 0,
          cantidadRecibida: 0
        }
      ]
    }
  ];

  const mockPedidosHistorial: PedidoInterSede[] = [
    {
      id: 'p2',
      correlativo: 'PED-2026-0000',
      sedeSolicitanteId: 's2',
      sedeSolicitanteNombre: 'UCI Adultos',
      sedeProveedoraId: 's-central',
      sedeProveedoraNombre: 'Almacén Central',
      estado: 'Despachado',
      fechaCreacion: new Date('2026-02-28T09:00:00').toISOString(),
      usuarioCreador: 'jefe_uci',
      observaciones: 'Dotación semanal',
      detalles: [
        {
          id: 'd2',
          insumoId: 'ins-1',
          insumoNombre: 'Omeprazol 40mg',
          insumoCodigo: 'INS01',
          cantidadSolicitada: 10,
          cantidadDespachada: 10,
          cantidadRecibida: 0
        }
      ]
    }
  ];

  beforeEach(async () => {
    multiSedeServiceMock = jasmine.createSpyObj<MultiSedeService>('MultiSedeService', [
      'getSedes',
      'getPedidosPendientes',
      'getPedidosHistorial',
      'despacharPedido',
      'rechazarPedido',
      'recibirPedido'
    ]);

    inventoryServiceMock = jasmine.createSpyObj<InventoryService>('InventoryService', [
      'getInsumos'
    ]);

    multiSedeServiceMock.getSedes.and.returnValue(of(mockSedes));
    multiSedeServiceMock.getPedidosPendientes.and.returnValue(of(mockPedidosPendientes));
    multiSedeServiceMock.getPedidosHistorial.and.returnValue(of(mockPedidosHistorial));
    multiSedeServiceMock.despacharPedido.and.returnValue(of({ success: true }));
    multiSedeServiceMock.rechazarPedido.and.returnValue(of({ success: true }));
    multiSedeServiceMock.recibirPedido.and.returnValue(of({ success: true }));

    inventoryServiceMock.getInsumos.and.returnValue(of(mockInsumos));

    await TestBed.configureTestingModule({
      imports: [PedidosAprobacionComponent, HttpClientTestingModule],
      providers: [
        { provide: MultiSedeService, useValue: multiSedeServiceMock },
        { provide: InventoryService, useValue: inventoryServiceMock }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(PedidosAprobacionComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse e inicializar datos maestros reactivos', () => {
    expect(component).toBeTruthy();
    expect(multiSedeServiceMock.getPedidosPendientes).toHaveBeenCalled();
    expect(multiSedeServiceMock.getPedidosHistorial).toHaveBeenCalled();
    expect(multiSedeServiceMock.getSedes).toHaveBeenCalled();
    expect(inventoryServiceMock.getInsumos).toHaveBeenCalledWith(true);

    // Solo sedes secundarias activas deben asignarse al dropdown de áreas
    expect(component.sedes()).toHaveSize(2);
    expect(component.pedidos()).toHaveSize(1);
    expect(component.historialPedidos()).toHaveSize(1);
  });

  it('debe alternar entre pestañas de pendientes e historial', () => {
    expect(component.activeTab()).toBe('pendientes');

    component.activeTab.set('historial');
    fixture.detectChanges();
    expect(component.activeTab()).toBe('historial');

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('PED-2026-0000');
    expect(compiled.textContent).toContain('UCI Adultos');
  });

  it('debe filtrar pedidos reactivamente por búsqueda de texto y permitir reiniciar filtros', () => {
    component.searchQuery.set('Omeprazol');
    expect(component.filteredPedidos()).toHaveSize(1);

    component.searchQuery.set('InexistenteXYZ');
    expect(component.filteredPedidos()).toHaveSize(0);

    component.resetFilters();
    expect(component.searchQuery()).toBe('');
    expect(component.filteredPedidos()).toHaveSize(1);
  });

  it('debe filtrar pedidos por selección múltiple de áreas clínicas', () => {
    component.toggleAreaSelection('s1');
    expect(component.isAreaSelected('s1')).toBeTrue();
    expect(component.filteredPedidos()).toHaveSize(1);

    // Filtra por s2 (UCI) donde no hay pedidos pendientes
    component.clearAreaSelection();
    component.toggleAreaSelection('s2');
    expect(component.filteredPedidos()).toHaveSize(0);

    // Seleccionar todas restaura el listado
    component.selectAllAreas();
    expect(component.filteredPedidos()).toHaveSize(1);
    expect(component.getSelectedAreasLabel()).toContain('Áreas Seleccionadas');
  });

  it('debe consultar correctamente el stock disponible del insumo en almacén central', () => {
    const stock = component.getStockDisponible('ins-1');
    expect(stock).toBe(20);

    const stockDesconocido = component.getStockDisponible('ins-inexistente');
    expect(stockDesconocido).toBe(0);
  });

  describe('Caso de Uso: Aprobación y Despacho', () => {
    it('debe despachar el pedido al 100% exitosamente cuando las cantidades no se reducen', () => {
      const pedido = mockPedidosPendientes[0];

      component.despachar(pedido);

      expect(multiSedeServiceMock.despacharPedido).toHaveBeenCalledWith(
        'p1',
        {},
        {}
      );
      expect(component.successMessage()).toContain('aprobado y despachado con éxito');
      expect(component.isSubmitting()).toBeFalse();
    });

    it('debe bloquear el despacho y exigir observación obligatoria si se reduce la cantidad a enviar', () => {
      const pedido = mockPedidosPendientes[0];

      // Reducir cantidad de 5 a 2 sin observación
      component.setCantidadAEnviar('p1', 'd1', 2);
      expect(component.isObservacionRequired('p1', 'd1', 5)).toBeTrue();

      component.despachar(pedido);

      expect(multiSedeServiceMock.despacharPedido).not.toHaveBeenCalled();
      expect(component.errorMessage()).toContain("Debe justificar en la observación el ajuste de cantidad enviada para 'Omeprazol 40mg'.");
    });

    it('debe despachar el pedido con cantidades ajustadas si se proporciona la observación obligatoria', () => {
      const pedido = mockPedidosPendientes[0];

      // Reducir cantidad y registrar justificación requerida
      component.setCantidadAEnviar('p1', 'd1', 3);
      component.setObservacionItem('p1', 'd1', 'Ajustado por reserva para Pabellón Quirúrgico');

      component.despachar(pedido);

      expect(multiSedeServiceMock.despacharPedido).toHaveBeenCalledWith(
        'p1',
        { d1: 3 },
        { d1: 'Ajustado por reserva para Pabellón Quirúrgico' }
      );
      expect(component.successMessage()).toContain('aprobado y despachado con éxito');
    });

    it('debe manejar errores del backend al despachar y mostrar mensaje descriptivo', () => {
      multiSedeServiceMock.despacharPedido.and.returnValue(
        throwError(() => ({ error: { message: 'Stock insuficiente para despacho' } }))
      );
      const pedido = mockPedidosPendientes[0];

      component.despachar(pedido);

      expect(component.errorMessage()).toBe('Stock insuficiente para despacho');
      expect(component.isSubmitting()).toBeFalse();
    });
  });

  describe('Caso de Uso: Rechazo de Requisición con Auditoría', () => {
    it('debe abrir y cerrar el modal de rechazo limpiando el estado', () => {
      const pedido = mockPedidosPendientes[0];

      component.openRechazoModal(pedido);

      expect(component.showRechazoModal()).toBeTrue();
      expect(component.selectedPedidoRechazar()?.id).toBe('p1');
      expect(component.motivoRechazo()).toBe('');

      component.showRechazoModal.set(false);
      expect(component.showRechazoModal()).toBeFalse();
    });

    it('debe exigir motivo de rechazo y bloquear confirmación si está vacío', () => {
      const pedido = mockPedidosPendientes[0];
      component.openRechazoModal(pedido);
      component.motivoRechazo.set('   ');

      component.confirmarRechazo();

      expect(multiSedeServiceMock.rechazarPedido).not.toHaveBeenCalled();
      expect(component.errorMessage()).toContain('El motivo de rechazo es obligatorio para la auditoría.');
    });

    it('debe ejecutar rechazo del pedido cuando se proporciona el motivo de auditoría', () => {
      const pedido = mockPedidosPendientes[0];
      component.openRechazoModal(pedido);
      component.motivoRechazo.set('Solicitud duplicada por la guardia anterior');

      component.confirmarRechazo();

      expect(multiSedeServiceMock.rechazarPedido).toHaveBeenCalledWith(
        'p1',
        'Solicitud duplicada por la guardia anterior'
      );
      expect(component.successMessage()).toContain('PED-2026-0001 rechazado');
      expect(component.showRechazoModal()).toBeFalse();
      expect(component.selectedPedidoRechazar()).toBeNull();
    });
  });

  describe('Caso de Uso: Confirmación de Recepción en Sub-Sede', () => {
    it('debe confirmar recepción del pedido despachado y sumar stock a la subsede', () => {
      const pedidoHistorial = mockPedidosHistorial[0];

      component.confirmarRecepcion(pedidoHistorial);

      expect(multiSedeServiceMock.recibirPedido).toHaveBeenCalledWith('p2', {});
      expect(component.successMessage()).toContain('Recepción confirmada para pedido PED-2026-0000');
      expect(component.isSubmitting()).toBeFalse();
    });

    it('debe manejar error al confirmar recepción si la API falla', () => {
      multiSedeServiceMock.recibirPedido.and.returnValue(
        throwError(() => ({ error: { message: 'El pedido no se encuentra en estado Despachado' } }))
      );
      const pedidoHistorial = mockPedidosHistorial[0];

      component.confirmarRecepcion(pedidoHistorial);

      expect(component.errorMessage()).toBe('El pedido no se encuentra en estado Despachado');
      expect(component.isSubmitting()).toBeFalse();
    });
  });
});
