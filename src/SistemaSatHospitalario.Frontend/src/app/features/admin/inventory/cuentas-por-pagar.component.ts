import { Component, inject, OnInit, OnDestroy, signal, computed } from '@angular/core';
import { CommonModule, DecimalPipe, DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { InventoryService } from '../../../core/services/inventory.service';
import { Proveedor } from '../../../core/models/inventory.model';
import {
  OrdenCompraInventario,
  PagoProveedor,
  CatalogoMetodoPagoDto,
  ProveedorCxpAgrupado,
  LotePagoProveedor,
  MONEDA_USD_ID,
  MONEDA_BS_ID
} from '../../../core/models/cuentas-por-pagar.model';
import { LucideAngularModule, Trash2, AlertCircle, X, Building2, Info, FileSpreadsheet, RefreshCcw, Layers, CheckCircle2, Clock } from 'lucide-angular';
import { triggerFileDownload } from '../../../core/utils/file-download.util';
import { ModalPagoProveedorComponent } from '../../../shared/components/modal-pago-proveedor/modal-pago-proveedor.component';
import { ModalPagoAgrupadoProveedorComponent } from '../../../shared/components/modal-pago-agrupado-proveedor/modal-pago-agrupado-proveedor.component';
import { ModalModificarProveedorComponent } from '../../../shared/components/modal-modificar-proveedor/modal-modificar-proveedor.component';
import { ModalAnularOrdenCompraComponent } from '../../../shared/components/modal-anular-orden-compra/modal-anular-orden-compra.component';

@Component({
  selector: 'app-cuentas-por-pagar',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe, DatePipe, LucideAngularModule, ModalPagoProveedorComponent, ModalPagoAgrupadoProveedorComponent, ModalModificarProveedorComponent, ModalAnularOrdenCompraComponent],
  templateUrl: './cuentas-por-pagar.component.html'
})
export class CuentasPorPagarComponent implements OnInit, OnDestroy {
  private readonly cuentasService = inject(CuentasPorPagarService);
  private readonly settingsService = inject(SettingsService);
  private readonly catalogService = inject(CatalogService);
  private readonly inventoryService = inject(InventoryService);
  private tasaSubscription?: Subscription;

  // Estado Principal
  public activeTab = signal<'ordenes' | 'proveedores' | 'historial'>('ordenes');
  public ordenes = signal<OrdenCompraInventario[]>([]);
  public resumenProveedores = signal<ProveedorCxpAgrupado[]>([]);
  public expandedProveedorId = signal<string | null>(null);
  public historialPagos = signal<PagoProveedor[]>([]);
  public proveedoresList = signal<Proveedor[]>([]);
  public isLoading = signal<boolean>(false);
  public selectedOrderIdsForBatch = signal<string[]>([]);
  public showBatchPaymentModal = signal<boolean>(false);
  public batchProveedorSeleccionado = signal<ProveedorCxpAgrupado | null>(null);
  public batchOrdenesPreseleccionadas = signal<string[] | null>(null);
  public batchSuccessMessage = signal<string | null>(null);

  // Catálogo de Métodos de Pago DB-Driven
  public metodosPago = signal<CatalogoMetodoPagoDto[]>([]);

  // Filtros
  public estadoFilter = signal<'PorPagar' | 'Pagado' | 'Todos'>('PorPagar');
  public searchQuery = signal<string>('');
  public fechaDesdeFilter = signal<string>('');
  public fechaHastaFilter = signal<string>('');

  // Tasa de Cambio
  public tasaOficial = signal<number>(50.00);

  // Modal de Pago / Abono
  public showPaymentModal = signal<boolean>(false);
  public selectedOrden = signal<OrdenCompraInventario | null>(null);

  // Modal de Anulación (Soft Delete - Borrar)
  public showAnularOrdenModal = signal<boolean>(false);
  public ordenParaAnular = signal<OrdenCompraInventario | null>(null);
  public motivoAnulacionInput = signal<string>('');
  public isAnulandoOrden = signal<boolean>(false);
  public anularOrdenErrorMessage = signal<string | null>(null);

  // Modal de Modificación de Proveedor (Corrección con Auditoría)
  public showModificarProveedorModal = signal<boolean>(false);
  public ordenParaModificarProveedor = signal<OrdenCompraInventario | null>(null);
  public nuevoProveedorIdSeleccionado = signal<string>('');
  public motivoModificacionProveedorInput = signal<string>('');
  public isModificandoProveedor = signal<boolean>(false);
  public modificarProveedorErrorMessage = signal<string | null>(null);
  public isExportingExcel = signal<boolean>(false);
  public exportErrorMessage = signal<string | null>(null);

  readonly icons = {
    Trash2,
    AlertCircle,
    Building2,
    Info,
    X,
    FileSpreadsheet,
    RefreshCcw,
    Layers,
    CheckCircle2,
    Clock
  };

  public readonly batchSelectionProveedorId = computed(() => {
    const ids = new Set(this.selectedOrderIdsForBatch());
    if (ids.size === 0) return null;
    const first = this.ordenes().find((o) => ids.has(o.id));
    return first?.proveedorId ?? null;
  });

  public readonly batchSelectionTotalUSD = computed(() => {
    const ids = new Set(this.selectedOrderIdsForBatch());
    const sum = this.ordenes()
      .filter((o) => ids.has(o.id))
      .reduce((acc, o) => acc + o.saldoPendienteUSD, 0);
    return Math.round(sum * 100) / 100;
  });

  public readonly batchSelectionTotalBs = computed(() =>
    Math.round(this.batchSelectionTotalUSD() * this.tasaOficial() * 100) / 100
  );

  public readonly batchSelectionProveedorNombre = computed(() => {
    const ids = new Set(this.selectedOrderIdsForBatch());
    const first = this.ordenes().find((o) => ids.has(o.id));
    return first?.proveedorNombre ?? '';
  });

  public totalPorPagarUSD = computed(() => {
    if (this.activeTab() === 'proveedores') {
      return this.resumenProveedores().reduce((acc, g) => acc + g.saldoPendienteTotalUSD, 0);
    }
    return this.ordenes()
      .filter((o) => !o.anulada && o.estado === 'PorPagar')
      .reduce((acc, o) => acc + o.saldoPendienteUSD, 0);
  });

  public totalPagadoUSD = computed(() => 
    this.ordenes().filter(o => !o.anulada && o.estado !== 'Anulada').reduce((acc, o) => acc + o.totalAbonadoUSD, 0)
  );

  ngOnInit(): void {
    this.tasaSubscription = this.settingsService.tasa$.subscribe(val => {
      if (val > 0) {
        this.tasaOficial.set(val);
      }
    });

    this.cargarMetodosPagoDb();
    this.cargarProveedores();
    this.cargarDatos();
  }

  cargarProveedores(): void {
    this.inventoryService.getProveedores().subscribe({
      next: (res) => this.proveedoresList.set(res || []),
      error: (err) => console.error('Error al cargar proveedores en CxP:', err)
    });
  }

  cargarMetodosPagoDb(): void {
    this.catalogService.getPaymentMethods().subscribe({
      next: (res: any[]) => {
        const mapped: CatalogoMetodoPagoDto[] = (res || []).map(x => ({
          id: String(x.id || x.valor || x.value || x.nombre),
          nombre: x.nombre || x.name || x.valor,
          monedaId: (x.esUSD === false || x.isUSD === false || x.grupoMoneda === 2 || x.grupoMoneda === 'VES') ? MONEDA_BS_ID : MONEDA_USD_ID,
          activo: x.activo ?? true
        })).filter(m => m.activo);

        this.metodosPago.set(mapped);
      },
      error: () => {
        const defaultMethods: CatalogoMetodoPagoDto[] = [
          { id: '1', nombre: 'EFECTIVO USD ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '2', nombre: 'ZELLE ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '3', nombre: 'TRANSFERENCIA USD ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '4', nombre: 'PAGO MÓVIL (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '5', nombre: 'TRANSFERENCIA (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '6', nombre: 'EFECTIVO (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '7', nombre: 'PUNTO DE VENTA (Bs.)', monedaId: MONEDA_BS_ID, activo: true }
        ];
        this.metodosPago.set(defaultMethods);
      }
    });
  }

  cargarDatos(): void {
    this.isLoading.set(true);
    const tab = this.activeTab();
    if (tab === 'ordenes') {
      this.cuentasService.getOrdenes(
        this.estadoFilter(),
        this.searchQuery(),
        this.fechaDesdeFilter(),
        this.fechaHastaFilter()
      ).subscribe({
        next: (data) => {
          this.ordenes.set(data || []);
          this.selectedOrderIdsForBatch.set([]);
          this.isLoading.set(false);
        },
        error: () => {
          this.ordenes.set([]);
          this.selectedOrderIdsForBatch.set([]);
          this.isLoading.set(false);
        }
      });
    } else if (tab === 'proveedores') {
      this.cuentasService.getResumenProveedores(
        this.searchQuery(),
        this.fechaDesdeFilter(),
        this.fechaHastaFilter()
      ).subscribe({
        next: (data) => {
          this.resumenProveedores.set(data || []);
          this.isLoading.set(false);
        },
        error: () => {
          this.resumenProveedores.set([]);
          this.isLoading.set(false);
        }
      });
    } else {
      this.cuentasService.getHistorialPagos(
        this.searchQuery(),
        this.fechaDesdeFilter(),
        this.fechaHastaFilter()
      ).subscribe({
        next: (data) => {
          this.historialPagos.set(data || []);
          this.isLoading.set(false);
        },
        error: () => {
          this.historialPagos.set([]);
          this.isLoading.set(false);
        }
      });
    }
  }

  setTab(tab: 'ordenes' | 'proveedores' | 'historial'): void {
    this.activeTab.set(tab);
    this.cargarDatos();
  }

  toggleExpandProveedor(proveedorId: string): void {
    this.expandedProveedorId.update((curr) => (curr === proveedorId ? null : proveedorId));
  }

  canSelectOrderForBatch(orden: OrdenCompraInventario): boolean {
    if (orden.anulada || orden.estado !== 'PorPagar' || orden.saldoPendienteUSD <= 0.005 || !orden.proveedorId) {
      return false;
    }
    const provActivo = this.batchSelectionProveedorId();
    return provActivo === null || provActivo === orden.proveedorId;
  }

  isOrderSelectedForBatch(ordenId: string): boolean {
    return this.selectedOrderIdsForBatch().includes(ordenId);
  }

  toggleOrderBatchSelection(orden: OrdenCompraInventario): void {
    if (!this.canSelectOrderForBatch(orden) && !this.isOrderSelectedForBatch(orden.id)) {
      return;
    }
    const actuales = this.selectedOrderIdsForBatch();
    this.selectedOrderIdsForBatch.set(
      actuales.includes(orden.id)
        ? actuales.filter((id) => id !== orden.id)
        : [...actuales, orden.id]
    );
  }

  clearBatchSelection(): void {
    this.selectedOrderIdsForBatch.set([]);
  }

  openBatchPaymentForProveedor(proveedor: ProveedorCxpAgrupado, preselectedIds: string[] | null = null): void {
    this.batchProveedorSeleccionado.set(proveedor);
    this.batchOrdenesPreseleccionadas.set(preselectedIds);
    this.showBatchPaymentModal.set(true);
  }

  openBatchPaymentFromSelection(): void {
    const ids = this.selectedOrderIdsForBatch();
    if (!ids.length) return;

    const seleccionadas = this.ordenes()
      .filter((o) => ids.includes(o.id) && o.saldoPendienteUSD > 0.005)
      .sort(
        (a, b) =>
          new Date(a.fechaEmision).getTime() - new Date(b.fechaEmision).getTime() ||
          a.numeroFactura.localeCompare(b.numeroFactura)
      );

    if (!seleccionadas.length || !seleccionadas[0].proveedorId) return;

    const provId = seleccionadas[0].proveedorId;
    const pendientesProveedor = this.ordenes()
      .filter((o) => !o.anulada && o.estado === 'PorPagar' && o.proveedorId === provId && o.saldoPendienteUSD > 0.005);

    const resumenProv = this.resumenProveedores().find((r) => r.proveedorId === provId);
    const grupoSintetico: ProveedorCxpAgrupado = resumenProv ?? {
      proveedorId: provId,
      proveedorNombre: seleccionadas[0].proveedorNombre,
      proveedorRif: '',
      cantidadFacturasPendientes: pendientesProveedor.length,
      montoTotalFacturadoUSD: Math.round(pendientesProveedor.reduce((acc, f) => acc + f.montoTotalUSD, 0) * 100) / 100,
      totalAbonadoUSD: Math.round(pendientesProveedor.reduce((acc, f) => acc + f.totalAbonadoUSD, 0) * 100) / 100,
      saldoPendienteTotalUSD: Math.round(pendientesProveedor.reduce((acc, f) => acc + f.saldoPendienteUSD, 0) * 100) / 100,
      saldoPendienteTotalBs: Math.round(pendientesProveedor.reduce((acc, f) => acc + (f.saldoPendienteBs ?? 0), 0) * 100) / 100,
      fechaFacturaMasAntigua: pendientesProveedor[0]?.fechaEmision ?? null,
      facturasPendientes: pendientesProveedor
    };

    this.openBatchPaymentForProveedor(grupoSintetico, seleccionadas.map((s) => s.id));
  }

  closeBatchPaymentModal(): void {
    this.showBatchPaymentModal.set(false);
    this.batchProveedorSeleccionado.set(null);
    this.batchOrdenesPreseleccionadas.set(null);
  }

  onPagoAgrupadoRegistrado(lote: LotePagoProveedor): void {
    this.closeBatchPaymentModal();
    this.selectedOrderIdsForBatch.set([]);
    this.batchSuccessMessage.set(
      `Pago agrupado registrado por $ ${lote.montoTotalUSD.toFixed(2)} (Bs. ${lote.montoTotalBs.toFixed(2)}) aplicado a ${lote.facturasAplicadas.length} factura(s) de ${lote.proveedorNombre}.`
    );
    setTimeout(() => this.batchSuccessMessage.set(null), 6000);
    this.cargarDatos();
  }

  setEstadoFilter(estado: 'PorPagar' | 'Pagado' | 'Todos'): void {
    this.estadoFilter.set(estado);
    this.cargarDatos();
  }

  onSearchChange(val: string): void {
    this.searchQuery.set(val);
    this.cargarDatos();
  }

  openPaymentModal(orden: OrdenCompraInventario): void {
    this.selectedOrden.set(orden);
    this.showPaymentModal.set(true);
  }

  closePaymentModal(): void {
    this.showPaymentModal.set(false);
    this.selectedOrden.set(null);
  }

  onPagoRegistrado(): void {
    this.cargarDatos();
  }

  openAnularOrdenModal(orden: OrdenCompraInventario): void {
    this.ordenParaAnular.set(orden);
    this.motivoAnulacionInput.set('');
    this.anularOrdenErrorMessage.set(null);
    this.showAnularOrdenModal.set(true);
  }

  closeAnularOrdenModal(): void {
    this.showAnularOrdenModal.set(false);
    this.ordenParaAnular.set(null);
    this.motivoAnulacionInput.set('');
    this.anularOrdenErrorMessage.set(null);
  }

  confirmarAnularOrden(motivoFromModal?: string): void {
    const orden = this.ordenParaAnular();
    if (!orden) return;

    this.isAnulandoOrden.set(true);
    this.anularOrdenErrorMessage.set(null);
    const motivo = motivoFromModal || this.motivoAnulacionInput().trim() || 'Anulada por equivocación administrativa';

    this.cuentasService.anularOrden(orden.id, motivo).subscribe({
      next: () => {
        this.isAnulandoOrden.set(false);
        this.closeAnularOrdenModal();
        this.cargarDatos();
      },
      error: (err) => {
        this.isAnulandoOrden.set(false);
        this.anularOrdenErrorMessage.set(err.error?.message || 'Error al anular la orden de compra.');
      }
    });
  }

  openModificarProveedorModal(orden: OrdenCompraInventario): void {
    this.ordenParaModificarProveedor.set(orden);
    this.nuevoProveedorIdSeleccionado.set(orden.proveedorId || '');
    this.motivoModificacionProveedorInput.set('');
    this.modificarProveedorErrorMessage.set(null);
    this.showModificarProveedorModal.set(true);
  }

  closeModificarProveedorModal(): void {
    this.showModificarProveedorModal.set(false);
    this.ordenParaModificarProveedor.set(null);
    this.nuevoProveedorIdSeleccionado.set('');
    this.motivoModificacionProveedorInput.set('');
    this.modificarProveedorErrorMessage.set(null);
  }

  confirmarModificarProveedor(event?: { nuevoProveedorId: string; motivo: string }): void {
    const orden = this.ordenParaModificarProveedor();
    const nuevoProvId = event?.nuevoProveedorId || this.nuevoProveedorIdSeleccionado();
    if (!orden || !nuevoProvId) return;

    this.isModificandoProveedor.set(true);
    this.modificarProveedorErrorMessage.set(null);
    const motivo = event?.motivo || this.motivoModificacionProveedorInput().trim() || 'Corrección de proveedor por equivocación';

    this.cuentasService.modificarProveedor(orden.id, nuevoProvId, motivo).subscribe({
      next: () => {
        this.isModificandoProveedor.set(false);
        this.closeModificarProveedorModal();
        this.cargarDatos();
      },
      error: (err) => {
        this.isModificandoProveedor.set(false);
        this.modificarProveedorErrorMessage.set(err.error?.message || 'Error al modificar el proveedor.');
      }
    });
  }

  ngOnDestroy(): void {
    if (this.tasaSubscription) {
      this.tasaSubscription.unsubscribe();
    }
  }

  exportarExcel(): void {
    this.exportErrorMessage.set(null);
    this.isExportingExcel.set(true);
    this.cuentasService.exportarExcel(
      this.estadoFilter(),
      this.searchQuery(),
      this.fechaDesdeFilter(),
      this.fechaHastaFilter(),
      false
    ).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Cuentas_Por_Pagar_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        this.isExportingExcel.set(false);
      },
      error: () => {
        this.exportErrorMessage.set('Error al exportar el reporte de Cuentas por Pagar.');
        this.isExportingExcel.set(false);
      }
    });
  }
}
