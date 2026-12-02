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

  it('debe adjuntar automáticamente X-Idempotency-Key, Idempotency-Key, query param y respaldo en body JSON en peticiones POST hacia /api/', () => {
    http.post(`${environment.apiUrl}/api/ReciboFactura/RegistrarPagoMultidivisa`, { monto: 50 }).subscribe();

    const req = httpMock.expectOne((r) => r.url === `${environment.apiUrl}/api/ReciboFactura/RegistrarPagoMultidivisa`);
    const key = req.request.headers.get('X-Idempotency-Key');
    expect(key).toBeTruthy();
    expect(req.request.headers.get('Idempotency-Key')).toBe(key);
    expect(req.request.params.get('idempotencyKey')).toBe(key);
    expect(req.request.body.idempotencyKey).toBe(key);
    req.flush({ ok: true });
  });

  it('debe preservar X-Idempotency-Key existente si el servicio ya la definió y propagarla a query y body', () => {
    const headers = new HttpHeaders().set('X-Idempotency-Key', 'custom-key-999');
    http.post(`${environment.apiUrl}/api/Receivables/Settle`, { arId: 'ar-1' }, { headers }).subscribe();

    const req = httpMock.expectOne((r) => r.url === `${environment.apiUrl}/api/Receivables/Settle`);
    expect(req.request.headers.get('X-Idempotency-Key')).toBe('custom-key-999');
    expect(req.request.headers.get('Idempotency-Key')).toBe('custom-key-999');
    expect(req.request.params.get('idempotencyKey')).toBe('custom-key-999');
    expect(req.request.body.idempotencyKey).toBe('custom-key-999');
    req.flush({ ok: true });
  });

  it('no debe adjuntar X-Idempotency-Key en peticiones GET', () => {
    http.get(`${environment.apiUrl}/api/Receivables/Pending`).subscribe();

    const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Pending`);
    expect(req.request.headers.has('X-Idempotency-Key')).toBeFalse();
    expect(req.request.params.has('idempotencyKey')).toBeFalse();
    req.flush([]);
  });

  it('CuentasPorPagarService.registrarPago debe enviar cabeceras, query y body de idempotencia consistentes', () => {
    cxpService.registrarPago({
      ordenCompraId: 'ord-1',
      montoAbonadoUSD: 75,
      tasaCambio: 900,
      metodoPago: 'Transferencia Bs',
      referencia: 'REF-777',
      observaciones: 'Abono proveedor'
    }).subscribe();

    const req = httpMock.expectOne((r) => r.url === `${environment.apiUrl}/api/CuentasPorPagar/registrar-pago`);
    expect(req.request.method).toBe('POST');
    const key = req.request.headers.get('X-Idempotency-Key');
    expect(key).toBeTruthy();
    expect(req.request.headers.get('Idempotency-Key')).toBe(key);
    expect(req.request.params.get('idempotencyKey')).toBe(key);
    expect(req.request.body.idempotencyKey).toBe(key);
    req.flush({} as any);
  });
});
