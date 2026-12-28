import { Component, inject, signal, OnInit, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { InventoryService } from '../../../core/services/inventory.service';
import { MultiSedeService, Sede } from '../../../core/services/multi-sede.service';
import { 
  Insumo, 
  MovimientoInsumo, 
  CreateInsumo, 
  RecordMovement,
  CategoriaInsumo
} from '../../../core/models/inventory.model';
import { openBlobInNewTab, triggerFileDownload } from '../../../core/utils/file-download.util';
import { 
  LucideAngularModule, 
  Package, 
  Search, 
  Plus, 
  Edit, 
  Trash2, 
  ClipboardList, 
  History, 
  X, 
  Check, 
  CheckCircle,
  AlertCircle, 
  TrendingUp,
  DollarSign,
  FileSpreadsheet,
  Printer,
  RefreshCcw
} from 'lucide-angular';

@Component({
  selector: 'app-inventory-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './inventory-dashboard.component.html'
})
export class InventoryDashboardComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly multiSedeService = inject(MultiSedeService);

  // Lists
  public sedes = signal<Sede[]>([]);
  public selectedSede = signal<Sede | null>(null);
  public categorias = signal<CategoriaInsumo[]>([]);
  public insumos = signal<Insumo[]>([]);
  public movements = signal<MovimientoInsumo[]>([]);

  // State
  public activeTab = signal<'stock' | 'movement' | 'closing' | 'audit'>('stock');
  public isLoading = signal<boolean>(false);
  public isSubmitting = signal<boolean>(false);
  public isExporting = signal<boolean>(false);
  public exportError = signal<string | null>(null);
  public readonly showPrintOptionsModal = signal<boolean>(false);
  public readonly pendingExportFormat = signal<'excel' | 'pdf'>('pdf');
  public filtroStock = signal<'todos' | 'positivo' | 'diferente-de-cero'>('todos');
  public selectedCategoriaId = signal<string>('TODAS');

  // Search queries
  public searchQuery = signal<string>('');
  public movementSearchQuery = signal<string>('');

  // Modals
  public showInsumoModal = signal<boolean>(false);
  public isEditingInsumo = signal<boolean>(false);

  // Forms
  public insumoForm = signal<Partial<CreateInsumo>>({
    codigo: '',
    nombre: '',
    stockInicial: 0,
    unidadMedidaBase: 'UNIDAD',
    costoUnitarioBaseUSD: 0
  });
  public editingInsumoId = signal<string>('');

  public movementForm = signal<RecordMovement>({
    insumoId: '',
    sedeId: '',
    tipoMovimiento: 'Ingreso',
    cantidadOriginal: 0,
    unidadMedidaOriginal: 'UNIDAD',
    motivo: ''
  });

  public physicalCounts = signal<Record<string, number>>({});
  public closingObservations = signal<string>('');

  // Units
  public unidadesMedida = ['UNIDAD', 'KG', 'G', 'DG', 'MG', 'L', 'ML'];

  readonly icons = {
    Package,
    Search,
    Plus,
    Edit,
    Trash2,
    ClipboardList,
    History,
    X,
    Check,
    CheckCircle,
    AlertCircle,
    TrendingUp,
    DollarSign,
    FileSpreadsheet,
    Printer,
    RefreshCcw
  };

  // Computeds for filtering
  public filteredInsumos = computed(() => {
    let list = this.insumos();
    const filtroStock = this.filtroStock();
    if (filtroStock === 'positivo') {
      list = list.filter(i => (i.stockActual ?? 0) > 0);
    } else if (filtroStock === 'diferente-de-cero') {
      list = list.filter(i => (i.stockActual ?? 0) !== 0);
    }
    const catId = this.selectedCategoriaId();
    if (catId && catId !== 'TODAS') {
      list = list.filter(i => i.categoriaInsumoId === catId);
    }
    const query = this.searchQuery().toLowerCase().trim();
    if (!query) return list;
    return list.filter(i => 
      i.nombre.toLowerCase().includes(query) || 
      i.codigo.toLowerCase().includes(query) ||
      (i.servicioClinicoCodigo || '').toLowerCase().includes(query)
    );
  });

  public alertasStockCount = computed(() => {
    return this.insumos().filter(i => (i.stockActual ?? 0) <= 5).length;
  });



  public filteredMovements = computed(() => {
    const list = this.movements();
    const query = this.movementSearchQuery().toLowerCase().trim();
    if (!query) return list;
    return list.filter(m => 
      (m.insumo?.nombre || '').toLowerCase().includes(query) ||
      m.tipoMovimiento.toLowerCase().includes(query) ||
      m.usuario.toLowerCase().includes(query) ||
      m.motivo.toLowerCase().includes(query)
    );
  });

  public totalInventoryValue = computed(() => {
    return this.insumos().reduce((sum, item) => sum + (item.stockActual * item.costoUnitarioBaseUSD), 0);
  });

  ngOnInit() {
    this.inventoryService.getCategorias().subscribe({
      next: (cats) => this.categorias.set(cats || [])
    });

    this.multiSedeService.getSedes().subscribe({
      next: (res) => {
        const activeSedes = res.filter(s => s.activo);
        this.sedes.set(activeSedes);
        if (activeSedes.length > 0) {
          const principal = activeSedes.find(s => s.esPrincipal) || activeSedes[0];
          this.selectedSede.set(principal);
          this.movementForm.update(prev => ({ ...prev, sedeId: principal.id }));
        }
        this.loadAllData();
      },
      error: (err) => {
        console.error("Error loading sedes", err);
        this.loadAllData();
      }
    });
  }

  setFiltroStock(value: string): void {
    if (value === 'todos' || value === 'positivo' || value === 'diferente-de-cero') {
      this.filtroStock.set(value);
    }
  }

  abrirOpcionesExportacion(formato: 'excel' | 'pdf') {
    this.pendingExportFormat.set(formato);
    this.showPrintOptionsModal.set(true);
  }

  cerrarOpcionesExportacion() {
    this.showPrintOptionsModal.set(false);
  }

  confirmarExportacion(soloDiferentesDeCero: boolean) {
    const formato = this.pendingExportFormat();
    this.showPrintOptionsModal.set(false);
    this.exportarReporte(formato, soloDiferentesDeCero);
  }

  exportarReporte(formato: 'excel' | 'pdf', soloDiferentesDeCero?: boolean) {
    this.exportError.set(null);
    this.isExporting.set(true);
    const filtroExportacion = soloDiferentesDeCero !== undefined
      ? (soloDiferentesDeCero ? 'diferente-de-cero' : 'todos')
      : this.filtroStock();
    this.inventoryService.exportarReporteInventario(formato, {
      sedeId: this.selectedSede()?.id,
      categoriaInsumoId: this.selectedCategoriaId(),
      soloConExistencia: filtroExportacion === 'positivo',
      soloDiferentesDeCero: filtroExportacion === 'diferente-de-cero',
      search: this.searchQuery()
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

  onSedeChange(sede: Sede) {
    this.selectedSede.set(sede);
    this.movementForm.update(prev => ({ ...prev, sedeId: sede.id }));
    this.loadAllData();
  }

  loadInsumosGlobal() {
    this.inventoryService.getInsumos().subscribe({
      next: (res) => {
        this.insumos.set(res);
        const counts: Record<string, number> = {};
        res.forEach(i => {
          counts[i.id] = i.stockActual;
        });
        this.physicalCounts.set(counts);
        this.isLoading.set(false);
      },
      error: () => this.isLoading.set(false)
    });
  }

  loadAllData() {
    this.isLoading.set(true);
    const currentSede = this.selectedSede();
    
    if (currentSede) {
      this.inventoryService.getStockPorSede(currentSede.id).subscribe({
        next: (stockRes) => {
          this.inventoryService.getInsumos().subscribe({
            next: (insumosRes) => {
              const mapped = insumosRes.map(i => {
                const s = stockRes.find(x => x.insumoId === i.id);
                return {
                  ...i,
                  stockActual: s ? s.stockActual : 0
                };
              });
              this.insumos.set(mapped);
              const counts: Record<string, number> = {};
              mapped.forEach(i => {
                counts[i.id] = i.stockActual;
              });
              this.physicalCounts.set(counts);
              this.isLoading.set(false);
            },
            error: () => this.isLoading.set(false)
          });
        },
        error: () => {
          this.loadInsumosGlobal();
        }
      });
    } else {
      this.loadInsumosGlobal();
    }

    this.inventoryService.getMovements().subscribe({
      next: (res) => {
        if (currentSede) {
          this.movements.set(res.filter(m => m.sedeId === currentSede.id));
        } else {
          this.movements.set(res);
        }
      },
      error: (err) => console.error("Error loading movements", err)
    });


  }

  // Tabs Change
  setTab(tab: 'stock' | 'movement' | 'closing' | 'audit') {
    this.activeTab.set(tab);
    if (tab === 'stock' || tab === 'audit') {
      this.loadAllData();
    }
  }

  // CRUD Insumo
  openCreateInsumo() {
    this.isEditingInsumo.set(false);
    this.insumoForm.set({
      codigo: '',
      nombre: '',
      stockInicial: 0,
      unidadMedidaBase: 'UNIDAD',
      costoUnitarioBaseUSD: 0
    });
    this.showInsumoModal.set(true);
  }

  openEditInsumo(insumo: Insumo) {
    this.isEditingInsumo.set(true);
    this.editingInsumoId.set(insumo.id);
    this.insumoForm.set({
      codigo: insumo.codigo,
      nombre: insumo.nombre,
      stockInicial: insumo.stockActual,
      unidadMedidaBase: insumo.unidadMedidaBase,
      costoUnitarioBaseUSD: insumo.costoUnitarioBaseUSD
    });
    this.showInsumoModal.set(true);
  }

  saveInsumo() {
    const form = this.insumoForm();
    if (!form.codigo || !form.nombre) return;

    this.isSubmitting.set(true);
    if (this.isEditingInsumo()) {
      this.inventoryService.updateInsumo(this.editingInsumoId(), {
        nombre: form.nombre,
        costoUnitarioBaseUSD: form.costoUnitarioBaseUSD || 0
      }).subscribe({
        next: () => {
          this.showInsumoModal.set(false);
          this.isSubmitting.set(false);
          this.loadAllData();
        },
        error: () => this.isSubmitting.set(false)
      });
    } else {
      this.inventoryService.createInsumo(form as CreateInsumo).subscribe({
        next: () => {
          this.showInsumoModal.set(false);
          this.isSubmitting.set(false);
          this.loadAllData();
        },
        error: () => this.isSubmitting.set(false)
      });
    }
  }

  // Stock Movement (Restock / Discard)
  saveMovement() {
    const form = this.movementForm();
    if (!form.insumoId || form.cantidadOriginal <= 0) return;

    this.isSubmitting.set(true);
    this.inventoryService.recordMovement(form).subscribe({
      next: () => {
        this.isSubmitting.set(false);
        // Clear form
        this.movementForm.set({
          insumoId: '',
          sedeId: this.selectedSede()?.id || '',
          tipoMovimiento: 'Ingreso',
          cantidadOriginal: 0,
          unidadMedidaOriginal: 'UNIDAD',
          motivo: ''
        });
        alert('Movimiento registrado con éxito.');
        this.setTab('stock');
      },
      error: (err: any) => {
        this.isSubmitting.set(false);
        console.error(err);
        alert('Error al registrar el movimiento.');
      }
    });
  }



  // Inventory closing
  setPhysicalCount(insumoId: string, event: Event) {
    const value = Number.parseFloat((event.target as HTMLInputElement).value);
    this.physicalCounts.update(prev => ({
      ...prev,
      [insumoId]: Number.isNaN(value) ? 0 : value
    }));
  }
  submitClosing() {
    if (!confirm('¿Está seguro de realizar el cierre físico del inventario? Esto actualizará el stock actual del sistema con los valores reales digitados.')) {
      return;
    }

    this.isSubmitting.set(true);
    const details = Object.entries(this.physicalCounts()).map(([insumoId, stockReal]) => ({
      insumoId,
      stockReal
    }));

    this.inventoryService.performClosing({
      sedeId: this.selectedSede()?.id || '',
      observaciones: this.closingObservations(),
      detalles: details
    }).subscribe({
      next: () => {
        this.isSubmitting.set(false);
        this.closingObservations.set('');
        alert('Cierre de inventario registrado y archivado exitosamente.');
        this.setTab('stock');
      },
      error: (err) => {
        this.isSubmitting.set(false);
        console.error(err);
        alert('Error al realizar el cierre de inventario.');
      }
    });
  }

  getDiscrepancy(insumo: Insumo): number {
    const physical = this.physicalCounts()[insumo.id] ?? insumo.stockActual;
    return physical - insumo.stockActual;
  }

  getDiscrepancyCost(insumo: Insumo): number {
    return this.getDiscrepancy(insumo) * insumo.costoUnitarioBaseUSD;
  }
}
