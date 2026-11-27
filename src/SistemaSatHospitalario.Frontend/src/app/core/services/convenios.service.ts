import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { SeguroConvenio, ConvenioTasaFijaConfig, ConvenioTasaFijaBatchItem } from '../models/convenio.model';

@Injectable({ providedIn: 'root' })
export class ConveniosService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/convenios`;

  getAll(): Observable<SeguroConvenio[]> { 
    return this.http.get<SeguroConvenio[]>(this.apiUrl); 
  }
  
  create(convenio: Partial<SeguroConvenio>): Observable<number> { 
    return this.http.post<number>(this.apiUrl, convenio); 
  }
  
  update(convenio: SeguroConvenio): Observable<any> { 
    return this.http.put(this.apiUrl, convenio); 
  }
  
  delete(id: number): Observable<any> { 
    return this.http.delete(`${this.apiUrl}/${id}`); 
  }

  getPrecios(id: number): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/${id}/precios`);
  }

  updatePrecio(command: any): Observable<any> {
    return this.http.post(`${this.apiUrl}/precios`, command);
  }

  getTasasFijas(): Observable<ConvenioTasaFijaConfig[]> {
    return this.http.get<ConvenioTasaFijaConfig[]>(`${this.apiUrl}/tasa-fija`);
  }

  saveTasasFijasBatch(items: ConvenioTasaFijaBatchItem[]): Observable<{ count: number; message: string }> {
    return this.http.post<{ count: number; message: string }>(`${this.apiUrl}/tasa-fija/batch`, { items });
  }

  removeTasaFija(convenioId: number): Observable<boolean> {
    return this.http.delete<boolean>(`${this.apiUrl}/tasa-fija/${convenioId}`);
  }
}
