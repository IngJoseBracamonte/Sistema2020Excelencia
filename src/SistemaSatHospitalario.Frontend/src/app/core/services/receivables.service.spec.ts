import { TestBed } from '@angular/core/testing';
import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { ReceivablesService, PendingAR, SettleARRequest } from './receivables.service';
import { environment } from '../../../environments/environment';

describe('ReceivablesService', () => {
    let service: ReceivablesService;
    let httpMock: HttpTestingController;

    beforeEach(() => {
        TestBed.configureTestingModule({
            imports: [HttpClientTestingModule],
            providers: [ReceivablesService]
        });

        service = TestBed.inject(ReceivablesService);
        httpMock = TestBed.inject(HttpTestingController);
    });

    afterEach(() => {
        httpMock.verify();
    });

    it('debe obtener las cuentas por cobrar pendientes con filtros', () => {
        const mockARs: PendingAR[] = [
            { id: '1', cuentaId: 'C-01', pacienteNombre: 'JUAN PEREZ', pacienteCedula: '123', tipoIngreso: 'Seguro', seguroNombre: 'SEGUROS CARACAS', montoTotal: 100, saldoPendiente: 100, fechaEmision: '2026-01-01', estado: 'Pendiente', isAudited: false, conceptos: [], pagos: [] }
        ];

        service.getPending('JUAN', 'Pendiente').subscribe(ars => {
            expect(ars).toHaveSize(1);
            expect(ars[0].pacienteNombre).toBe('JUAN PEREZ');
        });

        const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Pending?searchTerm=JUAN&estado=Pendiente`);
        expect(req.request.method).toBe('GET');
        req.flush(mockARs);
    });

    it('debe enviar la liquidación de una cuenta incluyendo X-Idempotency-Key automáticamente', () => {
        const payload: SettleARRequest = {
            arId: 'ar-123',
            payments: [{ method: 'Efectivo', amount: 100, amountMoneda: 100, tasaAplicada: 1.0, reference: 'REF-001' }],
            observaciones: 'Pago total'
        };

        service.settle(payload).subscribe(response => {
            expect(response.success).toBeTrue();
        });

        const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Settle`);
        expect(req.request.method).toBe('POST');
        const generatedKey = req.request.headers.get('X-Idempotency-Key');
        expect(generatedKey).toBeTruthy();
        expect(req.request.headers.get('Idempotency-Key')).toBe(generatedKey);
        expect(req.request.body).toEqual({ ...payload, idempotencyKey: generatedKey! });
        req.flush({ success: true });
    });

    it('debe respetar una clave X-Idempotency-Key explícita en settle cuando se suministra', () => {
        const payload: SettleARRequest = {
            arId: 'ar-456',
            payments: [{ method: 'PUNTO', amount: 110, amountMoneda: 101899.6, tasaAplicada: 926.36, reference: 'N/A' }],
            observaciones: ''
        };

        service.settle(payload, 'idem-fixed-key-001').subscribe();

        const req = httpMock.expectOne(`${environment.apiUrl}/api/Receivables/Settle`);
        expect(req.request.headers.get('X-Idempotency-Key')).toBe('idem-fixed-key-001');
        expect(req.request.headers.get('Idempotency-Key')).toBe('idem-fixed-key-001');
        expect(req.request.body.idempotencyKey).toBe('idem-fixed-key-001');
        req.flush({ success: true });
    });
});
