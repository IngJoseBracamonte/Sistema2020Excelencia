import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface CuentaAdministrativaDetailDto {
  id: string;
  servicioId: string;
  descripcion: string;
  precio: number;
  honorario: number;
  cantidad: number;
  tipoServicio: string;
  fechaCarga: string;
  legacyMappingId?: string;
  incluidoEnTarifaBase: boolean;
  medicoResponsableId?: string;
  medicoId?: string;
  areaClinicaId?: string;
  areaOrigen?: string;
}

export interface CuentaAdministrativaPagoDto {
  fecha: string;
  metodo: string;
  referencia: string;
  montoBase: number;
  montoCambiario: number;
}

export interface CuentaAdministrativaDto {
  cuentaId: string;
  pacienteId: string;
  pacienteNombre: string;
  pacienteCedula: string;
  fechaCarga: string;
  fechaIngreso?: string;
  fechaApertura?: string;
  fechaCierre?: string;
  estado: string;
  tipoIngreso: string;
  tipoIngresoId?: number;
  convenioId?: number;
  seguroNombre?: string;
  total: number;
  totalPagado?: number;
  saldoPendiente?: number;
  reciboId?: string;
  numeroRecibo?: string;
  areaClinicaId?: string;
  areaClinicaNombre?: string;
  sedeId?: string | null;
  sedeNombre?: string | null;
  subAreaClinica?: string;
  medicoId?: string;
  medicoNombre?: string;
  detalles: CuentaAdministrativaDetailDto[];
  pagos?: CuentaAdministrativaPagoDto[];
  [key: string]: any;
}

export interface DetallePrecioCorreccionDto {
  detalleId: string;
  nuevoPrecio: number;
  nuevoHonorario: number;
  nuevaCantidad?: number;
}

export interface UpdateCuentaAdministrativaCommand {
  cuentaId: string;
  nuevoPacienteId?: string;
  nuevoTipoIngreso?: string;
  nuevoConvenioId?: number;
  correccionesPrecios?: DetallePrecioCorreccionDto[];
}

export interface HistorialModificacionCuentaDto {
  id: string;
  cuentaServicioId: string;
  fechaModificacion: string;
  usuario: string;
  pacienteAnteriorId?: string;
  pacienteAnteriorNombre?: string;
  pacienteNuevoId?: string;
  pacienteNuevoNombre?: string;
  tipoIngresoAnterior?: string;
  tipoIngresoNuevo?: string;
  convenioAnteriorId?: number;
  convenioAnteriorNombre?: string;
  convenioNuevoId?: number;
  convenioNuevoNombre?: string;
  totalAnteriorUSD: number;
  totalNuevoUSD: number;
  reciboTotalAnteriorUSD: number;
  reciboTotalNuevoUSD: number;
  reciboVueltoAnteriorUSD: number;
  reciboVueltoNuevoUSD: number;
  reciboPagadoUSD: number;
  cxcSaldoAnteriorUSD: number;
  cxcSaldoNuevoUSD: number;
  detalleServiciosCambiosJson?: string;
}

@Injectable({
  providedIn: 'root'
})
export class AdminBillingService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/Billing`;

  getCuentasAdministrativas(
    searchTerm?: string,
    tipoIngreso?: string,
    estado?: string,
    sedeId?: string
  ): Observable<CuentaAdministrativaDto[]> {
    let params = new HttpParams();
    if (searchTerm) params = params.set('searchTerm', searchTerm);
    if (tipoIngreso) params = params.set('tipoIngreso', tipoIngreso);
    if (estado) params = params.set('estado', estado);
    if (sedeId && sedeId !== 'TODAS') params = params.set('sedeId', sedeId);
    
    return this.http.get<CuentaAdministrativaDto[]>(`${this.apiUrl}/cuentas-administrativas`, { params });
  }

  updateCuentaAdministrativa(command: UpdateCuentaAdministrativaCommand): Observable<any> {
    return this.http.post(`${this.apiUrl}/update-cuenta-administrativa`, command);
  }

  getHistorialModificaciones(cuentaId: string): Observable<HistorialModificacionCuentaDto[]> {
    return this.http.get<HistorialModificacionCuentaDto[]>(`${this.apiUrl}/cuenta-historial/${cuentaId}`);
  }

  actualizarCortesiaDetalle(detalleId: string, incluidoEnTarifaBase: boolean): Observable<any> {
    return this.http.post(`${this.apiUrl}/actualizar-cortesia-detalle`, { detalleId, incluidoEnTarifaBase });
  }

  revertirCheckOut(cuentaId: string): Observable<any> {
    return this.http.post(`${this.apiUrl}/revertir-checkout`, { cuentaId });
  }

  devolverInsumoCirugia(cuentaId: string, insumoId: string, cantidadRestar: number): Observable<any> {
    return this.http.post(`${this.apiUrl}/devolver-insumo-cirugia`, { cuentaId, insumoId, cantidadRestar });
  }

  actualizarMedicoTratante(cuentaId: string, payload: { medicoId: string | null }): Observable<any> {
    return this.http.put(`${this.apiUrl}/cuentas-administrativas/${cuentaId}/medico-tratante`, payload);
  }

  descargarCorteCuentaPdf(cuentaId: string, diagnostico?: string): Observable<Blob> {
    let params = new HttpParams();
    if (diagnostico?.trim()) params = params.set('diagnostico', diagnostico.trim());
    return this.http.get(`${this.apiUrl}/cuentas-administrativas/${cuentaId}/corte-pdf`, {
      params,
      responseType: 'blob'
    });
  }
}
