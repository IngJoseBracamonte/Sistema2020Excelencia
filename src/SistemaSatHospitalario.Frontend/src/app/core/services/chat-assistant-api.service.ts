import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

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
}
