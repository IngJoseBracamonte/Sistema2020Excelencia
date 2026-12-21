import { Injectable, inject, signal, computed } from '@angular/core';
import { FacturacionService, DetallePagoDto, SyncCarritoMasivoRequest, ResponsableIngreso } from './facturacion.service';
import { CatalogItem } from '../models/priced-item.model';
import { CurrencyIds } from '../models/currency.model';
import { SpecialtyService } from './specialty.service';
import { AppointmentsService, Doctor } from './appointments.service';
import { AuthService } from './auth.service';
import { CatalogService } from './catalog.service';
import { Observable, of } from 'rxjs';
import { tap, catchError, switchMap } from 'rxjs/operators';
import { toSignal, toObservable } from '@angular/core/rxjs-interop';
import { SettingsService } from './settings.service';
import { generateSecureUuid } from '../utils/secure-id';
import { resolverDetallesInformeServicio, esServicioInforme, esEstudioTecnico } from '../utils/servicio-informe.resolver';

/**
 * BillingFacadeService (Pachón Pro V7.0)
 * Implementa el patrón Facade y State Management con Signals.
 * Centraliza el estado de la facturación actual, desacoplando la lógica del componente.
 */
@Injectable({
  providedIn: 'root'
})
export class BillingFacadeService {
  private readonly facturacionService = inject(FacturacionService);
  private readonly authService = inject(AuthService);
  private readonly settingsService = inject(SettingsService);
  private readonly specialtyService = inject(SpecialtyService);
  private readonly appointmentsService = inject(AppointmentsService);
  private readonly catalogService = inject(CatalogService);

  // --- Estado Requerido (Signals) ---
  public carritoLocal = signal<any[]>([]);
  public serviciosEnBackend = signal<any[]>([]);
  public cuentaId = signal<string | null>(null);
  public pagos = signal<DetallePagoDto[]>([]);
  public tasaCambioDia = signal<number>(0);
  public currentSupervisorKey = signal<string | null>(null); // V1.0 Security Matrix

  // --- Búsqueda y Catálogo ---
  public searchTermServicio = signal<string>('');
  public selectedEspecialidad = signal<string | null>(null);
  public selectedMedicoId = signal<string | null>(null);
  public servicesCatalog = signal<CatalogItem[]>([]);
  public medicos = signal<any[]>([]);
  public especialidades = signal<string[]>([]);
  public especialidadesFull = signal<any[]>([]);
  public catalogMetodosPago = signal<any[]>([]);

  // --- Selectores (Computed Signals) ---
  public serviciosCargados = computed(() => {
    const mapItem = (s: any, i: number, isBackend: boolean) => {
      if (!s) return s;
      const proto = Object.getPrototypeOf(s) || Object.prototype;
      const copy = Object.create(proto);
      return Object.assign(copy, s, { _index: i, _isBackend: isBackend });
    };
    return [
      ...this.serviciosEnBackend().map((s, i) => mapItem(s, i, true)),
      ...this.carritoLocal().map((s, i) => mapItem(s, i, false))
    ];
  });
  
  public totalCargadoUSD = computed(() => {
    return this.serviciosCargados().reduce((acc: number, curr: any) => {
      // Normalización en tiempo real (Pachón Pro V11.2)
      const precioUsd = curr.precioUsd ?? curr.PrecioUsd;
      const tasa = this.tasaCambioDia() || 1; // Guard: Nunca dividir por 0
      const raw = precioUsd ?? (curr.esLegacy ? (curr.precio / tasa) : 0);
      const normalized = Number.isFinite(raw) ? raw : 0;
      return acc + normalized;
    }, 0);
  });

  public totalCargadoBS = computed(() => {
    return this.totalCargadoUSD() * this.tasaCambioDia();
  });

  public totalFacturadoUSD = computed(() => 
    this.pagos().reduce((acc, curr) => acc + curr.equivalenteAbonadoBase, 0)
  );

  public medicosFiltrados = toSignal(
    toObservable(this.selectedEspecialidad).pipe(
      switchMap((esp: string | null) => esp ? this.appointmentsService.getDoctorsBySpecialty(esp) : of([] as Doctor[]))
    ), { initialValue: [] as Doctor[] }
  );

  public serviciosFiltrados = computed(() => {
    let filtered = this.servicesCatalog().filter(s => s.activo !== false);
    const term = (this.searchTermServicio() || '').toLowerCase().trim();
    const esp = this.selectedEspecialidad();

    if (!term && esp) {
      const searchKey = this.getSearchKey(esp);
      filtered = filtered.filter(s =>
        (s.descripcion || '').toUpperCase().includes(searchKey) ||
        (s.tipo || '').toUpperCase().includes(searchKey)
      );
    }

    if (term) {
      filtered = filtered.filter(s =>
        (s.descripcion || '').toLowerCase().includes(term) ||
        (s.tipo || '').toLowerCase().includes(term) ||
        (s.id || '').toLowerCase().includes(term)
      );
    }

    return filtered;
  });

  private getSearchKey(esp: string): string {
    const cleanEsp = esp.trim().toUpperCase();
    return cleanEsp.length > 5 ? cleanEsp.substring(0, cleanEsp.length - 5) : cleanEsp;
  }

  public saldoPendienteUSD = computed(() => {
    const diff = this.totalCargadoUSD() - this.totalFacturadoUSD();
    return diff <= 0.005 ? 0 : Math.max(0, diff);
  });

  constructor() {
    // Sincronizar tasa de cambio global
    this.settingsService.tasa$.subscribe(tasa => this.tasaCambioDia.set(tasa));
    this.loadPaymentCatalog();
  }

  public loadPaymentCatalog() {
    this.catalogService.getPaymentMethods().subscribe({
      next: (res) => {
        const mapped = res.map(x => ({
          id: x.id,
          name: x.nombre || x.name,
          value: x.valor || x.value,
          grupoMoneda: x.grupoMoneda,
          isUSD: x.esBaseUsd ?? (x.grupoMoneda === CurrencyIds.USD || x.isUSD),
          isVuelto: x.esVuelto || x.isVuelto,
          monedaCodigo: x.monedaCodigo || (x.grupoMoneda === CurrencyIds.USD ? 'USD' : 'VES'),
          monedaSimbolo: x.monedaSimbolo || (x.grupoMoneda === CurrencyIds.USD ? '$' : 'Bs.'),
          monedaNombre: x.monedaNombre,
          esBaseUsd: x.esBaseUsd ?? (x.grupoMoneda === CurrencyIds.USD),
          orden: x.orden,
          activo: x.activo
        }));
        this.catalogMetodosPago.set(mapped.filter(x => !x.isVuelto));
      },
      error: (err) => {
        console.error('[BillingFacade] Error al cargar métodos de pago:', err?.status, err?.message);
      }
    });
  }

  /**
   * Recarga el catálogo de métodos de pago si está vacío.
   * Útil para componentes que necesitan asegurar que los métodos estén disponibles.
   */
  public reloadPaymentCatalogIfEmpty() {
    if (this.catalogMetodosPago().length === 0) {
      this.loadPaymentCatalog();
    }
  }

  public isMethodBs(methodName: string): boolean {
    const method = this.catalogMetodosPago().find(m => m.value === methodName || m.name === methodName);
    if (method) return method.grupoMoneda === CurrencyIds.VES || method.monedaCodigo === 'VES' || !method.isUSD;
    return false;
  }

  public getMethodSymbol(methodName: string): string {
    const method = this.catalogMetodosPago().find(m => m.value === methodName || m.name === methodName);
    return method?.monedaSimbolo || (this.isMethodBs(methodName) ? 'Bs.' : '$');
  }

  // --- Acciones de Negocio ---

  public addServiceToLocalCart(service: CatalogItem, extraData: any = {}) {
    this.carritoLocal.update(prev => [...prev, { ...service, ...extraData }]);
  }

  public removeService(index: number, isBackend: boolean) {
    if (isBackend) {
      const item = this.serviciosEnBackend()[index];
      if (this.cuentaId() && item?.detalleId) {
        return this.facturacionService.quitarServicio(
          this.cuentaId()!,
          item.detalleId,
          item.medicoId,
          item.hora
        ).pipe(
          tap(() => {
            const removedDetalleId = item.detalleId;
            const removedParentId = item.detallePadreId;
            this.serviciosEnBackend.update(prev =>
              prev
                .filter((curr, i) => i !== index && (!removedDetalleId || curr.detallePadreId !== removedDetalleId))
                .map(curr => {
                  if (removedParentId && curr.detalleId === removedParentId) {
                    return new CatalogItem({ ...curr, requiereInforme: false });
                  }
                  return curr;
                })
            );
          })
        );
      }
    } else {
      const item = this.carritoLocal()[index];
      // Si es una consulta local con reserva temporal previa, liberarla en el backend
      if (item?.medicoId && item?.horaCita) {
        this.facturacionService.liberarTurno(item.medicoId, item.horaCita).subscribe();
      }
      const removedClientId = item?.clientItemId;
      const removedParentClientId = item?.parentClientItemId;
      this.carritoLocal.update(prev =>
        prev
          .filter((curr, i) => i !== index && (!removedClientId || curr.parentClientItemId !== removedClientId))
          .map(curr => {
            if (removedParentClientId && curr.clientItemId === removedParentClientId) {
              return new CatalogItem({ ...curr, requiereInforme: false });
            }
            return curr;
          })
      );
    }
    return of(null);
  }

  public addPago(pago: DetallePagoDto) {
    this.pagos.update(prev => [...prev, { ...pago }]);
  }

  public removePago(index: number) {
    this.pagos.update(prev => prev.filter((_, i) => i !== index));
  }

  public clearAll() {
    this.carritoLocal.set([]);
    this.serviciosEnBackend.set([]);
    this.pagos.set([]);
    this.cuentaId.set(null);
    this.currentSupervisorKey.set(null);
  }

  public loadOpenAccountForPatient(pacienteId: string, tipoIngreso: string): Observable<any> {
    return this.facturacionService.getOpenAccount(pacienteId, tipoIngreso).pipe(
      tap((cuenta: any) => {
        if (cuenta) {
          this.cuentaId.set(cuenta.id);
          const mappedItems = (cuenta.detalles || []).map((d: any) => {
            return new CatalogItem({
              id: d.servicioId,
              codigo: '',
              descripcion: d.descripcion,
              precio: d.precio,
              precioUsd: d.precio,
              precioBs: d.precio * this.tasaCambioDia(),
              honorarioUsd: d.honorario,
              honorarioBase: d.honorario,
              tipo: d.tipoServicio,
              medicoId: d.medicoResponsableId || undefined,
              medicoNombre: d.medicoNombre || undefined,
              detalleId: d.id,
              hora: d.fechaCarga,
              esLegacy: false
            });
          });
          this.serviciosEnBackend.set(mappedItems);
        } else {
          this.cuentaId.set(null);
          this.serviciosEnBackend.set([]);
        }
      }),
      catchError(err => {
        console.error('[BillingFacade] Error loading open account:', err);
        this.cuentaId.set(null);
        this.serviciosEnBackend.set([]);
        throw err;
      })
    );
  }

  public resetCart() {
    this.clearAll();
    this.searchTermServicio.set('');
    this.selectedEspecialidad.set(null);
    this.selectedMedicoId.set(null);
  }

   /**
   * Sincroniza el carrito local con el backend mediante una única transacción atómica (V11.1 Guid)
   */
  public syncCartWithBackend(
    pacienteId: string,
    tipoIngreso: string,
    usuarioCarga?: string,
    convenioId?: number | null,
    idPacienteLegacy?: number,
    responsable?: ResponsableIngreso | null
  ): Observable<any> {
    const items: any[] = [...this.carritoLocal()];
    if (items.length === 0) return of(null);

    const user = usuarioCarga || this.authService.currentUser()?.username || '';

    const informeItems = items.filter(it => esServicioInforme(it));
    const hasInformeInCart = informeItems.length > 0;
    const informeItem = informeItems[0];

    // Identificar vínculos explícitos 1-a-1 (parentClientItemId -> clientItemId)
    const linkedParentClientIds = new Set<string>(
      informeItems
        .map(inf => inf.parentClientItemId)
        .filter((pid): pid is string => !!pid)
    );
    const unlinkedInformeCount = informeItems.filter(inf => !inf.parentClientItemId && !inf.detallePadreId).length;

    // Emparejar 1 a 1 los informes SIN vínculo explícito solo con estudios que no tengan ya vínculo explícito
    const imagingIndices = unlinkedInformeCount > 0
      ? items
          .map((item, idx) => ({ item, idx }))
          .filter(({ item }) =>
            !esServicioInforme(item)
            && esEstudioTecnico(item.tipoServicioId, item.servicioInformeId)
            && !(item.clientItemId && linkedParentClientIds.has(item.clientItemId))
            && item.requiereInforme !== false
          )
          .sort((a, b) => {
            const aPrio = a.item.requiereInforme === true ? 0 : 1;
            const bPrio = b.item.requiereInforme === true ? 0 : 1;
            return aPrio !== bPrio ? aPrio - bPrio : b.idx - a.idx;
          })
          .slice(0, unlinkedInformeCount)
          .map(({ idx }) => idx)
      : [];
    const assignedInformeSet = new Set<number>(imagingIndices);

    const payload: SyncCarritoMasivoRequest = {
      pacienteId,
      cuentaId: this.cuentaId() || undefined,
      idPacienteLegacy,
      tipoIngreso,
      usuarioCarga: user,
      convenioId: convenioId || undefined,
      supervisorKey: this.currentSupervisorKey() || undefined,
      responsable: responsable || undefined,
      items: items.map((s, idx) => {
        // Motor de Normalización USD-First (V11.2)
        // Si el item viene del legado y solo tiene precio en Bs, se divide por la tasa
        const precioBaseUsd = s.precioUsd || s.PrecioUsd;
        const tasa = this.tasaCambioDia() || 1; // Guard: Nunca dividir por 0
        const rawPrice = precioBaseUsd || (s.esLegacy ? (s.precio / tasa) : s.precio);
        // Sanitización anti-NaN/Infinity: si el resultado no es un número finito, usar 0
        const normalizedPrice = Number.isFinite(rawPrice) ? rawPrice : 0;

        const { isImaging, reqInforme, interprete } = resolverDetallesInformeServicio(s, informeItem?.medicoId || s.medicoId, hasInformeInCart);
        const explicitlyLinked = !!(s.clientItemId && linkedParentClientIds.has(s.clientItemId));
        const resolvedReqInf = isImaging
          ? (explicitlyLinked || assignedInformeSet.has(idx) || s.requiereInforme === true)
          : (s.requiereInforme ?? reqInforme);
        const linkedInforme = explicitlyLinked
          ? informeItems.find(inf => inf.parentClientItemId === s.clientItemId)
          : undefined;
        const resolvedInterprete = s.medicoInterpreteId || linkedInforme?.medicoId || (resolvedReqInf && informeItem?.medicoId ? informeItem.medicoId : interprete);

        return {
          clientItemId: s.clientItemId || undefined,
          parentClientItemId: s.parentClientItemId || undefined,
          detallePadreId: s.detallePadreId || undefined,
          servicioId: s.id,
          descripcion: s.descripcion,
          precio: normalizedPrice,
          honorario: isImaging && !esServicioInforme(s) ? 0 : (Number.isFinite(s.honorarioUsd || s.HonorarioUsd || 0) ? (s.honorarioUsd || s.HonorarioUsd || 0) : 0),
          cantidad: 1,
          tipoServicio: s.tipo,
          medicoId: s.medicoId || undefined,
          horaCita: (s.horaCita || s.hora) || undefined,
          comentario: s.comentario || undefined,
          requiereInforme: resolvedReqInf,
          medicoInterpreteId: resolvedInterprete
        };
      })
    };
    
    const idempotencyKey = generateSecureUuid();

    return this.facturacionService.syncBulk(payload, idempotencyKey).pipe(
      tap((res: any) => {
        this.cuentaId.set(res.cuentaId);
        
        // Mover items al estado persistido con sus respectivos DetalleId 1-a-1 (soporta múltiples RX idénticos)
        this.serviciosEnBackend.update(prev => [
          ...prev, 
          ...items.map((s, idx) => {
            const syncInfo = (s.clientItemId ? res.detalles?.find((d: any) => d.clientItemId === s.clientItemId) : null)
              || res.detalles?.[idx]
              || res.detalles?.find((d: any) => d.servicioId === s.id);
            return new CatalogItem({
              ...s,
              detalleId: syncInfo?.detalleId,
              detallePadreId: syncInfo?.detallePadreId ?? s.detallePadreId,
              precioBs: s.precioBs || s.PrecioBs,
              precioUsd: s.precioUsd || s.PrecioUsd
            });
          })
        ]);
        
        this.carritoLocal.set([]);
      }),
      catchError(err => {
        console.error('Error en sincronización masiva:', err);
        throw err;
      })
    );
  }

}
