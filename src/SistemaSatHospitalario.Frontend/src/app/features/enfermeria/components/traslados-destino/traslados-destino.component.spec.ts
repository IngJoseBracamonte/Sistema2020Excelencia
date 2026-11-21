import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TrasladosDestinoComponent } from './traslados-destino.component';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { SedeDto } from '../../../../core/services/multi-sede.service';

describe('TrasladosDestinoComponent - Relación 1:N y Exclusión de Área Actual', () => {
  let component: TrasladosDestinoComponent;
  let fixture: ComponentFixture<TrasladosDestinoComponent>;
  let httpMock: HttpTestingController;

  const mockSedes: SedeDto[] = [
    {
      id: 'sede-principal-1',
      codigo: 'PRINCIPAL',
      nombre: 'Almacen Principal',
      esPrincipal: true,
      activo: true
    },
    {
      id: 'sede-emergencia-2',
      codigo: 'EMERGENCIA',
      nombre: 'Área de Emergencia',
      esPrincipal: false,
      activo: true
    },
    {
      id: 'sede-hosp-3',
      codigo: 'HOSPITALIZACION',
      nombre: 'Área de Hospitalización',
      esPrincipal: false,
      activo: true
    },
    {
      id: 'sede-uci-4',
      codigo: 'UCI',
      nombre: 'Unidad de Cuidados Intensivos',
      esPrincipal: false,
      activo: true
    },
    {
      id: 'sede-cirugia-5',
      codigo: 'CIRUGIA',
      nombre: 'Área de Cirugía y Quirófano',
      esPrincipal: false,
      activo: true
    }
  ];

  const mockCamasDisponibles = [
    {
      camaId: 'cama-emg-01',
      codigo: 'BOX-01',
      nombre: 'Box Emergencia 1',
      sedeId: 'sede-emergencia-2',
      sedeNombre: 'Área de Emergencia',
      estado: 'Disponible'
    },
    {
      camaId: 'cama-hosp-101',
      codigo: 'HAB-101',
      nombre: 'Habitación 101',
      sedeId: 'sede-hosp-3',
      sedeNombre: 'Área de Hospitalización',
      estado: 'Disponible'
    },
    {
      camaId: 'cama-hosp-102',
      codigo: 'HAB-102',
      nombre: 'Habitación 102',
      sedeId: 'sede-hosp-3',
      sedeNombre: 'Área de Hospitalización',
      estado: 'Disponible'
    },
    {
      camaId: 'cama-uci-01',
      codigo: 'UCI-01',
      nombre: 'Cama UCI 1',
      sedeId: 'sede-uci-4',
      sedeNombre: 'Unidad de Cuidados Intensivos',
      estado: 'Disponible'
    },
    {
      camaId: 'cama-qf-01',
      codigo: 'QUIROFANO-1',
      nombre: 'Quirófano 1 (Cirugía Mayor)',
      sedeId: 'sede-cirugia-5',
      sedeNombre: 'Área de Cirugía y Quirófano',
      estado: 'Disponible'
    }
  ];

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TrasladosDestinoComponent, HttpClientTestingModule]
    }).compileComponents();

    fixture = TestBed.createComponent(TrasladosDestinoComponent);
    component = fixture.componentInstance;
    httpMock = TestBed.inject(HttpTestingController);

    component.sedes = [...mockSedes];
    component.camasDisponibles = [...mockCamasDisponibles];
    component.modoTraslado.set('TRASLADO_AREA');
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('debe excluir el área actual del paciente y el almacén principal de areasDestinoDisponibles', () => {
    // Paciente actualmente en Emergencia
    component.selectedAccount = {
      cuentaId: 'cuenta-100',
      tipoIngreso: 'Emergencia',
      subAreaClinica: 'Área de Emergencia',
      areaClinicaId: 'cama-emg-01'
    };
    fixture.detectChanges();

    const destinos = component.areasDestinoDisponibles();

    // No debe contener Almacen Principal ni Emergencia
    expect(destinos.some(d => d.codigo === 'PRINCIPAL')).toBeFalse();
    expect(destinos.some(d => d.codigo === 'EMERGENCIA')).toBeFalse();

    // Debe contener Hospitalización, UCI y Cirugía
    expect(destinos.some(d => d.codigo === 'HOSPITALIZACION')).toBeTrue();
    expect(destinos.some(d => d.codigo === 'UCI')).toBeTrue();
    expect(destinos.some(d => d.codigo === 'CIRUGIA')).toBeTrue();
  });

  it('debe filtrar las camas disponibles en relación 1:N al seleccionar un área destino', () => {
    component.selectedAccount = {
      cuentaId: 'cuenta-100',
      tipoIngreso: 'Emergencia',
      subAreaClinica: 'Área de Emergencia',
      areaClinicaId: 'cama-emg-01'
    };
    fixture.detectChanges();

    // Antes de seleccionar área, no hay camas en filteredCamas para TRASLADO_AREA
    expect(component.filteredCamas()).toHaveSize(0);

    // Selecciona Hospitalización (sede-hosp-3)
    component.onAreaDestinoChange('sede-hosp-3');
    fixture.detectChanges();

    const camasHosp = component.filteredCamas();
    expect(camasHosp).toHaveSize(2);
    expect(camasHosp.every(c => c.sedeId === 'sede-hosp-3')).toBeTrue();
    expect(camasHosp.some(c => c.camaId === 'cama-hosp-101')).toBeTrue();
    expect(camasHosp.some(c => c.camaId === 'cama-hosp-102')).toBeTrue();

    // Cambia a UCI (sede-uci-4)
    component.onAreaDestinoChange('sede-uci-4');
    fixture.detectChanges();

    const camasUci = component.filteredCamas();
    expect(camasUci).toHaveSize(1);
    expect(camasUci[0].camaId).toBe('cama-uci-01');
  });

  it('debe filtrar y disponibilizar quirófanos al seleccionar Área de Cirugía, ocultar input editable de monto y delegar tarifa al backend', () => {
    component.selectedAccount = {
      cuentaId: 'cuenta-100',
      tipoIngreso: 'Emergencia',
      subAreaClinica: 'Área de Emergencia',
      areaClinicaId: 'cama-emg-01',
      total: 0,
      totalPagado: 0
    };
    fixture.detectChanges();

    // Verifica que no exista input editable de monto en enfermería
    const montoInput = fixture.nativeElement.querySelector('input[placeholder="450.00"]');
    expect(montoInput).toBeNull();
    const tarifaBanner = fixture.nativeElement.querySelector('[data-testid="tarifa-estancia-auto"]');
    expect(tarifaBanner).toBeTruthy();

    // Selecciona Cirugía (sede-cirugia-5)
    component.onAreaDestinoChange('sede-cirugia-5');
    fixture.detectChanges();

    const quirofanos = component.filteredCamas();
    expect(quirofanos).toHaveSize(1);
    expect(quirofanos[0].camaId).toBe('cama-qf-01');
    expect(quirofanos[0].codigo).toBe('QUIROFANO-1');

    component.solicitarTraslado();
    const req = httpMock.expectOne(`${component['environment'].apiUrl}/api/Enfermeria/TrasladoArea`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body.montoACobrarUsd).toBe(0);
    req.flush({ exitoso: true });
  });

  it('debe hacer fallback a areasClinicas activas cuando camasDisponibles no contiene quirófanos para el área de Cirugía', () => {
    component.selectedAccount = {
      cuentaId: 'cuenta-100',
      tipoIngreso: 'Emergencia',
      subAreaClinica: 'Área de Emergencia',
      areaClinicaId: 'cama-emg-01'
    };
    // Simular que camasDisponibles solo tiene camas de Emergencia y Hosp, sin quirófanos
    component.camasDisponibles = mockCamasDisponibles.filter(c => c.sedeId !== 'sede-cirugia-5');
    // Pero areasClinicas sí tiene quirófanos registrados en el catálogo
    component.areasClinicas = [
      {
        id: 'qx-area-fallback-1',
        codigo: 'QX-MAYOR',
        nombre: 'Quirófano Central 1',
        sedeId: 'sede-cirugia-5',
        sedeNombre: 'Área de Cirugía y Quirófano',
        activo: true
      } as any
    ];
    fixture.detectChanges();

    // Selecciona Cirugía (sede-cirugia-5)
    component.onAreaDestinoChange('sede-cirugia-5');
    fixture.detectChanges();

    const quirofanos = component.filteredCamas();
    expect(quirofanos).toHaveSize(1);
    expect(quirofanos[0].camaId || quirofanos[0].id).toBe('qx-area-fallback-1');
    expect(quirofanos[0].nombre).toBe('Quirófano Central 1');
  });

  it('debe cargar camas disponibles autónomamente en ngOnInit si camasDisponibles está vacío', () => {
    component.camasDisponibles = [];
    component.ngOnInit();

    const req = httpMock.expectOne(`${component['environment'].apiUrl}/api/AreaClinica/monitoreo`);
    expect(req.request.method).toBe('GET');
    req.flush([
      {
        camaId: 'cama-qf-auto-1',
        codigo: 'QX-AUTO',
        nombre: 'Quirófano Autónomo',
        sedeId: 'sede-cirugia-5',
        sedeNombre: 'Área de Cirugía y Quirófano',
        estado: 'Disponible'
      }
    ]);

    expect(component.camasDisponiblesList().length).toBeGreaterThan(0);
  });

  it('debe emitir error si se intenta trasladar sin seleccionar una cama destino', () => {
    spyOn(component.actionErrorMessage, 'emit');
    spyOn(component.errorOcurrido, 'emit');

    component.selectedAccount = {
      cuentaId: 'cuenta-100',
      tipoIngreso: 'Emergencia',
      subAreaClinica: 'Área de Emergencia',
      total: 0,
      totalPagado: 0
    };
    component.onAreaDestinoChange('sede-hosp-3');
    component.selectedCamaId.set(null); // No seleccionó cama

    component.solicitarTraslado();

    expect(component.actionErrorMessage.emit).toHaveBeenCalledWith(
      jasmine.stringMatching(/Debe seleccionar una cama disponible/i)
    );
  });
});
