import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OrdenCompraInventario, PagoProveedor, RegistrarPagoRequest, TrazabilidadOrdenCompra } from '../models/cuentas-por-pagar.model';
import { generateSecureUuid } from '../utils/secure-id';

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

  registrarPago(request: RegistrarPagoRequest, idempotencyKey?: string): Observable<PagoProveedor> {
    const key = idempotencyKey?.trim() || generateSecureUuid();
    const headers = new HttpHeaders()
      .set('X-Idempotency-Key', key)
      .set('Idempotency-Key', key);
    return this.http.post<PagoProveedor>(`${this.baseUrl}/registrar-pago`, { ...request, idempotencyKey: key }, { headers });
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

  getEntradasInventario(ordenId: string): Observable<TrazabilidadOrdenCompra> {
    return this.http.get<TrazabilidadOrdenCompra>(`${this.baseUrl}/ordenes/${ordenId}/entradas-inventario`);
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
