import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { generateSecureUuid } from '../utils/secure-id';

export interface ConceptoFacturadoDto {
  descripcion: string;
  montoBase: number;
  mostrarEnCompromiso?: boolean;
  areaClinicaId?: string;
  areaOrigen?: string;
}

export interface PaymentHistoryDto {
  fecha: string;
  metodo: string;
  referencia: string;
  montoBase: number;
  montoCambiario: number;
  liquidacionLoteId?: string | null;
  codigoLote?: string | null;
}

export interface GarantiaItemDto {
  descripcion: string;
  valorEstimado: number;
}

export interface PendingAR {
  id: string;
  cuentaId: string;
  reciboId?: string;
  pacienteNombre: string;
  pacienteCedula: string;
  tipoIngreso: string;
  convenioId?: number | null;
  esTasaFija?: boolean;
  tasaFijaBs?: number | null;
  montoTotalBs?: number | null;
  montoAbonadoBs?: number | null;
  saldoPendienteBs?: number | null;
  areaClinicaId?: string;
  areaClinicaNombre?: string;
  subAreaClinica?: string;
  seguroNombre: string;
  montoTotal: number;
  montoAbonado?: number;
  saldoPendiente: number;
  fechaEmision: string;
  estado: string;
  isAudited: boolean;
  quienAutorizo?: string;
  doctorProcedimiento?: string;
  informacionAdicional?: string;
  compromisoGenerado?: boolean;
  garantiaGenerada?: boolean;
  diasLiquidar?: number | null;
  cuotas?: number | null;
  fechaCompromiso?: string | null;
  fechaVencimiento?: string | null;
  diasVencidos?: number | null;
  fechaNacimiento?: string;
  telefonoContact?: string;
  responsableNombre?: string;
  responsableCedula?: string;
  responsableParentesco?: string;
  responsableTelefono?: string;
  responsableDireccion?: string;
  garantiasItems?: GarantiaItemDto[];
  montoTotalGarantias?: number;
  conceptos: ConceptoFacturadoDto[];
  pagos: PaymentHistoryDto[];
}

export interface SettleARRequest {
  arId: string;
  payments: PaymentItemDto[];
  observaciones: string;
  idempotencyKey?: string;
}

export interface PaymentItemDto {
  method: string;
  amount: number; // Monto base en USD ($)
  amountMoneda: number; // Monto en moneda original ($ o Bs.)
  tasaAplicada: number; // Tasa de cambio usada al registrar
  reference: string;
}

export interface BatchARAllocationItem {
  arId: string;
  montoAplicadoUSD: number;
}

export interface SettleBatchARRequest {
  cuentas: BatchARAllocationItem[];
  payments: PaymentItemDto[];
  nombrePagador?: string;
  identificacionPagador?: string;
  tipoAgrupacion?: 'PACIENTE' | 'CONVENIO' | 'RESPONSABLE';
  observaciones: string;
  idempotencyKey?: string;
}

export interface SettleBatchARResult {
  liquidacionLoteId: string;
  codigoLote: string;
  cantidadCuentas: number;
  montoTotalAplicadoUSD: number;
  montoTotalAplicadoBs: number;
  esTasaFija: boolean;
}

@Injectable({
  providedIn: 'root'
})
export class ReceivablesService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/Receivables`;
  private readonly reportsUrl = `${environment.apiUrl}/api/Reports`;

  getPending(
    searchTerm?: string,
    estado?: string,
    startDate?: string,
    endDate?: string,
    soloCompromiso?: boolean,
    tipoCartera?: string,
    soloGarantia?: boolean,
    soloTasaFija?: boolean
  ): Observable<PendingAR[]> {
    let params = new HttpParams();
    if (searchTerm) params = params.set('searchTerm', searchTerm);
    
    if (estado && estado.trim() !== '' && estado.toLowerCase() !== 'todas') {
      params = params.set('estado', estado);
    }
    
    if (startDate) params = params.set('startDate', startDate);
    if (endDate) params = params.set('endDate', endDate);
    if (soloCompromiso !== undefined) params = params.set('soloCompromiso', soloCompromiso.toString());
    if (tipoCartera && tipoCartera !== 'TODOS') params = params.set('tipoCartera', tipoCartera);
    if (soloGarantia !== undefined) params = params.set('soloGarantia', soloGarantia.toString());
    if (soloTasaFija !== undefined) params = params.set('soloTasaFija', soloTasaFija.toString());
    
    return this.http.get<PendingAR[]>(`${this.baseUrl}/Pending`, { params });
  }

  settle(request: SettleARRequest, idempotencyKey?: string): Observable<any> {
    const key = idempotencyKey?.trim() || request.idempotencyKey?.trim() || generateSecureUuid();
    const headers = new HttpHeaders()
      .set('X-Idempotency-Key', key)
      .set('Idempotency-Key', key);
    const payload: SettleARRequest = request.idempotencyKey?.trim()
      ? request
      : { ...request, idempotencyKey: key };
    return this.http.post(`${this.baseUrl}/Settle`, payload, { headers });
  }

  settleBatch(request: SettleBatchARRequest, idempotencyKey?: string): Observable<SettleBatchARResult> {
    const key = idempotencyKey?.trim() || request.idempotencyKey?.trim() || generateSecureUuid();
    const headers = new HttpHeaders()
      .set('X-Idempotency-Key', key)
      .set('Idempotency-Key', key);
    const payload: SettleBatchARRequest = request.idempotencyKey?.trim()
      ? request
      : { ...request, idempotencyKey: key };
    return this.http.post<SettleBatchARResult>(`${this.baseUrl}/SettleBatch`, payload, { headers });
  }

  downloadBatchPdf(loteId: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/Batch/${loteId}/Pdf`, { responseType: 'blob' });
  }

  anularBatch(loteId: string, motivo: string): Observable<any> {
    return this.http.post(`${this.baseUrl}/Batch/${loteId}/Anular`, { motivo });
  }

  audit(arId: string): Observable<any> {
    return this.http.post(`${this.baseUrl}/Audit`, { arId });
  }

  exportarReporteCxCExcel(
    startDate?: string,
    endDate?: string,
    tipoCartera?: string,
    soloCompromiso?: boolean,
    soloGarantia?: boolean,
    estado?: string,
    searchTerm?: string,
    auditMode = false,
    soloTasaFija?: boolean
  ): Observable<Blob> {
    let params = new HttpParams();
    if (startDate) params = params.set('startDate', startDate);
    if (endDate) params = params.set('endDate', endDate);
    if (tipoCartera && tipoCartera !== 'TODOS') params = params.set('tipoCartera', tipoCartera);
    if (soloCompromiso) params = params.set('soloCompromiso', 'true');
    if (soloGarantia) params = params.set('soloGarantia', 'true');
    if (estado && estado.trim() !== '' && estado.toLowerCase() !== 'todas') {
      params = params.set('estado', estado.trim());
    }
    if (searchTerm && searchTerm.trim() !== '') {
      params = params.set('searchTerm', searchTerm.trim());
    }
    if (auditMode) params = params.set('auditMode', 'true');
    if (soloTasaFija !== undefined) params = params.set('soloTasaFija', soloTasaFija.toString());
    return this.http.get(`${this.reportsUrl}/financial`, { params, responseType: 'blob' });
  }

  exportarReporteGarantiasExcel(startDate?: string, endDate?: string, auditMode = false): Observable<Blob> {
    let params = new HttpParams();
    if (startDate) params = params.set('startDate', startDate);
    if (endDate) params = params.set('endDate', endDate);
    if (auditMode) params = params.set('auditMode', 'true');
    return this.http.get(`${this.reportsUrl}/guarantees`, { params, responseType: 'blob' });
  }
}
