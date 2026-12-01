import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { RouterTestingModule } from '@angular/router/testing';
import { signal } from '@angular/core';
import { of } from 'rxjs';

import { RxOrdersComponent } from './rx-orders.component';
import { AuthService } from '../../core/services/auth.service';
import { SignalrService } from '../../core/services/signalr.service';
import { PatientService } from '../../core/services/patient.service';
import { environment } from '../../../environments/environment';

describe('RxOrdersComponent - Gestión de Órdenes de Imagenología', () => {
  let component: RxOrdersComponent;
  let fixture: ComponentFixture<RxOrdersComponent>;
  let httpMock: HttpTestingController;

  let authServiceSpy: jasmine.SpyObj<AuthService>;
  let signalRServiceMock: any;
  let patientServiceSpy: jasmine.SpyObj<PatientService>;

  const mockOrders = [
    {
      orderId: 101,
      id: 101,
      status: 'Pendiente',
      patientName: 'CARLOS LOPEZ',
      patientCedula: 'V-11223344',
      servicioNombre: 'Rx Torax AP',
      tipoServicio: 'RX',
      fechaCreacion: '2026-10-08T08:00:00Z',
      informe: ''
    },
    {
      orderId: 102,
      id: 102,
      status: 'Procesada',
      patientName: 'ANA TORRES',
      patientCedula: 'V-22334455',
      servicioNombre: 'Tomografía Cerebral',
      tipoServicio: 'TOMO',
      fechaCreacion: '2026-10-08T09:00:00Z',
      informe: 'Estudio sin hallazgos patológicos.'
    }
  ];

  beforeEach(async () => {
    authServiceSpy = jasmine.createSpyObj('AuthService', ['getToken', 'logout'], {
      currentUser: signal({ id: 'user-rx-1', username: 'tecnico_rx', role: 'Radiologia' })
    });
    authServiceSpy.getToken.and.returnValue('fake-jwt-token');

    signalRServiceMock = {
      incomingTickets: signal<any[]>([]),
      startConnection: jasmine.createSpy('startConnection'),
      stopConnection: jasmine.createSpy('stopConnection')
    };

    patientServiceSpy = jasmine.createSpyObj('PatientService', ['searchPatients']);
    patientServiceSpy.searchPatients.and.returnValue(of([
      { id: 'pac-99', nombre: 'PEDRO', apellidos: 'GARCIA', cedula: 'V-55667788' }
    ]));

    await TestBed.configureTestingModule({
      imports: [RxOrdersComponent, HttpClientTestingModule, RouterTestingModule],
      providers: [
        { provide: AuthService, useValue: authServiceSpy },
        { provide: SignalrService, useValue: signalRServiceMock },
        { provide: PatientService, useValue: patientServiceSpy }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(RxOrdersComponent);
    component = fixture.componentInstance;
    httpMock = TestBed.inject(HttpTestingController);
  });

  const flushInitialRequests = (ordersPayload: any[] = mockOrders) => {
    const req = httpMock.expectOne(r => r.url.includes('/api/Imaging/history'));
    expect(req.request.method).toBe('GET');
    req.flush(ordersPayload);

    const medicosReqs = httpMock.match(r => r.url.includes('/api/Medicos'));
    medicosReqs.forEach(mReq => mReq.flush([
      { id: 'med-img-1', nombre: 'DR. RADIOLOGO', especialidad: 'RADIOLOGIA', activo: true }
    ]));
  };

  afterEach(() => {
    httpMock.verify();
  });

  it('debe crearse e inicializar el listado consultando la API de Imaging/history', () => {
    fixture.detectChanges(); // Ejecuta ngOnInit
    flushInitialRequests(mockOrders);

    expect(component).toBeTruthy();
    expect(component.incomingTickets()).toHaveSize(1); // Filtro inicial 'Pendiente'
    expect(component.incomingTickets()[0].patientName).toBe('CARLOS LOPEZ');
  });

  it('debe mostrar CON INFORME para una orden con requiereInforme=true y SIN INFORME para requiereInforme=false', () => {
    const mixedRxOrders = [
      {
        id: 201,
        estado: 'Pendiente',
        pacienteNombre: 'PACIENTE CON INFORME',
        pacienteCedula: 'V-10000001',
        estudio: 'RX TORAX PA',
        tipoServicio: 'RX',
        fechaCreacion: '2026-12-01T14:00:00Z',
        requiereInforme: true,
        medicoInterpreteId: 'med-img-1',
        informe: null
      },
      {
        id: 202,
        estado: 'Pendiente',
        pacienteNombre: 'PACIENTE SIN INFORME',
        pacienteCedula: 'V-10000002',
        estudio: 'RX MANO AP',
        tipoServicio: 'RX',
        fechaCreacion: '2026-12-01T14:01:00Z',
        requiereInforme: false,
        informe: null
      }
    ];

    fixture.detectChanges();
    flushInitialRequests(mixedRxOrders);
    fixture.detectChanges();

    const tickets = component.incomingTickets();
    expect(tickets).toHaveSize(2);
    expect(tickets[0].requiereInforme).toBeTrue();
    expect(tickets[1].requiereInforme).toBeFalse();

    const htmlText = (fixture.nativeElement as HTMLElement).textContent || '';
    expect(htmlText).toContain('CON INFORME');
    expect(htmlText).toContain('SIN INFORME');

    // Al hacer clic en PROCESAR sobre la orden con informe debe abrir el modal de asignación de imagenólogo
    component.onProcesarClick(tickets[0]);
    expect(component.showProcessModal()).toBeTrue();
    expect(component.selectedMedicoIdForProcess()).toBe('med-img-1');
  });

  it('debe expandir y contraer una fila de orden de estudio', () => {
    fixture.detectChanges();
    flushInitialRequests(mockOrders);

    expect(component.isExpanded(101)).toBeFalse();

    component.toggleRow(101);
    expect(component.isExpanded(101)).toBeTrue();

    component.toggleRow(101);
    expect(component.isExpanded(101)).toBeFalse();
  });

  it('debe filtrar órdenes por término de búsqueda (nombre o cédula)', () => {
    fixture.detectChanges();
    flushInitialRequests(mockOrders);

    component.filterAudit.set('Pendiente');
    component.searchTerm.set('CARLOS');
    expect(component.incomingTickets()).toHaveSize(1);
    expect(component.incomingTickets()[0].patientName).toBe('CARLOS LOPEZ');

    component.searchTerm.set('11223344');
    expect(component.incomingTickets()).toHaveSize(1);
    expect(component.incomingTickets()[0].patientName).toBe('CARLOS LOPEZ');
  });

  it('debe procesar una orden directamente sin imagenólogo cuando no hay informe previo', () => {
    fixture.detectChanges();
    flushInitialRequests(mockOrders);

    component.procesarOrdenDirectamente(101);

    const completeReq = httpMock.expectOne(`${environment.apiUrl}/api/Imaging/101/complete`);
    expect(completeReq.request.method).toBe('POST');
    completeReq.flush({ success: true });

    // Se realiza el refresh de tickets
    const refreshReq = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    refreshReq.flush([]);

    expect(component.actionMessage()).toContain('Estudio procesado correctamente');
  });

  it('debe rechazar emitir orden directa si no hay paciente seleccionado ni estudios agregados', () => {
    spyOn(window, 'alert');
    fixture.detectChanges();
    flushInitialRequests([]);

    component.selectedPatient.set(null);
    component.studiesList.set([]);

    component.submitDirectOrder();

    expect(window.alert).toHaveBeenCalledWith('Debe seleccionar un paciente y agregar al menos un estudio.');
    expect(component.isSavingDirect()).toBeFalse();
  });

  it('debe emitir una orden directa con payload válido y notificar éxito', () => {
    fixture.detectChanges();
    flushInitialRequests([]);

    component.selectedPatient.set({ id: 'pac-99', nombre: 'PEDRO', apellidos: 'GARCIA' });
    component.studiesList.set(['RX COLUMNA CERVICAL']);

    component.submitDirectOrder();

    const postReq = httpMock.expectOne(`${environment.apiUrl}/api/Imaging/direct`);
    expect(postReq.request.method).toBe('POST');
    expect(postReq.request.body).toEqual({
      pacienteId: 'pac-99',
      pacienteNombre: 'PEDRO GARCIA',
      estudios: ['RX COLUMNA CERVICAL'],
      tipoServicio: 'RX'
    });
    postReq.flush({ success: true });

    // Refresh tickets
    const refreshReq = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    refreshReq.flush([]);

    expect(component.actionMessage()).toContain('Ordenes directas creadas con éxito');
    expect(component.showDirectModal()).toBeFalse();
  });
});
