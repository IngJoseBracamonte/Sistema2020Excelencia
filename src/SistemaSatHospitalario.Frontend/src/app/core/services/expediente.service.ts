import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { Observable } from 'rxjs';

export interface ExpedienteFacturacionRow {
  id: string;
  fecha: string;
  pacienteNombre: string;
  pacienteCedula: string;
  pacienteTelefono: string;
  estudio: string;
  tipoIngreso: string;
  seguroNombre: string;
  metodoPago: string;
  montoUSD: number;
  facturadoPor: string;
  estado: string;
  tipoServicio: string;
  cuentaPorCobrarId?: string;
  cuentaMontoTotalUSD?: number;
  cuentaMontoAbonadoUSD?: number;
  cuentaSaldoPendienteUSD?: number;
  quienAutorizo?: string;
  doctorProcedimiento?: string;
  informacionAdicional?: string;
  compromisoGenerado?: boolean;
  garantiaGenerada?: boolean;
  diasLiquidar?: number | null;
  cuotas?: number | null;
  fechaCompromiso?: string | null;
  fechaVencimiento?: string | null;
  fechaNacimiento?: string;
  responsableNombre?: string;
  responsableCedula?: string;
  responsableParentesco?: string;
  responsableTelefono?: string;
  responsableDireccion?: string;
}

export interface ControlCitaRow {
  id: string;
  hora: string;
  pacienteNombre: string;
  pacienteCedula: string;
  pacienteTelefono: string;
  pacienteEdad?: number;
  especialidad: string;
  medico: string;
  medicoId?: string;
  medicoTelefono?: string;
  formaPago: string;
  montoUSD: number;
  montoHonorario?: number;
  estado: string;
  observaciones: string;
  turno: number;
  cuentaServicioId: string;
  tipoIngreso?: string;
  esProcedimientoQuirurgico?: boolean;
  esServicioAsignado?: boolean;
  servicioDescripcion?: string;
}

@Injectable({
  providedIn: 'root'
})
export class ExpedienteService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/Expediente`;
  private readonly reportsUrl = `${environment.apiUrl}/api/Reports`;

  getBillingReport(startDate?: string, endDate?: string, searchTerm?: string, filterType?: string, soloCompromiso?: boolean): Observable<ExpedienteFacturacionRow[]> {
    let url = `${this.apiUrl}/billing?`;
    if (startDate) url += `startDate=${startDate}&`;
    if (endDate) url += `endDate=${endDate}&`;
    if (searchTerm) url += `searchTerm=${searchTerm}&`;
    if (filterType) url += `filterType=${filterType}&`;
    if (soloCompromiso !== undefined) url += `soloCompromiso=${soloCompromiso}&`;
    
    return this.http.get<ExpedienteFacturacionRow[]>(url);
  }

  getControlCitas(date?: string): Observable<ControlCitaRow[]> {
    let url = `${this.apiUrl}/citas`;
    if (date) url += `?date=${date}`;
    return this.http.get<ControlCitaRow[]>(url);
  }

  markAtendida(id: string): Observable<any> {
    return this.http.post(`${this.apiUrl}/citas/${id}/atender`, {});
  }

  cancelCita(id: string): Observable<any> {
    return this.http.post(`${this.apiUrl}/citas/${id}/cancelar`, {});
  }

  exportControlCitasExcel(date?: string, auditMode = false): Observable<Blob> {
    let params = new HttpParams();
    if (date) params = params.set('date', date);
    if (auditMode) params = params.set('auditMode', 'true');
    return this.http.get(`${this.reportsUrl}/appointments`, { params, responseType: 'blob' });
  }

  exportVentasExcel(startDate?: string, endDate?: string, filterType?: string, auditMode = false): Observable<Blob> {
    let params = new HttpParams();
    if (startDate) params = params.set('startDate', startDate);
    if (endDate) params = params.set('endDate', endDate);
    if (filterType && filterType !== 'Todas') params = params.set('filterType', filterType);
    if (auditMode) params = params.set('auditMode', 'true');
    return this.http.get(`${this.reportsUrl}/billing-audit`, { params, responseType: 'blob' });
  }
}
