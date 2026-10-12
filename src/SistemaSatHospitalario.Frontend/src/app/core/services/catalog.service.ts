import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CatalogItem } from '../models/priced-item.model';
export { CatalogItem };

@Injectable({
  providedIn: 'root'
})
export class CatalogService {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/Catalog`;

  getUnifiedCatalog(convenioId?: number | null, incluirInactivos: boolean = true): Observable<CatalogItem[]> {
    let url = `${this.apiUrl}/unified?incluirInactivos=${incluirInactivos}`;
    if (convenioId) {
      url += `&convenioId=${convenioId}`;
    }
    return this.http.get<any[]>(url).pipe(
      map(items => items.map(i => new CatalogItem(i)))
    );
  }

  getItems(incluirInactivos: boolean = true): Observable<CatalogItem[]> {
    return this.getUnifiedCatalog(null, incluirInactivos);
  }

  getItemById(id: string): Observable<CatalogItem> {
    return this.http.get<any>(`${this.apiUrl}/${encodeURIComponent(id)}`).pipe(
      map(i => new CatalogItem(i))
    );
  }

  getPaymentMethods(soloActivos: boolean = true): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiUrl}/payment-methods?soloActivos=${soloActivos}`);
  }

  createPaymentMethod(command: any): Observable<string> {
    return this.http.post<string>(`${this.apiUrl}/payment-method`, command);
  }

  updatePaymentMethod(command: any): Observable<boolean> {
    return this.http.put<boolean>(`${this.apiUrl}/payment-method`, command);
  }

  deletePaymentMethod(id: string): Observable<boolean> {
    return this.http.delete<boolean>(`${this.apiUrl}/payment-method/${id}`);
  }

  createItem(item: Partial<CatalogItem>): Observable<string> {
    return this.http.post<string>(this.apiUrl, {
      descripcion: item.descripcion,
      codigo: item.codigo,
      precioUsd: item.precioUsd ?? item.precioBaseUsd,
      tipo: item.tipo,
      tipoServicioId: item.tipoServicioId,
      honorarioBase: item.honorarioBase ?? 0,
      requiereInventario: item.requiereInventario ?? true,
      servicioInformeId: item.servicioInformeId,
      esServicioInforme: item.esServicioInforme ?? false,
      sugerenciasIds: item.sugerenciasIds ?? [],
      honorariosMedicos: item.honorariosMedicos ?? [],
      activo: item.activo ?? true,
      mostrarEnCompromiso: item.mostrarEnCompromiso ?? false,
      requiereContraste: item.requiereContraste ?? false,
      protocoloTecnico: item.protocoloTecnico ?? '',
      recetaInsumos: item.recetaInsumos ?? []
    });
  }

  updateItem(id: string, item: Partial<CatalogItem>): Observable<boolean> {
    return this.http.put<boolean>(this.apiUrl, {
      id,
      descripcion: item.descripcion,
      codigo: item.codigo,
      precioUsd: item.precioUsd ?? item.precioBaseUsd,
      tipo: item.tipo,
      tipoServicioId: item.tipoServicioId,
      honorarioBase: item.honorarioBase ?? 0,
      requiereInventario: item.requiereInventario ?? true,
      servicioInformeId: item.servicioInformeId,
      esServicioInforme: item.esServicioInforme ?? false,
      sugerenciasIds: item.sugerenciasIds ?? [],
      honorariosMedicos: item.honorariosMedicos ?? [],
      activo: item.activo ?? true,
      mostrarEnCompromiso: item.mostrarEnCompromiso ?? false,
      requiereContraste: item.requiereContraste ?? false,
      protocoloTecnico: item.protocoloTecnico ?? '',
      recetaInsumos: item.recetaInsumos ?? []
    });
  }

  deleteItem(id: string): Observable<boolean> {
    return this.http.delete<boolean>(`${this.apiUrl}/${id}`);
  }

  reactivateItem(id: string): Observable<boolean> {
    return this.http.patch<boolean>(`${this.apiUrl}/${id}/reactivate`, {});
  }
}
