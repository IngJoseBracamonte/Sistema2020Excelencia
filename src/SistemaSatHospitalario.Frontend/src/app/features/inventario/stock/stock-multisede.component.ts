import { Component, inject, signal, OnInit, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { InventoryService } from '../../../core/services/inventory.service';
import { ServerTimeService, toLocalDateInputValue } from '../../../core/services/server-time.service';
import { MultiSedeService, Sede } from '../../../core/services/multi-sede.service';
import { CategoriaInsumo } from '../../../core/models/inventory.model';
import { openBlobInNewTab, triggerFileDownload } from '../../../core/utils/file-download.util';
import { 
  LucideAngularModule, 
  Package, 
  Search, 
  Printer, 
  RefreshCcw, 
  Building, 
  CheckCircle, 
  AlertTriangle, 
  XCircle, 
  Filter, 
  Layers,
  FileSpreadsheet,
  AlertCircle,
  X
} from 'lucide-angular';

export interface StockSedeItem {
  insumoId: string;
  codigo: string;
  nombre: string;
  unidadMedidaBase: string;
  stockActual: number;
  stockMinimo?: number;
  stockMaximo?: number;
  reactivosCombinados?: string;
  sedeNombre?: string;
  categoria?: string;
  categoriaInsumoId?: string;
  servicioClinicoCodigo?: string;
}

@Component({
  selector: 'app-stock-multisede',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './stock-multisede.component.html'
})
export class StockMultisedeComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly multiSedeService = inject(MultiSedeService);
  private readonly serverTimeService = inject(ServerTimeService);
  private readonly initialBrowserDate = toLocalDateInputValue();

  public activeTab = signal<'stock' | 'kardex'>('stock');

  public sedes = signal<Sede[]>([]);
  public categorias = signal<CategoriaInsumo[]>([]);
  public insumosCatalog = signal<any[]>([]);
  public selectedSedeId = signal<string>('TODAS');
  public selectedCategoriaId = signal<string>('TODAS');
  public filtroStock = signal<'todos' | 'positivo' | 'diferente-de-cero'>('todos');
  public stockItems = signal<StockSedeItem[]>([]);
  public isLoading = signal<boolean>(false);
  public isExporting = signal<boolean>(false);
  public exportError = signal<string | null>(null);
  public readonly showPrintOptionsModal = signal<boolean>(false);
  public readonly pendingExportFormat = signal<'excel' | 'pdf'>('pdf');
  public searchTerm = signal<string>('');

  // Signals para Kárdex con Rango de Fechas
  public kardexSedeId = signal<string>('TODAS');
  public kardexInsumoId = signal<string>('TODOS');
  public kardexFechaDesde = signal<string>(toLocalDateInputValue());
  public kardexFechaHasta = signal<string>(toLocalDateInputValue());
  public kardexResult = signal<any>(null);
  public isKardexLoading = signal<boolean>(false);
  public kardexLoadError = signal<string | null>(null);
  public isKardexExporting = signal<boolean>(false);
  public kardexExportError = signal<string | null>(null);

  readonly icons = {
    Package,
    Search,
    Printer,
    RefreshCcw,
    Building,
    CheckCircle,
    AlertTriangle,
    XCircle,
    Filter,
    Layers,
    FileSpreadsheet,
    AlertCircle,
    X
  };

  public selectedSedeObj = computed(() => {
    const id = this.selectedSedeId();
    if (id === 'TODAS') return null;
    return this.sedes().find(s => s.id === id) || null;
  });

  public filteredStock = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const catId = this.selectedCategoriaId();
    const filtroStock = this.filtroStock();
    let items = this.stockItems();

    if (catId && catId !== 'TODAS') {
      items = items.filter(i => i.categoriaInsumoId === catId);
    }
    if (filtroStock === 'positivo') {
      items = items.filter(i => i.stockActual > 0);
    } else if (filtroStock === 'diferente-de-cero') {
      items = items.filter(i => i.stockActual !== 0);
    }
    if (!term) return items;
    return items.filter(i => 
      (i.nombre?.toLowerCase().includes(term)) ||
      (i.codigo?.toLowerCase().includes(term)) ||
      (i.servicioClinicoCodigo?.toLowerCase().includes(term))
    );
  });

  public totalInsumos = computed(() => this.filteredStock().length);
  public esStockBajo(item: StockSedeItem): boolean {
    const minimo = item.stockMinimo ?? 0;
    return item.stockActual > 0 && minimo > 0 && item.stockActual <= minimo;
  }
  public esDisponible(item: StockSedeItem): boolean {
    return item.stockActual > 0 && !this.esStockBajo(item);
  }
  public insumosDisponibles = computed(() => this.filteredStock().filter(i => this.esDisponible(i)).length);
  public insumosStockBajo = computed(() => this.filteredStock().filter(i => this.esStockBajo(i)).length);
  public insumosAgotados = computed(() => this.filteredStock().filter(i => i.stockActual <= 0).length);

  ngOnInit(): void {
    this.serverTimeService.getServerDate().subscribe(serverDate => {
      // Honor the server calendar date, but do not overwrite a filter already changed by the user.
      if (this.kardexFechaDesde() === this.initialBrowserDate) {
        this.kardexFechaDesde.set(serverDate);
      }
      if (this.kardexFechaHasta() === this.initialBrowserDate) {
        this.kardexFechaHasta.set(serverDate);
      }

      if (this.activeTab() === 'kardex' && !this.kardexResult()) {
        this.cargarKardex();
      }
    });

    this.cargarSedes();
    this.cargarCategorias();
    this.cargarInsumosCatalog();
  }

  public cargarCategorias(): void {
    this.inventoryService.getCategorias().subscribe({
      next: (cats) => this.categorias.set(cats || [])
    });
  }

  public cargarInsumosCatalog(): void {
    this.inventoryService.getInsumos(true).subscribe({
      next: (insumos) => this.insumosCatalog.set(insumos),
      error: (err) => console.error('Error al cargar insumos:', err)
    });
  }

  public cargarSedes(): void {
    this.isLoading.set(true);
    this.multiSedeService.getSedes().subscribe({
      next: (sedes) => {
        const activas = sedes.filter(s => s.activo);
        this.sedes.set(activas);
        this.cargarStock();
      },
      error: () => this.isLoading.set(false)
    });
  }

  public onSedeChange(sedeId: string): void {
    this.selectedSedeId.set(sedeId);
    this.cargarStock();
  }

  public cargarStock(): void {
    this.isLoading.set(true);
    const targetId = this.selectedSedeId();

    if (targetId === 'TODAS') {
      this.inventoryService.getStockConsolidado().subscribe({
        next: (items) => {
          const mapped: StockSedeItem[] = items.map(i => ({
            insumoId: i.insumoId || i.id,
            codigo: i.codigo,
            nombre: i.nombre,
            unidadMedidaBase: i.unidadMedidaBase,
            stockActual: i.stockActual,
            stockMinimo: i.stockMinimo ?? 0,
            sedeNombre: 'Consolidado Global',
            categoria: i.categoria,
            categoriaInsumoId: i.categoriaInsumoId,
            servicioClinicoCodigo: i.servicioClinicoCodigo
          }));
          this.stockItems.set(mapped);
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false)
      });
    } else {
      this.inventoryService.getStockSedeById(targetId).subscribe({
        next: (data) => {
          const sede = this.sedes().find(s => s.id === targetId);
          const mapped = (data || []).map(d => ({
            ...d,
            sedeNombre: sede?.nombre || 'Sede'
          }));
          this.stockItems.set(mapped);
          this.isLoading.set(false);
        },
        error: () => this.isLoading.set(false)
      });
    }
  }

  public cargarKardex(): void {
    this.kardexLoadError.set(null);
    this.isKardexLoading.set(true);

    // Transformar los valores centinela 'TODAS' y 'TODOS' a null para no romper el binding de Guid? en el backend
    const sedeParam = this.kardexSedeId() === 'TODAS' ? undefined : this.kardexSedeId();
    const insumoParam = this.kardexInsumoId() === 'TODOS' ? undefined : this.kardexInsumoId();

    this.inventoryService.getKardex(
      sedeParam,
      insumoParam,
      this.kardexFechaDesde(),
      this.kardexFechaHasta()
    ).subscribe({
      next: (res: any) => {
        this.kardexResult.set(res);
        this.isKardexLoading.set(false);
      },
      error: (err: any) => {
        console.error('Error al cargar Kárdex:', err);
        this.kardexLoadError.set('No se pudo consultar el Kárdex. Verifique el periodo y los permisos, e intente nuevamente.');
        this.isKardexLoading.set(false);
      }
    });
  }

  public onTabChange(tab: 'stock' | 'kardex'): void {
    this.activeTab.set(tab);
    if (tab === 'kardex' && !this.kardexResult()) {
      this.cargarKardex();
    }
  }

  public setFiltroStock(value: string): void {
    if (value === 'todos' || value === 'positivo' || value === 'diferente-de-cero') {
      this.filtroStock.set(value);
    }
  }

  public abrirOpcionesExportacion(formato: 'excel' | 'pdf'): void {
    this.pendingExportFormat.set(formato);
    this.showPrintOptionsModal.set(true);
  }

  public cerrarOpcionesExportacion(): void {
    this.showPrintOptionsModal.set(false);
  }

  public confirmarExportacion(soloDiferentesDeCero: boolean): void {
    const formato = this.pendingExportFormat();
    this.showPrintOptionsModal.set(false);
    this.exportarReporte(formato, soloDiferentesDeCero);
  }

  public exportarReporte(formato: 'excel' | 'pdf', soloDiferentesDeCero?: boolean): void {
    this.exportError.set(null);
    this.isExporting.set(true);
    const filtroExportacion = soloDiferentesDeCero !== undefined
      ? (soloDiferentesDeCero ? 'diferente-de-cero' : 'todos')
      : this.filtroStock();
    this.inventoryService.exportarReporteInventario(formato, {
      sedeId: this.selectedSedeId(),
      categoriaInsumoId: this.selectedCategoriaId(),
      soloConExistencia: filtroExportacion === 'positivo',
      soloDiferentesDeCero: filtroExportacion === 'diferente-de-cero',
      search: this.searchTerm()
    }).subscribe({
      next: (blob) => {
        if (formato === 'pdf') {
          openBlobInNewTab(blob);
        } else {
          triggerFileDownload(blob, `Reporte_Inventario_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        }
        this.isExporting.set(false);
      },
      error: () => {
        this.exportError.set('Error al generar el reporte de inventario.');
        this.isExporting.set(false);
      }
    });
  }

  public imprimirReporte(): void {
    this.abrirOpcionesExportacion('pdf');
  }

  public exportarKardexExcel(): void {
    this.kardexExportError.set(null);
    this.isKardexExporting.set(true);
    this.inventoryService.exportarKardexExcel(
      this.kardexSedeId(),
      this.kardexInsumoId(),
      this.kardexFechaDesde(),
      this.kardexFechaHasta()
    ).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Kardex_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        this.isKardexExporting.set(false);
      },
      error: () => {
        this.kardexExportError.set('Error al generar el Excel del Kárdex.');
        this.isKardexExporting.set(false);
      }
    });
  }
}