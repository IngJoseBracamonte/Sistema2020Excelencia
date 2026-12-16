import { Injectable, inject, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, of, catchError, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Insumo, CategoriaInsumo, ServicioInsumoReceta, CreateInsumo, UpdateInsumo, PerformClosing, CreateRecipe, RecordPurchase, PrincipioActivo, DescarteRequest, Proveedor, TransferenciaReposicionItem, ProcesarReposicionRequest } from '../models/inventory.model';

@Injectable({ providedIn: 'root' })
export class InventoryService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/inventory`;
  private reposicionUrl = `${environment.apiUrl}/api/Inventario/Reposicion`;

  public reposicionesHistorial = signal<TransferenciaReposicionItem[]>([]);

  getInsumos(excludeHidden?: boolean, search?: string, sedeId?: string, categoriaInsumoId?: string): Observable<Insumo[]> {
    let params: any = {};
    if (excludeHidden !== undefined) {
      params.excludeHidden = excludeHidden.toString();
    }
    if (search) {
      params.search = search;
    }
    if (sedeId) {
      params.sedeId = sedeId;
    }
    if (categoriaInsumoId && categoriaInsumoId !== 'TODAS') {
      params.categoriaInsumoId = categoriaInsumoId;
    }
    return this.http.get<Insumo[]>(`${this.apiUrl}/insumos`, { params });
  }

  exportarReporteInventario(
    formato: 'excel' | 'pdf',
    filtros?: { sedeId?: string; categoriaInsumoId?: string; soloConExistencia?: boolean; soloDiferentesDeCero?: boolean; search?: string }
  ): Observable<Blob> {
    let params = new HttpParams().set('formato', formato);
    if (filtros?.sedeId && filtros.sedeId !== 'TODAS') params = params.set('sedeId', filtros.sedeId);
    if (filtros?.categoriaInsumoId && filtros.categoriaInsumoId !== 'TODAS') params = params.set('categoriaInsumoId', filtros.categoriaInsumoId);
    if (filtros?.soloConExistencia) params = params.set('soloConExistencia', 'true');
    if (filtros?.soloDiferentesDeCero) params = params.set('soloDiferentesDeCero', 'true');
    if (filtros?.search?.trim()) params = params.set('search', filtros.search.trim());
    return this.http.get(`${this.apiUrl}/reporte/exportar`, { params, responseType: 'blob' });
  }

  getInsumoById(id: string): Observable<Insumo> {
    return this.http.get<Insumo>(`${this.apiUrl}/insumos/${id}`);
  }

  getStockPorSede(sedeId: string): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/stock-por-sede`, { params: { sedeId } });
  }

  getStockSedeById(sedeId: string): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/stock-sede/${sedeId}`);
  }

  getStockConsolidado(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/stock-consolidado`);
  }

  createInsumo(dto: CreateInsumo): Observable<Insumo> {
    return this.http.post<Insumo>(`${this.apiUrl}/insumos`, dto);
  }

  updateInsumo(id: string, dto: UpdateInsumo): Observable<Insumo> {
    return this.http.put<Insumo>(`${this.apiUrl}/insumos/${id}`, dto);
  }

  deleteInsumo(id: string): Observable<any> {
    return this.http.delete<any>(`${this.apiUrl}/insumos/${id}`);
  }

  restoreInsumo(id: string): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/insumos/${id}/restaurar`, {});
  }

  // --- Categorías de Insumos ---

  getCategorias(): Observable<CategoriaInsumo[]> {
    return this.http.get<CategoriaInsumo[]>(`${this.apiUrl}/categorias`);
  }

  createCategoria(nombre: string, codigo?: string): Observable<CategoriaInsumo> {
    return this.http.post<CategoriaInsumo>(`${this.apiUrl}/categorias`, { nombre, codigo });
  }

  updateCategoria(id: string, nombre: string, codigo?: string, activo?: boolean): Observable<CategoriaInsumo> {
    return this.http.put<CategoriaInsumo>(`${this.apiUrl}/categorias/${id}`, { nombre, codigo, activo });
  }

  deleteCategoria(id: string): Observable<any> {
    return this.http.delete<any>(`${this.apiUrl}/categorias/${id}`);
  }

  // --- Principios Activos ---

  getPrincipiosActivos(): Observable<PrincipioActivo[]> {
    return this.http.get<PrincipioActivo[]>(`${this.apiUrl}/principios-activos`);
  }

  createPrincipioActivo(nombre: string): Observable<PrincipioActivo> {
    return this.http.post<PrincipioActivo>(`${this.apiUrl}/principios-activos`, { nombre });
  }

  vincularPrincipioActivo(insumoId: string, principioActivoId: string, concentracion: string): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/insumos/${insumoId}/principios-activos`, {
      principioActivoId,
      concentracion
    });
  }

  desvincularPrincipioActivo(insumoId: string, paId: string): Observable<any> {
    return this.http.delete<any>(`${this.apiUrl}/insumos/${insumoId}/principios-activos/${paId}`);
  }

  // --- Operaciones ---

  recordPurchase(dto: RecordPurchase): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/compras`, dto);
  }

  registrarDescarte(dto: DescarteRequest): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/descarte`, dto);
  }

  recordMovement(dto: any): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/movimiento`, dto);
  }

  enviarASubArea(dto: { insumoId: string; areaClinicaId?: string; nombreSubArea: string; cantidad: number; motivo: string }): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/envio-subarea`, dto);
  }

  getHistorialMovimientos(tipoMovimiento?: string, fechaDesde?: string, fechaHasta?: string, search?: string): Observable<any[]> {
    let params: any = {};
    if (tipoMovimiento) params.tipoMovimiento = tipoMovimiento;
    if (fechaDesde) params.fechaDesde = fechaDesde;
    if (fechaHasta) params.fechaHasta = fechaHasta;
    if (search) params.search = search;
    return this.http.get<any[]>(`${this.apiUrl}/movimientos`, { params });
  }

  getMovements(): Observable<any[]> {
    return this.getHistorialMovimientos();
  }

  getMotivosDescarte(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/motivos-descarte`).pipe(
      // Fallback defensivo si la BD no retorna registros aún
      catchError(() => of([
        { id: '10000000-0000-0000-0000-000000000101', codigo: 'VENC', nombre: 'Vencimiento / Caducidad' },
        { id: '10000000-0000-0000-0000-000000000102', codigo: 'DANO', nombre: 'Avería / Rotura / Daño Físico' },
        { id: '10000000-0000-0000-0000-000000000103', codigo: 'DETE', nombre: 'Deterioro / Contaminación' },
        { id: '10000000-0000-0000-0000-000000000104', codigo: 'AUDI', nombre: 'Ajuste de Auditoría' }
      ]))
    );
  }

  getTiposMovimiento(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/tipos-movimiento`).pipe(
      catchError(() => of([
        { id: 'ING', nombre: 'Ingreso / Compra Insumo' },
        { id: 'ENV', nombre: 'Envío Directo a Sub-Área' },
        { id: 'DES', nombre: 'Descarte / Baja de Inventario' },
        { id: 'AJU', nombre: 'Ajuste Kárdex Auditoría' }
      ]))
    );
  }

  getKardex(sedeId?: string, insumoId?: string, fechaDesde?: string, fechaHasta?: string): Observable<any> {
    let params: any = {};
    if (sedeId && sedeId !== 'TODAS') params.sedeId = sedeId;
    if (insumoId && insumoId !== 'TODOS') params.insumoId = insumoId;
    if (fechaDesde) params.fechaDesde = fechaDesde;
    if (fechaHasta) params.fechaHasta = fechaHasta;
    return this.http.get<any>(`${this.apiUrl}/kardex`, { params });
  }

  exportarKardexExcel(sedeId?: string, insumoId?: string, fechaDesde?: string, fechaHasta?: string): Observable<Blob> {
    let params = new HttpParams();
    if (sedeId && sedeId !== 'TODAS') params = params.set('sedeId', sedeId);
    if (insumoId && insumoId !== 'TODOS') params = params.set('insumoId', insumoId);
    if (fechaDesde) params = params.set('fechaDesde', fechaDesde);
    if (fechaHasta) params = params.set('fechaHasta', fechaHasta);
    return this.http.get(`${this.apiUrl}/kardex/exportar-excel`, { params, responseType: 'blob' });
  }

  performClosing(dto: PerformClosing): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/cierre`, dto);
  }

  getRecetas(): Observable<ServicioInsumoReceta[]> {
    return this.http.get<ServicioInsumoReceta[]>(`${this.apiUrl}/recetas`);
  }

  createOrUpdateRecipe(dto: CreateRecipe): Observable<any> {
    return this.http.post<any>(`${this.apiUrl}/recetas`, dto);
  }

  deleteRecipe(id: string): Observable<any> {
    return this.http.delete<any>(`${this.apiUrl}/recetas/${id}`);
  }

  getProveedores(q?: string): Observable<Proveedor[]> {
    let params: any = {};
    if (q) params.q = q;
    return this.http.get<Proveedor[]>(`${this.apiUrl}/proveedores`, { params });
  }

  createProveedor(dto: { rif: string; razonSocial: string; direccion?: string; telefono?: string; porcentajeRetencionIva?: number }): Observable<Proveedor> {
    return this.http.post<Proveedor>(`${this.apiUrl}/proveedores`, dto);
  }

  // --- Reposición e Intercambio de Insumos Multi-Sede ---

  procesarReposicion(req: ProcesarReposicionRequest): Observable<any> {
    return this.http.post<any>(`${this.reposicionUrl}`, req);
  }

  getReposicionesHistorial(params?: {
    sedeId?: string;
    insumoId?: string;
    fechaDesde?: string;
    fechaHasta?: string;
    motivo?: string;
  }): Observable<TransferenciaReposicionItem[]> {
    let httpParams = new HttpParams();
    if (params?.sedeId) httpParams = httpParams.set('sedeId', params.sedeId);
    if (params?.insumoId) httpParams = httpParams.set('insumoId', params.insumoId);
    if (params?.fechaDesde) httpParams = httpParams.set('fechaDesde', params.fechaDesde);
    if (params?.fechaHasta) httpParams = httpParams.set('fechaHasta', params.fechaHasta);
    if (params?.motivo) httpParams = httpParams.set('motivo', params.motivo);

    return this.http.get<TransferenciaReposicionItem[]>(`${this.reposicionUrl}/Historial`, { params: httpParams }).pipe(
      tap(items => this.reposicionesHistorial.set(items || []))
    );
  }
}

