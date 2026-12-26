import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ActiveDoctorOption,
  ChatAssistantServerDate,
  DoctorConsultationsResponse,
  InventoryProductDayResponse,
  InvoiceItemsResponse,
  PatientBillingResponse,
  ProductSearchOption
} from './chat-assistant-query.models';

export type ChatAssistantModule = 'pacientes' | 'inventario' | 'enfermeria' | 'cxc';

export interface ChatAssistantToolCall {
  id: string;
  type: 'function';
  function: { name: string; arguments: string };
}

export interface ChatAssistantMessage {
  role: 'user' | 'assistant' | 'tool';
  content: string | null;
  name?: string;
  tool_call_id?: string;
  tool_calls?: ChatAssistantToolCall[];
}

export interface ChatAssistantCompletion {
  choices: Array<{
    message: ChatAssistantMessage;
    finish_reason?: string;
  }>;
}

@Injectable({ providedIn: 'root' })
export class ChatAssistantApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = environment.apiUrl + '/api/ChatAssistant';

  getStatus(): Observable<{ enabled: boolean }> {
    return this.http.get<{ enabled: boolean }>(this.baseUrl + '/status');
  }

  getModuleSummary(
    module: ChatAssistantModule,
    fromDate?: string,
    toDate?: string
  ): Observable<unknown> {
    let params = new HttpParams().set('module', module);
    if (fromDate) params = params.set('fromDate', fromDate);
    if (toDate) params = params.set('toDate', toDate);

    return this.http.get<unknown>(
      environment.apiUrl + '/api/ChatAssistantData/summary',
      { params }
    );
  }

  send(messages: ChatAssistantMessage[]): Observable<HttpResponse<ChatAssistantCompletion>> {
    return this.http.post<ChatAssistantCompletion>(
      this.baseUrl + '/chat',
      { messages },
      { observe: 'response' }
    );
  }

  private readonly dataUrl = environment.apiUrl + '/api/ChatAssistantData';

  getServerDate(): Observable<ChatAssistantServerDate> {
    return this.http.get<ChatAssistantServerDate>(this.dataUrl + '/server-date');
  }

  getPatientBilling(cedula: string, fecha: string): Observable<PatientBillingResponse> {
    const params = new HttpParams().set('cedula', cedula).set('fecha', fecha);
    return this.http.get<PatientBillingResponse>(this.dataUrl + '/facturacion-paciente', { params });
  }

  searchInventoryItems(query: string): Observable<ProductSearchOption[]> {
    const params = new HttpParams().set('q', query);
    return this.http.get<ProductSearchOption[]>(this.dataUrl + '/buscar-insumos', { params });
  }

  getInventoryProductDay(insumoId: string, fecha: string, sedeId?: string): Observable<InventoryProductDayResponse> {
    let params = new HttpParams().set('insumoId', insumoId).set('fecha', fecha);
    if (sedeId) params = params.set('sedeId', sedeId);
    return this.http.get<InventoryProductDayResponse>(this.dataUrl + '/inventario-producto-dia', { params });
  }

  getInvoiceItems(
    numero: string,
    tipo: 'auto' | 'paciente' | 'compra' = 'auto',
    documentoId?: string
  ): Observable<InvoiceItemsResponse> {
    let params = new HttpParams().set('numero', numero).set('tipo', tipo);
    if (documentoId) params = params.set('documentoId', documentoId);
    return this.http.get<InvoiceItemsResponse>(this.dataUrl + '/items-factura', { params });
  }

  getActiveDoctors(): Observable<ActiveDoctorOption[]> {
    return this.http.get<ActiveDoctorOption[]>(this.dataUrl + '/medicos');
  }

  getDoctorConsultations(
    medicoId: string,
    fechaDesde: string,
    fechaHasta: string
  ): Observable<DoctorConsultationsResponse> {
    const params = new HttpParams()
      .set('medicoId', medicoId)
      .set('fechaDesde', fechaDesde)
      .set('fechaHasta', fechaHasta);
    return this.http.get<DoctorConsultationsResponse>(this.dataUrl + '/consultas-medico', { params });
  }
}
