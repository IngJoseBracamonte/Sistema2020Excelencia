import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AuditingComponent } from './auditing.component';
import { ReceivablesService, PendingAR } from '../../../core/services/receivables.service';
import { ConveniosService } from '../../../core/services/convenios.service';
import { MedicoService } from '../../../core/services/medico.service';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { ActivatedRoute } from '@angular/router';
import { of } from 'rxjs';

describe('AuditingComponent - Payments and Columns Tests', () => {
  let component: AuditingComponent;
  let fixture: ComponentFixture<AuditingComponent>;

  let arServiceSpy: jasmine.SpyObj<ReceivablesService>;
  let conveniosServiceSpy: jasmine.SpyObj<ConveniosService>;
  let medicoServiceSpy: jasmine.SpyObj<MedicoService>;

  const mockPendingAR: PendingAR = {
    id: 'ar-1',
    cuentaId: 'cta-1',
    reciboId: 'rec-1',
    pacienteNombre: 'Paciente Auditoría',
    pacienteCedula: 'V-12345678',
    tipoIngreso: 'Hospitalización',
    seguroNombre: 'Seguros Caracas',
    montoTotal: 1000.00,
    saldoPendiente: 250.00,
    fechaEmision: '2026-10-22T10:00:00',
    estado: 'Parcial',
    isAudited: false,
    conceptos: [],
    pagos: []
  };

  beforeEach(async () => {
    arServiceSpy = jasmine.createSpyObj('ReceivablesService', ['getPending', 'audit']);
    conveniosServiceSpy = jasmine.createSpyObj('ConveniosService', ['getAll']);
    medicoServiceSpy = jasmine.createSpyObj('MedicoService', ['getAll']);

    arServiceSpy.getPending.and.returnValue(of([mockPendingAR]));
    conveniosServiceSpy.getAll.and.returnValue(of([]));
    medicoServiceSpy.getAll.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [AuditingComponent, HttpClientTestingModule],
      providers: [
        { provide: ReceivablesService, useValue: arServiceSpy },
        { provide: ConveniosService, useValue: conveniosServiceSpy },
        { provide: MedicoService, useValue: medicoServiceSpy },
        {
          provide: ActivatedRoute,
          useValue: { queryParams: of({}) }
        }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(AuditingComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crear el componente y cargar cuentas por cobrar', () => {
    expect(component).toBeTruthy();
    expect(arServiceSpy.getPending).toHaveBeenCalled();
  });

  it('debe calcular montoAbonado correctamente como montoTotal menos saldoPendiente (1000 - 250 = 750)', () => {
    expect(component.montoAbonado(mockPendingAR)).toBe(750.00);
  });

  it('debe retornar 0 de montoAbonado si la cuenta está completamente pendiente sin abonos', () => {
    const arPendiente: PendingAR = { ...mockPendingAR, montoTotal: 500.00, saldoPendiente: 500.00 };
    expect(component.montoAbonado(arPendiente)).toBe(0);
  });

  it('debe retornar 0 y no valores negativos si el saldo pendiente supera el total', () => {
    const arInconsistente: PendingAR = { ...mockPendingAR, montoTotal: 100.00, saldoPendiente: 150.00 };
    expect(component.montoAbonado(arInconsistente)).toBe(0);
  });
});
