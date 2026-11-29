import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagoProveedor } from '../models/cuentas-por-pagar.model';

export interface PagoPacienteAuditoria {
  id: string;
  reciboFacturaId: string;
  cuentaServicioId: string;
  pacienteId: string;
  pacienteNombre: string;
  pacienteCedula: string;
  numeroRecibo: string;
  numeroComprobante?: string | null;
  metodoPagoNombre: string;
  grupoMoneda: number;
  referenciaBancaria: string;
  montoAbonadoMoneda: number;
  equivalenteAbonadoBase: number;
  tasaCambioAplicada: number;
  fechaPago: string;
  esFacturaEmitida: boolean;
  cajaCerrada: boolean;
  anulado: boolean;
  fechaAnulacion?: string | null;
  usuarioAnulacionId?: string | null;
  usuarioAnulacionNombre?: string | null;
  motivoAnulacion?: string | null;
  esPosibleDuplicado: boolean;
}

export interface LogAnulacionAuditoria {
  id: string;
  fechaEvento: string;
  tipoAccion: string;
  categoria: string;
  esRestauracion: boolean;
  esPostCierreCaja: boolean;
  usuarioId?: string | null;
  usuarioNombre: string;
  estadoPrevio: string;
  detalle: string;
}

export interface AnularDetallePagoResult {
  detallePagoId: string;
  cuentaServicioId: string;
  nuevoTotalPagadoUSD: number;
  nuevoSaldoPendienteUSD: number;
  estadoCuentaPorCobrar: string;
  cajaEstabaCerrada: boolean;
}

export interface FiltroPagosAuditoria {
  busqueda?: string;
  fechaDesde?: string;
  fechaHasta?: string;
  soloAnulados?: boolean;
  soloPosiblesDuplicados?: boolean;
}

@Injectable({
  providedIn: 'root'
})
export class AnulacionPagosService {
  private readonly http = inject(HttpClient);
  private readonly reciboBaseUrl = `${environment.apiUrl}/api/ReciboFactura`;
  private readonly cxpBaseUrl = `${environment.apiUrl}/api/CuentasPorPagar`;

  getPagosPacientes(filtros: FiltroPagosAuditoria = {}): Observable<PagoPacienteAuditoria[]> {
    let params = new HttpParams();
    if (filtros.busqueda?.trim()) {
      params = params.set('busqueda', filtros.busqueda.trim());
    }
    if (filtros.fechaDesde) {
      params = params.set('fechaDesde', filtros.fechaDesde);
    }
    if (filtros.fechaHasta) {
      params = params.set('fechaHasta', filtros.fechaHasta);
    }
    if (filtros.soloAnulados !== undefined) {
      params = params.set('soloAnulados', String(filtros.soloAnulados));
    }
    if (filtros.soloPosiblesDuplicados !== undefined) {
      params = params.set('soloPosiblesDuplicados', String(filtros.soloPosiblesDuplicados));
    }

    return this.http.get<PagoPacienteAuditoria[]>(`${this.reciboBaseUrl}/PagosRegistrados`, { params });
  }

  getLogsAnulaciones(filtros: Pick<FiltroPagosAuditoria, 'busqueda' | 'fechaDesde' | 'fechaHasta'> = {}): Observable<LogAnulacionAuditoria[]> {
    let params = new HttpParams();
    if (filtros.busqueda?.trim()) {
      params = params.set('busqueda', filtros.busqueda.trim());
    }
    if (filtros.fechaDesde) {
      params = params.set('fechaDesde', filtros.fechaDesde);
    }
    if (filtros.fechaHasta) {
      params = params.set('fechaHasta', filtros.fechaHasta);
    }

    return this.http.get<LogAnulacionAuditoria[]>(`${this.reciboBaseUrl}/LogsAnulaciones`, { params });
  }

  anularPagoPaciente(id: string, motivo: string): Observable<AnularDetallePagoResult> {
    return this.http.post<AnularDetallePagoResult>(`${this.reciboBaseUrl}/Pagos/${id}/Anular`, { motivo });
  }

  restaurarPagoPaciente(id: string): Observable<{ success: boolean }> {
    return this.http.post<{ success: boolean }>(`${this.reciboBaseUrl}/Pagos/${id}/Restaurar`, {});
  }

  getPagosProveedores(filtros: FiltroPagosAuditoria = {}): Observable<PagoProveedor[]> {
    let params = new HttpParams();
    if (filtros.busqueda?.trim()) {
      params = params.set('busqueda', filtros.busqueda.trim());
    }
    if (filtros.fechaDesde) {
      params = params.set('fechaDesde', filtros.fechaDesde);
    }
    if (filtros.fechaHasta) {
      params = params.set('fechaHasta', filtros.fechaHasta);
    }
    if (filtros.soloAnulados !== undefined) {
      params = params.set('soloAnulados', String(filtros.soloAnulados));
    }
    if (filtros.soloPosiblesDuplicados !== undefined) {
      params = params.set('soloPosiblesDuplicados', String(filtros.soloPosiblesDuplicados));
    }

    return this.http.get<PagoProveedor[]>(`${this.cxpBaseUrl}/historial-pagos`, { params });
  }

  anularPagoProveedor(id: string, motivo: string): Observable<{ success: boolean }> {
    return this.http.post<{ success: boolean }>(`${this.cxpBaseUrl}/pagos/${id}/anular`, { motivo });
  }

  restaurarPagoProveedor(id: string): Observable<{ success: boolean }> {
    return this.http.post<{ success: boolean }>(`${this.cxpBaseUrl}/pagos/${id}/restaurar`, {});
  }
}
