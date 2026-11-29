import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { GestionAnulacionPagosComponent } from './gestion-anulacion-pagos.component';
import { AnulacionPagosService, PagoPacienteAuditoria } from '../../../../../core/services/anulacion-pagos.service';
import { CuentasPorPagarService } from '../../../../../core/services/cuentas-por-pagar.service';

describe('GestionAnulacionPagosComponent', () => {
  let component: GestionAnulacionPagosComponent;
  let fixture: ComponentFixture<GestionAnulacionPagosComponent>;
  let anulacionServiceSpy: jasmine.SpyObj<AnulacionPagosService>;
  let cuentasServiceSpy: jasmine.SpyObj<CuentasPorPagarService>;

  const samplePagoPaciente: PagoPacienteAuditoria = {
    id: 'dp-001',
    reciboFacturaId: 'rec-001',
    cuentaServicioId: 'cta-001',
    pacienteId: 'pac-001',
    pacienteNombre: 'ANA PEREZ',
    pacienteCedula: 'V-12345678',
    numeroRecibo: 'REC-20261128-01',
    numeroComprobante: '281126-01',
    metodoPagoNombre: 'Zelle',
    grupoMoneda: 1,
    referenciaBancaria: 'ZELLE-999',
    montoAbonadoMoneda: 120,
    equivalenteAbonadoBase: 120,
    tasaCambioAplicada: 1,
    fechaPago: '2026-11-28T14:00:00Z',
    esFacturaEmitida: false,
    cajaCerrada: true,
    anulado: false,
    esPosibleDuplicado: true
  };

  beforeEach(async () => {
    anulacionServiceSpy = jasmine.createSpyObj<AnulacionPagosService>('AnulacionPagosService', [
      'getPagosPacientes',
      'getLogsAnulaciones',
      'anularPagoPaciente',
      'restaurarPagoPaciente',
      'getPagosProveedores',
      'anularPagoProveedor',
      'restaurarPagoProveedor'
    ]);

    cuentasServiceSpy = jasmine.createSpyObj<CuentasPorPagarService>('CuentasPorPagarService', [
      'getOrdenesAnuladas',
      'restaurarOrden'
    ]);

    anulacionServiceSpy.getPagosPacientes.and.returnValue(of([samplePagoPaciente]));
    anulacionServiceSpy.getLogsAnulaciones.and.returnValue(
      of([
        {
          id: 'log-01',
          fechaEvento: '2026-11-29T15:00:00Z',
          tipoAccion: 'ANULACION_PAGO_PACIENTE',
          categoria: 'Cobro Paciente Anulado',
          esRestauracion: false,
          esPostCierreCaja: true,
          usuarioNombre: 'admin',
          estadoPrevio: 'Recibo: REC-20261128-01',
          detalle: 'Pago anulado [CAJA CERRADA - AJUSTE POST-CIERRE]. Motivo: Doble carga.'
        }
      ])
    );
    anulacionServiceSpy.getPagosProveedores.and.returnValue(of([]));
    cuentasServiceSpy.getOrdenesAnuladas.and.returnValue(of([]));

    await TestBed.configureTestingModule({
      imports: [GestionAnulacionPagosComponent],
      providers: [
        { provide: AnulacionPagosService, useValue: anulacionServiceSpy },
        { provide: CuentasPorPagarService, useValue: cuentasServiceSpy }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(GestionAnulacionPagosComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe cargar pagos de pacientes al iniciar y exponer el conteo de posibles duplicados', () => {
    expect(component.pagosPacientes()).toHaveSize(1);
    expect(component.conteoDuplicadosPacientes()).toBe(1);
  });

  it('debe exigir motivo no vacío dentro del modal antes de invocar la anulación', () => {
    component.abrirModalAnularPaciente(samplePagoPaciente);
    expect(component.modalContext()).not.toBeNull();

    component.confirmarAnulacionModal('   ');
    expect(component.modalErrorMessage()).toContain('motivo');
    expect(anulacionServiceSpy.anularPagoPaciente).not.toHaveBeenCalled();
  });

  it('debe anular el pago de paciente en caja cerrada y cerrar el modal mostrando feedback post-cierre', () => {
    anulacionServiceSpy.anularPagoPaciente.and.returnValue(
      of({
        detallePagoId: 'dp-001',
        cuentaServicioId: 'cta-001',
        nuevoTotalPagadoUSD: 120,
        nuevoSaldoPendienteUSD: 0,
        estadoCuentaPorCobrar: 'Cobrada',
        cajaEstabaCerrada: true
      })
    );

    component.abrirModalAnularPaciente(samplePagoPaciente);
    component.confirmarAnulacionModal('Doble registro accidental');

    expect(anulacionServiceSpy.anularPagoPaciente).toHaveBeenCalledWith('dp-001', 'Doble registro accidental');
    expect(component.modalContext()).toBeNull();
    expect(component.bannerMessage()?.type).toBe('success');
    expect(component.bannerMessage()?.text).toContain('caja cerrada');
  });

  it('debe cargar la bitácora de logs de anulación al seleccionar la pestaña logs-anulaciones', () => {
    component.cambiarSubTab('logs-anulaciones');
    expect(anulacionServiceSpy.getLogsAnulaciones).toHaveBeenCalled();
    expect(component.logsAnulaciones()).toHaveSize(1);
    expect(component.logsAnulaciones()[0].esPostCierreCaja).toBeTrue();
  });

  it('debe mantener el error visible dentro del modal cuando el backend retorna HTTP 400', () => {
    anulacionServiceSpy.anularPagoPaciente.and.returnValue(
      throwError(() => ({ error: { message: 'No se puede borrar un pago con factura fiscal emitida.' } }))
    );

    component.abrirModalAnularPaciente(samplePagoPaciente);
    component.confirmarAnulacionModal('Intento inválido');

    expect(component.modalContext()).not.toBeNull();
    expect(component.modalErrorMessage()).toBe('No se puede borrar un pago con factura fiscal emitida.');
  });
});
