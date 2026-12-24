import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface Especialidad {
  id: string;
  nombre: string;
  activo: boolean;
  servicioConsultaDefaultId?: string | null;
}

@Injectable({
  providedIn: 'root'
})
export class SpecialtyService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/Especialidades`;

  getAll(): Observable<Especialidad[]> {
    return this.http.get<Especialidad[]>(this.baseUrl);
  }

  create(especialidad: Partial<Especialidad>): Observable<string> {
    return this.http.post<string>(this.baseUrl, especialidad);
  }

  update(id: string, especialidad: Partial<Especialidad>): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, especialidad);
  }

  setConsultaDefault(especialidadId: string, servicioId: string): Observable<void> {
    return this.http.patch<void>(`${this.baseUrl}/${especialidadId}/consulta-default`, { servicioId });
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
