import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { CajasComponent } from './cajas.component';
import { AuthService } from '../../../core/services/auth.service';
import { CajaService, MiTurnoCajaDto, TableroAdminCajaDto } from '../../../core/services/caja.service';

describe('CajasComponent', () => {
  let component: CajasComponent;
  let fixture: ComponentFixture<CajasComponent>;
  let mockCajaService: jasmine.SpyObj<CajaService>;

  const sampleTurn: MiTurnoCajaDto = {
    cajaId: 'caja-123',
    estado: 'ABIERTA',
    estadoId: 1,
    fechaApertura: '2026-12-29T12:00:00Z',
    fechaOperativa: '2026-12-29T00:00:00Z',
    montoInicialUsd: 50,
    montoInicialBs: 0,
    tasaReferenciaCierre: 50,
    puedeArquear: true,
    modoCiego: false,
    puedeVerEsperado: true,
    totalEsperadoBaseUsd: 120,
    efectivoEsperadoUsd: 50,
    efectivoEsperadoBs: 0,
    metodos: [
      {
        metodoPagoId: 'm-zelle',
        metodoPago: 'Zelle',
        nombre: 'ZELLE',
        monedaCodigo: 'USD',
        categoriaBolsillo: 'BANCO_DIVISA',
        esVuelto: false,
        tieneMovimientos: true,
        esperadoIngresoOriginal: 120,
        esperadoVueltosOriginal: 0,
        esperadoNetoOriginal: 120,
        esperadoNetoBaseUsd: 120
      },
      {
        metodoPagoId: 'm-cashea',
        metodoPago: 'Cashea',
        nombre: 'cashea',
        monedaCodigo: 'USD',
        categoriaBolsillo: 'BANCO_DIVISA',
        esVuelto: false,
        tieneMovimientos: false,
        esperadoIngresoOriginal: 0,
        esperadoVueltosOriginal: 0,
        esperadoNetoOriginal: 0,
        esperadoNetoBaseUsd: 0
      },
      {
        metodoPagoId: 'm-pm',
        metodoPago: 'Pago Movil',
        nombre: 'PAGO MÓVIL',
        monedaCodigo: 'VES',
        categoriaBolsillo: 'BANCO_VES',
        esVuelto: false,
        tieneMovimientos: false,
        esperadoIngresoOriginal: 0,
        esperadoVueltosOriginal: 0,
        esperadoNetoOriginal: 0,
        esperadoNetoBaseUsd: 0
      }
    ]
  };

  const sampleDashboard: TableroAdminCajaDto = {
    desde: '2026-12-29',
    hasta: '2026-12-29',
    efectivoFisicoUsd: 50,
    efectivoFisicoBs: 0,
    bancosUsd: 120,
    bancosBs: 0,
    bancosBsEquivalenteUsd: 0,
    totalNetoUsd: 120,
    facturadoCreditoCxCUsd: 0,
    pagosAnuladosCount: 0,
    recibosSinTurnoCount: 0,
    cierresPendientesConsolidarCount: 0,
    cierresConsolidadosCount: 1,
    turnos: []
  };

  beforeEach(async () => {
    mockCajaService = jasmine.createSpyObj<CajaService>(
      'CajaService',
      ['getMiTurno', 'getTableroAdmin', 'cerrarCaja', 'consolidarTodasLasCajas', 'exportCierreGuardia'],
      { isCajaAbierta: signal(true) }
    );
    mockCajaService.getMiTurno.and.returnValue(of(sampleTurn));
    mockCajaService.getTableroAdmin.and.returnValue(of(sampleDashboard));
    mockCajaService.cerrarCaja.and.returnValue(of({
      cajaId: 'caja-123',
      totalDeclaradoBaseUSD: 120,
      diferenciaBaseUSD: 0
    }));

    const mockAuthService = {
      isAdmin: signal(true),
      isSupervisor: signal(true)
    };

    await TestBed.configureTestingModule({
      imports: [CajasComponent],
      providers: [
        provideRouter([]),
        { provide: CajaService, useValue: mockCajaService },
        { provide: AuthService, useValue: mockAuthService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(CajasComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('muestra dinámicamente solo los métodos y bolsillos distintos de 0 por defecto y permite ver todos', () => {
    expect(component.mostrarTodosMetodos()).toBeFalse();
    expect(component.metodosActivosCount()).toBe(1);
    expect(component.metodosOcultosEnCeroCount()).toBe(2);
    expect(component.visiblePockets()).toEqual(['BANCO_DIVISA']);

    const rowsDefault = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rowsDefault.length).toBe(1);
    expect(fixture.nativeElement.textContent).toContain('ZELLE');
    expect(fixture.nativeElement.textContent).not.toContain('cashea');

    component.toggleMostrarTodosMetodos();
    fixture.detectChanges();

    expect(component.mostrarTodosMetodos()).toBeTrue();
    expect(component.visiblePockets()).toEqual(['BANCO_DIVISA', 'BANCO_VES']);
    const rowsAll = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rowsAll.length).toBe(3);
  });

  it('pre-carga el monto esperado en monto declarado en modo asistido y traslada al cerrar', () => {
    expect(component.getDeclaration('m-zelle').montoIngreso).toBe(120);
    expect(component.diferenciaVisible()).toBe(0);

    mockCajaService.getMiTurno.and.returnValue(of({
      ...sampleTurn,
      cajaId: null,
      estado: 'SIN_ABRIR',
      estadoId: null,
      metodos: []
    }));

    component.cerrarMiTurno();

    expect(mockCajaService.cerrarCaja).toHaveBeenCalledWith(jasmine.objectContaining({
      cajaId: 'caja-123',
      consolidarInmediatamente: true
    }));
    expect(component.ultimoTurnoCerradoId()).toBe('caja-123');
    expect(mockCajaService.getTableroAdmin).toHaveBeenCalledTimes(2);
  });
});
