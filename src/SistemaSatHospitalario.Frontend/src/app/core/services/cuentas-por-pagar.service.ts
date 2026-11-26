import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  OrdenCompraInventario,
  PagoProveedor,
  RegistrarPagoRequest,
  ProveedorCxpAgrupado,
  RegistrarPagoAgrupadoProveedorRequest,
  LotePagoProveedor
} from '../models/cuentas-por-pagar.model';

@Injectable({
  providedIn: 'root'
})
export class CuentasPorPagarService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/api/CuentasPorPagar`;

  getOrdenes(estado?: string, busqueda?: string, fechaDesde?: string, fechaHasta?: string): Observable<OrdenCompraInventario[]> {
    let params = new HttpParams();
    if (estado) params = params.set('estado', estado);
    if (busqueda) params = params.set('busqueda', busqueda);
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);

    return this.http.get<OrdenCompraInventario[]>(`${this.baseUrl}/ordenes`, { params });
  }

  getFacturas(estado?: string, busqueda?: string, fechaDesde?: string, fechaHasta?: string): Observable<OrdenCompraInventario[]> {
    return this.getOrdenes(estado, busqueda, fechaDesde, fechaHasta);
  }

  registrarPago(request: RegistrarPagoRequest): Observable<PagoProveedor> {
    return this.http.post<PagoProveedor>(`${this.baseUrl}/registrar-pago`, request);
  }

  getResumenProveedores(
    busqueda?: string,
    fechaDesde?: string,
    fechaHasta?: string
  ): Observable<ProveedorCxpAgrupado[]> {
    let params = new HttpParams();
    if (busqueda?.trim()) params = params.set('busqueda', busqueda.trim());
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);
    return this.http.get<ProveedorCxpAgrupado[]>(`${this.baseUrl}/resumen-proveedores`, { params });
  }

  registrarPagoAgrupado(request: RegistrarPagoAgrupadoProveedorRequest): Observable<LotePagoProveedor> {
    return this.http.post<LotePagoProveedor>(`${this.baseUrl}/registrar-pago-agrupado`, request);
  }

  getHistorialPagos(busqueda?: string, fechaDesde?: string, fechaHasta?: string): Observable<PagoProveedor[]> {
    let params = new HttpParams();
    if (busqueda) params = params.set('busqueda', busqueda);
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);

    return this.http.get<PagoProveedor[]>(`${this.baseUrl}/historial-pagos`, { params });
  }

  getOrdenesAnuladas(busqueda?: string, fechaDesde?: string, fechaHasta?: string): Observable<OrdenCompraInventario[]> {
    let params = new HttpParams();
    if (busqueda) params = params.set('busqueda', busqueda);
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);

    return this.http.get<OrdenCompraInventario[]>(`${this.baseUrl}/ordenes-anuladas`, { params });
  }

  anularOrden(id: string, motivo: string): Observable<OrdenCompraInventario> {
    return this.http.post<OrdenCompraInventario>(`${this.baseUrl}/ordenes/${id}/anular`, { motivo });
  }

  restaurarOrden(id: string): Observable<OrdenCompraInventario> {
    return this.http.post<OrdenCompraInventario>(`${this.baseUrl}/ordenes/${id}/restaurar`, {});
  }

  modificarProveedor(id: string, nuevoProveedorId: string, motivo?: string): Observable<any> {
    return this.http.put(`${this.baseUrl}/ordenes/${id}/proveedor`, { nuevoProveedorId, motivo });
  }

  exportarExcel(estado?: string, busqueda?: string, fechaDesde?: string, fechaHasta?: string, soloAnuladas?: boolean): Observable<Blob> {
    let params = new HttpParams();
    if (estado) params = params.set('estado', estado);
    if (busqueda) params = params.set('busqueda', busqueda);
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);
    if (soloAnuladas) params = params.set('soloAnuladas', 'true');
    return this.http.get(`${this.baseUrl}/exportar-excel`, { params, responseType: 'blob' });
  }
}
