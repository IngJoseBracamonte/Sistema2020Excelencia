import { TestBed } from '@angular/core/testing';
import { HttpClient, HttpHeaders, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { idempotencyInterceptor } from './idempotency.interceptor';
import { CuentasPorPagarService } from '../services/cuentas-por-pagar.service';
import { environment } from '../../../environments/environment';

describe('idempotencyInterceptor & CuentasPorPagarService', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let cxpService: CuentasPorPagarService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([idempotencyInterceptor])),
        provideHttpClientTesting(),
        CuentasPorPagarService
      ]
    });

    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
    cxpService = TestBed.inject(CuentasPorPagarService);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('debe adjuntar automáticamente X-Idempotency-Key en peticiones POST hacia /api/ sin cabecera previa', () => {
    http.post(`${environment.apiUrl}/api/ReciboFactura/RegistrarPagoMultidivisa`, { monto: 50 }).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/api/ReciboFactura/RegistrarPagoMultidivisa`);
    expect(req.request.headers.get('X-Idempotency-Key')).toBeTruthy();
    req.flush({ ok: true });
  });

  it('debe preservar X-Idempotency-Key existente si el servicio ya la definió', () => {
    const headers = new HttpHeaders().set('X-Idempotency-Key', 'custom-key-999');
    http.post(`${environment.apiUrl}/api/Receivables/Settle`, {}, { headers }).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Settle`);
    expect(req.request.headers.get('X-Idempotency-Key')).toBe('custom-key-999');
    req.flush({ ok: true });
  });

  it('no debe adjuntar X-Idempotency-Key en peticiones GET', () => {
    http.get(`${environment.apiUrl}/api/Receivables/Pending`).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Pending`);
    expect(req.request.headers.has('X-Idempotency-Key')).toBeFalse();
    req.flush([]);
  });

  it('CuentasPorPagarService.registrarPago debe enviar cabecera X-Idempotency-Key', () => {
    cxpService.registrarPago({
      ordenCompraId: 'ord-1',
      montoAbonadoUSD: 75,
      tasaCambio: 900,
      metodoPago: 'Transferencia Bs',
      referencia: 'REF-777',
      observaciones: 'Abono proveedor'
    }).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/api/CuentasPorPagar/registrar-pago`);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get('X-Idempotency-Key')).toBeTruthy();
    req.flush({});
  });
});
