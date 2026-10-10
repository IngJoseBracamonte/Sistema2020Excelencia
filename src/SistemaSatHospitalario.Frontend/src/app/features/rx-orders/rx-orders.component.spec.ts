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
    authServiceSpy = jasmine.createSpyObj('AuthService', [], {
      currentUser: signal({ id: 'user-rx-1', username: 'tecnico_rx', role: 'Radiologia' })
    });

    signalRServiceMock = {
      incomingTickets: signal<any[]>([])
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

  afterEach(() => {
    httpMock.verify();
  });

  it('debe crearse e inicializar el listado consultando la API de Imaging/history', () => {
    fixture.detectChanges(); // Ejecuta ngOnInit

    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    expect(req.request.method).toBe('GET');
    req.flush(mockOrders);

    expect(component).toBeTruthy();
    expect(component.incomingTickets()).toHaveSize(1); // Filtro inicial 'Pendiente'
    expect(component.incomingTickets()[0].patientName).toBe('CARLOS LOPEZ');
  });

  it('debe expandir y contraer una fila de orden de estudio', () => {
    fixture.detectChanges();
    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    req.flush(mockOrders);

    expect(component.isExpanded(101)).toBeFalse();

    component.toggleRow(101);
    expect(component.isExpanded(101)).toBeTrue();

    component.toggleRow(101);
    expect(component.isExpanded(101)).toBeFalse();
  });

  it('debe filtrar órdenes por término de búsqueda (nombre o cédula)', () => {
    fixture.detectChanges();
    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    req.flush(mockOrders);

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
    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    req.flush(mockOrders);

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
    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    req.flush([]);

    component.selectedPatient.set(null);
    component.studiesList.set([]);

    component.submitDirectOrder();

    expect(window.alert).toHaveBeenCalledWith('Debe seleccionar un paciente y agregar al menos un estudio.');
    expect(component.isSavingDirect()).toBeFalse();
  });

  it('debe emitir una orden directa con payload válido y notificar éxito', () => {
    fixture.detectChanges();
    const req = httpMock.expectOne(req => req.url.includes('/api/Imaging/history'));
    req.flush([]);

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
