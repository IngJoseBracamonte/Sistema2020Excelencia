import { TestBed } from '@angular/core/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { AnulacionPagosService } from './anulacion-pagos.service';
import { environment } from '../../../environments/environment';

describe('AnulacionPagosService', () => {
  let service: AnulacionPagosService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        AnulacionPagosService
      ]
    });

    service = TestBed.inject(AnulacionPagosService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('debe consultar pagos de pacientes con filtro de posibles duplicados', () => {
    service.getPagosPacientes({
      busqueda: '15222333',
      soloPosiblesDuplicados: true,
      soloAnulados: false
    }).subscribe((items) => {
      expect(items).toHaveSize(1);
      expect(items[0].esPosibleDuplicado).toBeTrue();
    });

    const req = httpMock.expectOne(
      (r) =>
        r.url === `${environment.apiUrl}/api/ReciboFactura/PagosRegistrados` &&
        r.params.get('busqueda') === '15222333' &&
        r.params.get('soloPosiblesDuplicados') === 'true' &&
        r.params.get('soloAnulados') === 'false'
    );
    expect(req.request.method).toBe('GET');
    req.flush([
      {
        id: 'pago-1',
        reciboFacturaId: 'rec-1',
        cuentaServicioId: 'cta-1',
        pacienteId: 'pac-1',
        pacienteNombre: 'CARLOS MENDOZA',
        pacienteCedula: 'V-15222333',
        numeroRecibo: 'REC-001',
        metodoPagoNombre: 'Pago Móvil',
        grupoMoneda: 2,
        referenciaBancaria: '554433',
        montoAbonadoMoneda: 3000,
        equivalenteAbonadoBase: 50,
        tasaCambioAplicada: 60,
        fechaPago: '2026-11-28T15:00:00Z',
        esFacturaEmitida: false,
        cajaCerrada: false,
        anulado: false,
        esPosibleDuplicado: true
      }
    ]);
  });

  it('debe enviar solicitud POST para anular un pago de paciente con motivo', () => {
    service.anularPagoPaciente('pago-dup-1', 'Pago duplicado en caja').subscribe((res) => {
      expect(res.detallePagoId).toBe('pago-dup-1');
      expect(res.nuevoSaldoPendienteUSD).toBe(0);
    });

    const req = httpMock.expectOne(`${environment.apiUrl}/api/ReciboFactura/Pagos/pago-dup-1/Anular`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ motivo: 'Pago duplicado en caja' });
    req.flush({
      detallePagoId: 'pago-dup-1',
      cuentaServicioId: 'cta-1',
      nuevoTotalPagadoUSD: 50,
      nuevoSaldoPendienteUSD: 0,
      estadoCuentaPorCobrar: 'Cobrada',
      cajaEstabaCerrada: false
    });
  });

  it('debe enviar solicitud POST para anular y restaurar un abono a proveedor', () => {
    service.anularPagoProveedor('prov-pago-1', 'Abono cargado dos veces').subscribe((res) => {
      expect(res.success).toBeTrue();
    });

    const reqAnular = httpMock.expectOne(`${environment.apiUrl}/api/CuentasPorPagar/pagos/prov-pago-1/anular`);
    expect(reqAnular.request.method).toBe('POST');
    expect(reqAnular.request.body).toEqual({ motivo: 'Abono cargado dos veces' });
    reqAnular.flush({ success: true });

    service.restaurarPagoProveedor('prov-pago-1').subscribe((res) => {
      expect(res.success).toBeTrue();
    });

    const reqRestaurar = httpMock.expectOne(`${environment.apiUrl}/api/CuentasPorPagar/pagos/prov-pago-1/restaurar`);
    expect(reqRestaurar.request.method).toBe('POST');
    reqRestaurar.flush({ success: true });
  });

  it('debe consultar la bitácora de logs de anulaciones con filtros', () => {
    service.getLogsAnulaciones({ busqueda: 'POST-CIERRE' }).subscribe((logs) => {
      expect(logs).toHaveSize(1);
      expect(logs[0].esPostCierreCaja).toBeTrue();
    });

    const req = httpMock.expectOne(
      (r) =>
        r.url === `${environment.apiUrl}/api/ReciboFactura/LogsAnulaciones` &&
        r.params.get('busqueda') === 'POST-CIERRE'
    );
    expect(req.request.method).toBe('GET');
    req.flush([
      {
        id: 'log-1',
        fechaEvento: '2026-11-29T12:00:00Z',
        tipoAccion: 'ANULACION_PAGO_PACIENTE',
        categoria: 'Cobro Paciente Anulado',
        esRestauracion: false,
        esPostCierreCaja: true,
        usuarioNombre: 'admin.hospital',
        estadoPrevio: 'Recibo: REC-001',
        detalle: 'Pago anulado [CAJA CERRADA - AJUSTE POST-CIERRE]. Motivo: Doble clic.'
      }
    ]);
  });
});
