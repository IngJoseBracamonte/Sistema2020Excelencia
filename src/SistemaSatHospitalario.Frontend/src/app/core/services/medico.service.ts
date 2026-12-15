import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface Medico {
  id?: string;
  nombre: string;
  especialidadId?: string;
  especialidad?: string;
  activo: boolean;
  honorarioBase?: number; // V1.0 Security Matrix
  telefono?: string;
}

export interface DoctorHonorariaDto {
  medicoId: string;
  nombre: string;
  especialidad: string;
  honorarioBase: number;
  totalConsultasMes: number;
  activo: boolean;
}

export interface HonorarioServicioDetalleDto {
  detalleId: string;
  fecha: string;
  pacienteNombre: string;
  pacienteCedula: string;
  descripcion: string;
  categoria: string;
  precioServicio: number;
  cantidad: number;
  montoHonorario: number;
}

export interface DoctorHonorariumSummaryDto {
  medicoId: string;
  medicoNombre: string;
  especialidad?: string;
  cantidadServicios: number;
  totalHonorarios: number;
  desglose: HonorarioDesgloseCategoriaDto[];
  detalles?: HonorarioServicioDetalleDto[];
}

export interface HonorarioDesgloseCategoriaDto {
  categoria: string;
  cantidad: number;
  total: number;
}

@Injectable({
  providedIn: 'root'
})
export class MedicoService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/Medicos`;
  private readonly reportsUrl = `${environment.apiUrl}/api/Reports`;

  getAll(): Observable<Medico[]> {
    return this.http.get<Medico[]>(this.apiUrl);
  }

  create(medico: Partial<Medico>): Observable<string> {
    return this.http.post<string>(this.apiUrl, medico);
  }

  update(medico: Medico): Observable<boolean> {
    return this.http.put<boolean>(this.apiUrl, medico);
  }

  delete(id: string): Observable<boolean> {
    return this.http.delete<boolean>(`${this.apiUrl}/${id}`);
  }

  getHonorariaReport(): Observable<DoctorHonorariaDto[]> {
    return this.http.get<DoctorHonorariaDto[]>(`${this.apiUrl}/reporte/honorarios`);
  }

  getHonorariumSummary(
    startDate: string,
    endDate: string,
    medicoId?: string | null,
    startTime?: string | null,
    endTime?: string | null
  ): Observable<DoctorHonorariumSummaryDto[]> {
    let params = new HttpParams()
      .set('startDate', startDate)
      .set('endDate', endDate);
    if (medicoId) {
      params = params.set('medicoId', medicoId);
    }
    if (startTime) params = params.set('startTime', startTime);
    if (endTime) params = params.set('endTime', endTime);
    return this.http.get<DoctorHonorariumSummaryDto[]>(`${this.apiUrl}/reporte/calculo-honorarios`, { params });
  }

  descargarReporteHonorariosPdf(
    startDate: string,
    endDate: string,
    medicoId?: string | null,
    startTime?: string | null,
    endTime?: string | null
  ): Observable<Blob> {
    let params = new HttpParams()
      .set('startDate', startDate)
      .set('endDate', endDate);
    if (medicoId) {
      params = params.set('medicoId', medicoId);
    }
    if (startTime) params = params.set('startTime', startTime);
    if (endTime) params = params.set('endTime', endTime);
    return this.http.get(`${this.apiUrl}/reporte/calculo-honorarios/pdf`, {
      params,
      responseType: 'blob'
    });
  }

  descargarReporteHonorariosExcel(
    startDate: string,
    endDate: string,
    medicoId?: string | null,
    startTime?: string | null,
    endTime?: string | null
  ): Observable<Blob> {
    let params = new HttpParams()
      .set('startDate', startDate)
      .set('endDate', endDate);
    if (medicoId) {
      params = params.set('medicoId', medicoId);
    }
    if (startTime) params = params.set('startTime', startTime);
    if (endTime) params = params.set('endTime', endTime);
    return this.http.get(`${this.reportsUrl}/honorariums`, {
      params,
      responseType: 'blob'
    });
  }
}
