import { Injectable, inject, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, tap } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AbrirCajaRequest {
  montoInicialDivisa: number;
  montoInicialBs: number;
  sedeId?: string | null;
}

export interface MiTurnoMetodoDto {
  metodoPagoId: string;
  metodoPago: string;
  nombre: string;
  monedaCodigo: string;
  categoriaBolsillo: string;
  esVuelto: boolean;
  tieneMovimientos?: boolean;
  esperadoIngresoOriginal?: number | null;
  esperadoVueltosOriginal?: number | null;
  esperadoNetoOriginal?: number | null;
  esperadoNetoBaseUsd?: number | null;
}

export interface MiTurnoCajaDto {
  cajaId?: string | null;
  estado: string;
  estadoId?: number | null;
  fechaApertura?: string | null;
  fechaOperativa?: string | null;
  montoInicialUsd: number;
  montoInicialBs: number;
  tasaReferenciaCierre: number;
  puedeArquear: boolean;
  modoCiego: boolean;
  puedeVerEsperado: boolean;
  totalEsperadoBaseUsd?: number | null;
  efectivoEsperadoUsd?: number | null;
  efectivoEsperadoBs?: number | null;
  metodos: MiTurnoMetodoDto[];
}

export interface TableroCajaTurnoDto {
  cajaId: string;
  usuarioId?: string | null;
  usuario: string;
  sedeId?: string | null;
  fechaOperativa: string;
  fechaApertura: string;
  fechaCierre?: string | null;
  estadoId: number;
  estado: string;
  cantidadRecibos: number;
  totalDeclaradoBaseUsd: number;
  totalEsperadoBaseUsd: number;
  diferenciaBaseUsd: number;
}

export interface TableroAdminCajaDto {
  desde: string;
  hasta: string;
  efectivoFisicoUsd: number;
  efectivoFisicoBs: number;
  bancosUsd: number;
  bancosBs: number;
  bancosBsEquivalenteUsd: number;
  totalNetoUsd: number;
  facturadoCreditoCxCUsd: number;
  pagosAnuladosCount: number;
  recibosSinTurnoCount: number;
  cierresPendientesConsolidarCount?: number;
  cierresConsolidadosCount?: number;
  turnos: TableroCajaTurnoDto[];
}

export interface CajaTransaccionDto {
  reciboId: string;
  numeroRecibo: string;
  numeroComprobante?: string | null;
  fechaPago: string;
  pacienteId: string;
  paciente: string;
  origen: string;
  metodoPago: string;
  monedaCodigo: string;
  referencia: string;
  montoOriginal: number;
  equivalenteBaseUsd: number;
  tasaAplicada: number;
  esVuelto: boolean;
  anulado: boolean;
}

export interface CajaTransaccionesDto {
  cajaId: string;
  estado: string;
  transacciones: CajaTransaccionDto[];
}

export interface CajaDeclaracionMetodoDto {
  metodoPagoId: string;
  metodoPago: string;
  nombreMetodoPago: string;
  esUSD: boolean;
  grupoMoneda: number;
  monedaCodigo: string;
  categoriaBolsillo: string;
  montoIngreso: number;
  montoVueltos: number;
  montoEsperadoIngreso: number;
  montoEsperadoVueltos: number;
  diferenciaOriginal: number;
  diferenciaBase: number;
  montoDeclaradoBaseUsd: number;
  montoEsperadoBaseUsd: number;
  numeroLoteReferencia?: string | null;
  observacion?: string | null;
}

export interface CajaDetailDto {
  id: string;
  usuario: string;
  apertura: string;
  fechaOperativa: string;
  cierre?: string | null;
  sedeId?: string | null;
  montoInicialDivisa: number;
  montoInicialBs: number;
  estado: string;
  estadoId: number;
  totalIngresado?: number | null;
  totalCobrado?: number | null;
  diferencia?: number | null;
  tasaReferenciaCierre: number;
  efectivoFisicoDeclaradoUsd: number;
  efectivoFisicoDeclaradoBs: number;
  observacionesCierre?: string | null;
  declaraciones: CajaDeclaracionMetodoDto[];
}

export interface CajaSummaryDto {
  granTotalDivisa: number;
  granTotalBs: number;
  cierres: CajaDetailDto[];
  cajasActivas?: number;
  cajasVencidasPendientesArqueo?: number;
  cierresPendientes?: number;
  cierresRealizados?: number;
  totalRecaudado?: number;
  totalEsperado?: number;
  diferenciaNeta?: number;
  efectivoEnBoveda?: number;
}

export interface DailyClosingReport {
  fecha: string;
  usuario: string;
  totalOrdenes: number;
  totalVendidoUSD: number;
  totalRecaudadoBase: number;
  isCajaAbierta: boolean;
  desgloseMetodos: Array<{
    metodo: string;
    montoMonedaOriginal: number;
    montoEquivalenteBase: number;
    conteo: number;
  }>;
}

@Injectable({ providedIn: 'root' })
export class CajaService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/Caja`;
  public isCajaAbierta = signal<boolean>(false);

  abrirCaja(payload: AbrirCajaRequest): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/Abrir`, payload).pipe(
      tap(() => this.isCajaAbierta.set(true))
    );
  }

  cerrarCaja(payload: any): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/Cerrar`, payload).pipe(
      tap(() => this.isCajaAbierta.set(false))
    );
  }

  getMiTurno(): Observable<MiTurnoCajaDto> {
    return this.http.get<MiTurnoCajaDto>(`${this.baseUrl}/MiTurno`);
  }

  getTableroAdmin(desde: string, hasta: string, usuarioId?: string, sedeId?: string, estadoId?: number): Observable<TableroAdminCajaDto> {
    let params = new HttpParams().set('desde', desde).set('hasta', hasta);
    if (usuarioId) params = params.set('usuarioId', usuarioId);
    if (sedeId) params = params.set('sedeId', sedeId);
    if (estadoId !== undefined && estadoId !== null) params = params.set('estadoId', estadoId);
    return this.http.get<TableroAdminCajaDto>(`${this.baseUrl}/TableroAdmin`, { params });
  }

  getTransacciones(cajaId: string): Observable<CajaTransaccionesDto> {
    return this.http.get<CajaTransaccionesDto>(`${this.baseUrl}/${cajaId}/Transacciones`);
  }

  consolidarCaja(cajaId: string): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/${cajaId}/Consolidar`, {});
  }

  consolidarTodasLasCajas(): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/Consolidar`, {});
  }

  forzarCierreCaja(cajaId: string, motivoAuditoria: string): Observable<any> {
    return this.http.post<any>(`${this.baseUrl}/ForzarCierre`, { cajaId, motivoAuditoria });
  }

  getActaPdf(cajaId: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/${cajaId}/ActaPdf`, { responseType: 'blob' });
  }

  exportExcelCashClosing(userId?: string, date?: string, auditMode: boolean = false): Observable<Blob> {
    let params = new HttpParams();
    if (userId) params = params.set('userId', userId);
    if (date) params = params.set('date', date);
    params = params.set('auditMode', auditMode.toString());
    return this.http.get(`${environment.apiUrl}/api/Reports/cash-closing`, { params, responseType: 'blob' });
  }

  exportCierreGuardia(options: {
    cajaId?: string;
    fechaDesde?: string;
    horaDesde?: string;
    fechaHasta?: string;
    horaHasta?: string;
    usuarioId?: string;
    responsableGuardia?: string;
  }): Observable<Blob> {
    let params = new HttpParams();
    if (options.cajaId) params = params.set('cajaId', options.cajaId);
    if (options.fechaDesde) params = params.set('fechaDesde', options.fechaDesde);
    if (options.horaDesde) params = params.set('horaDesde', options.horaDesde);
    if (options.fechaHasta) params = params.set('fechaHasta', options.fechaHasta);
    if (options.horaHasta) params = params.set('horaHasta', options.horaHasta);
    if (options.usuarioId) params = params.set('usuarioId', options.usuarioId);
    if (options.responsableGuardia) params = params.set('responsableGuardia', options.responsableGuardia);
    return this.http.get(`${environment.apiUrl}/api/Reports/cierre-guardia`, {
      params,
      responseType: 'blob'
    });
  }

  obtenerResumenDiario(): Observable<any> {
    return this.http.get<any>(`${this.baseUrl}/Resumen`);
  }

  getPersonalReport(userId?: string): Observable<DailyClosingReport> {
    let params = new HttpParams();
    if (userId) params = params.set('userId', userId);
    return this.http.get<DailyClosingReport>(`${this.baseUrl}/PersonalReport`, { params });
  }

  obtenerHistorial(desde?: string, hasta?: string, usuarioId?: string): Observable<CajaSummaryDto> {
    let params = new HttpParams();
    if (desde) params = params.set('desde', desde);
    if (hasta) params = params.set('hasta', hasta);
    if (usuarioId) params = params.set('usuarioId', usuarioId);
    return this.http.get<CajaSummaryDto>(`${this.baseUrl}/Historial`, { params });
  }
}
