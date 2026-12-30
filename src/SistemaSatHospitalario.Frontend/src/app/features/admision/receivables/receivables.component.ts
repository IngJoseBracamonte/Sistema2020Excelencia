import { Component, inject, signal, computed, effect, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { 
  LucideAngularModule, 
  DollarSign, 
  Search, 
  RefreshCcw, 
  Check, 
  X, 
  ChevronRight, 
  AlertCircle,
  Info,
  CreditCard,
  Plus,
  Trash2,
  Shield,
  Download,
  Calendar,
  FileText,
  ShieldCheck,
  FileSpreadsheet
} from 'lucide-angular';
import { ReceivablesService, PendingAR, SettleARRequest, SettleBatchARRequest, PaymentItemDto, ConceptoFacturadoDto } from '../../../core/services/receivables.service';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { SignalrService } from '../../../core/services/signalr.service';
import { extractErrorMessage } from '../../../core/utils/error-handler.util';
import { openBlobInNewTab, triggerFileDownload } from '../../../core/utils/file-download.util';
import { buildCompromisoDto, formatTelefonoVenezolano, ResponsableDocInfo } from '../../../core/utils/compromiso-pdf.util';
import { generateSecureUuid } from '../../../core/utils/secure-id';
import { Subscription } from 'rxjs';

@Component({
  selector: 'app-receivables',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, RouterLink],
  templateUrl: './receivables.component.html',
  styleUrl: './receivables.component.css'
})
export class ReceivablesComponent implements OnInit, OnDestroy {
  readonly icons = {
    DollarSign,
    Search,
    RefreshCcw,
    Check,
    X,
    ChevronRight,
    AlertCircle,
    Info,
    CreditCard,
    Plus,
    Trash2,
    Shield,
    Download,
    Calendar,
    FileText,
    ShieldCheck,
    FileSpreadsheet
  };
  private readonly arService = inject(ReceivablesService);
  private readonly facturacionService = inject(FacturacionService);
  private readonly settingsService = inject(SettingsService);
  private readonly catalogService = inject(CatalogService);
  private readonly catalogLookup = inject(CatalogLookupService);
  private readonly signalrService = inject(SignalrService);
  private readonly route = inject(ActivatedRoute);
  private tasaSubscription?: Subscription;
  private queryParamsSubscription?: Subscription;

  constructor() {
    effect(() => {
      const update = this.signalrService.incomingARUpdates();
      if (!update) return;

      // 1. Actualización reactiva de la lista de cuentas por cobrar en tiempo real
      this.receivables.update(list => {
        return list.map(item => {
          if (item.id === update.arId || item.cuentaId === update.cuentaId) {
            return {
              ...item,
              montoTotal: update.montoTotal,
              saldoPendiente: update.saldoPendiente,
              estado: update.estado
            };
          }
          return item;
        });
      });

      // 2. Si el modal de cobro está actualmente abierto para esta cuenta
      const currentSelected = this.selectedAR();
      if (currentSelected && (currentSelected.id === update.arId || currentSelected.cuentaId === update.cuentaId)) {
        this.selectedAR.update(curr => {
          if (!curr) return null;
          return {
            ...curr,
            montoTotal: update.montoTotal,
            saldoPendiente: update.saldoPendiente,
            estado: update.estado
          };
        });

        // Si la cuenta ya fue completamente saldada en otra terminal:
        if (update.saldoPendiente <= 0.005 || update.estado === 'Cobrada' || update.estado === 'Saldada') {
          this.settlementErrorMessage.set('¡Atención! Esta cuenta acaba de ser saldada en otra terminal por otro operador. Se ha bloqueado la liquidación para evitar cobro duplicado.');
        } else {
          this.actionMessage.set(`Saldo actualizado en tiempo real: $ ${update.saldoPendiente.toFixed(2)}.`);
          setTimeout(() => this.actionMessage.set(null), 5000);
        }
      }
    });
  }

  // Signals para estado
  public readonly modoTasaFija = signal<boolean>(false);
  public tasaCambio = signal<number>(0);
  public receivables = signal<PendingAR[]>([]);
  public searchTerm = signal<string>('');
  public filterEstado = signal<string>('Pendiente');
  public filterArea = signal<string>('Todas');
  public estadosCuentaCatalog = signal<any[]>([
    { id: 'Pendiente', nombre: 'PENDIENTE DE PAGO' },
    { id: 'Saldada', nombre: 'SALDADAS / PAGADAS' },
    { id: 'Todos', nombre: 'TODAS LAS CUENTAS' }
  ]);
  public startDate = signal<string>('');
  public endDate = signal<string>('');
  public soloCompromiso = signal<boolean>(false);
  public soloGarantia = signal<boolean>(false);
  public filterCartera = signal<'TODOS' | 'PARTICULAR' | 'SEGURO'>('TODOS');
  public filterSeguro = signal<string>('Todos');
  public isLoading = signal<boolean>(false);
  public isSettling = signal<boolean>(false);
  public isExportingReport = signal<boolean>(false);

  public esCuentaSeguro(ar: PendingAR): boolean {
    if ((ar.convenioId ?? 0) > 0) return true;
    const tipo = (ar.tipoIngreso || '').trim().toUpperCase();
    const seg = (ar.seguroNombre || '').trim().toUpperCase();
    if (tipo === 'SEGURO' || tipo === 'CONVENIO') return true;
    return !!seg && seg !== 'PARTICULAR' && seg !== 'N/A';
  }

  public segurosDisponibles = computed<string[]>(() => {
    const set = new Set<string>();
    for (const ar of this.receivables()) {
      if (this.esCuentaSeguro(ar) && ar.seguroNombre?.trim()) {
        set.add(ar.seguroNombre.trim());
      }
    }
    return Array.from(set).sort((a, b) => a.localeCompare(b));
  });

  public obtenerAreaCuenta(ar: PendingAR): string {
    return (ar.areaClinicaNombre || ar.subAreaClinica || ar.tipoIngreso || 'General').trim();
  }

  public areasDisponibles = computed<string[]>(() => {
    const set = new Set<string>();
    for (const ar of this.receivables()) {
      const mainArea = this.obtenerAreaCuenta(ar);
      if (mainArea) set.add(mainArea);
      for (const c of (ar.conceptos || [])) {
        if (c.areaOrigen?.trim()) {
          set.add(c.areaOrigen.trim());
        }
      }
    }
    return Array.from(set);
  });

  public filteredReceivables = computed<PendingAR[]>(() => {
    const area = this.filterArea();
    const cartera = this.filterCartera();
    const seguro = this.filterSeguro();
    const onlyGarantia = this.soloGarantia();
    let list = this.receivables();

    if (cartera === 'PARTICULAR') {
      list = list.filter(ar => !this.esCuentaSeguro(ar));
    } else if (cartera === 'SEGURO') {
      list = list.filter(ar => this.esCuentaSeguro(ar));
    }

    if (seguro && seguro !== 'Todos') {
      const segLower = seguro.toLowerCase();
      list = list.filter(ar => (ar.seguroNombre || '').trim().toLowerCase() === segLower);
    }

    if (onlyGarantia) {
      list = list.filter(ar =>
        !!ar.garantiaGenerada ||
        (ar.garantiasItems?.length ?? 0) > 0 ||
        (ar.montoTotalGarantias ?? 0) > 0
      );
    }

    if (!area || area === 'Todas') {
      return list;
    }
    const areaLower = area.toLowerCase();
    return list.filter(ar => {
      const mainMatch = this.obtenerAreaCuenta(ar).toLowerCase() === areaLower ||
                        (ar.tipoIngreso || '').toLowerCase() === areaLower;
      const conceptMatch = (ar.conceptos || []).some(c => (c.areaOrigen || '').trim().toLowerCase() === areaLower);
      return mainMatch || conceptMatch;
    });
  });

  public resumenCartera = computed(() => {
    const list = this.filteredReceivables();
    let totalFacturado = 0;
    let totalAbonado = 0;
    let totalSaldo = 0;
    let particularesCount = 0;
    let particularesSaldo = 0;
    let segurosCount = 0;
    let segurosSaldo = 0;
    let garantiasCount = 0;

    for (const ar of list) {
      const saldo = Number(ar.saldoPendiente || 0);
      totalFacturado += Number(ar.montoTotal || 0);
      totalAbonado += this.montoAbonado(ar);
      totalSaldo += saldo;
      if (this.esCuentaSeguro(ar)) {
        segurosCount++;
        segurosSaldo += saldo;
      } else {
        particularesCount++;
        particularesSaldo += saldo;
      }
      if (ar.garantiaGenerada || (ar.garantiasItems && ar.garantiasItems.length > 0) || (ar.montoTotalGarantias ?? 0) > 0) {
        garantiasCount++;
      }
    }

    return {
      totalCount: list.length,
      totalFacturado,
      totalAbonado,
      totalSaldo,
      particularesCount,
      particularesSaldo,
      segurosCount,
      segurosSaldo,
      garantiasCount
    };
  });

  public resumenTasaFija = computed(() => {
    const list = this.filteredReceivables();
    let totalFacturadoBs = 0;
    let totalAbonadoBs = 0;
    let totalSaldoBs = 0;
    let totalFacturadoUsd = 0;
    let totalAbonadoUsd = 0;
    let totalSaldoUsd = 0;

    for (const ar of list) {
      const tasa = ar.tasaFijaBs ?? 0;
      const totUsd = Number(ar.montoTotal || 0);
      const aboUsd = this.montoAbonado(ar);
      const salUsd = Number(ar.saldoPendiente || 0);

      totalFacturadoUsd += totUsd;
      totalAbonadoUsd += aboUsd;
      totalSaldoUsd += salUsd;

      totalFacturadoBs += ar.montoTotalBs ?? Math.round(totUsd * tasa * 100) / 100;
      totalAbonadoBs += ar.montoAbonadoBs ?? Math.round(aboUsd * tasa * 100) / 100;
      totalSaldoBs += ar.saldoPendienteBs ?? Math.round(salUsd * tasa * 100) / 100;
    }

    return {
      totalCount: list.length,
      totalFacturadoBs,
      totalAbonadoBs,
      totalSaldoBs,
      totalFacturadoUsd,
      totalAbonadoUsd,
      totalSaldoUsd
    };
  });

  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);
  public settlementErrorMessage = signal<string | null>(null);
  public insuranceModalError = signal<string | null>(null);

  // Gestión de Seguros (V12.1 Integration)
  public showInsuranceModal = signal(false);
  public isGarantia = signal(false);
  public isGenerating = signal(false);
  public compromisoData: any = {};

  public garantiasItems = signal<{descripcion: string, valorEstimado: number}[]>([]);

  public totalMontoGarantias = computed(() => {
    return this.garantiasItems().reduce((acc, item) => acc + (item.valorEstimado || 0), 0);
  });

  public addGarantiaItem(): void {
    this.garantiasItems.update(items => [...items, { descripcion: '', valorEstimado: 0 }]);
  }

  public removeGarantiaItem(index: number): void {
    this.garantiasItems.update(items => items.filter((_, i) => i !== index));
  }

  // Accordion Logic (Angular-Pro Patterns)
  public expandedRows = signal<Set<string>>(new Set<string>());

  toggleRow(id: string) {
    const next = new Set(this.expandedRows());
    if (next.has(id)) next.delete(id);
    else next.add(id);
    this.expandedRows.set(next);
  }

  isExpanded(id: string): boolean {
    return this.expandedRows().has(id);
  }

  montoAbonado(ar: Pick<PendingAR, 'montoTotal' | 'saldoPendiente' | 'montoAbonado'>): number {
    const monto = ar.montoAbonado ?? (ar.montoTotal - ar.saldoPendiente);
    return Math.max(0, Math.round(monto * 100) / 100);
  }

  // Modal Settlement Premium (Refactored to Signals for Reactivity)
  public selectedAR = signal<PendingAR | null>(null);
  public payments = signal<PaymentItemDto[]>([]);
  public pmSelected = signal<string>('Punto');
  public amSelected = signal<number>(0);
  public rfSelected = signal<string>('');
  public catalogMethods = signal<any[]>([]);
  public catalogVueltos = signal<any[]>([]);
  public methodVuelto = signal<string>('');
  public observaciones = signal<string>('');

  // Currency helper (Reactive Signal dependency)
  public currentCurrency = computed(() => {
    const methodValue = this.pmSelected();
    const method = this.catalogMethods().find(m => m.value === methodValue);
    return method?.isUSD ? 'USD' : 'Bs.';
  });

  public currentChangeCurrency = computed(() => {
    const methodValue = this.methodVuelto();
    const method = this.catalogVueltos().find(m => m.value === methodValue);
    return method?.isUSD ? 'USD' : 'Bs.';
  });

  public totalPaidUSD = computed(() => {
    return this.payments().reduce((acc, curr) => acc + curr.amount, 0);
  });

  public initialDebtUSD = computed(() => {
    const ar = this.selectedAR();
    if (!ar) return 0;
    return ar.saldoPendiente; // Ya viene tabulado en USD Base
  });

  public requiresChange = computed(() => {
    return this.totalPaidUSD() > (this.initialDebtUSD() + 0.005);
  });

  public changeAmountUSD = computed(() => {
    return this.requiresChange() ? this.totalPaidUSD() - this.initialDebtUSD() : 0;
  });

  public overpaymentWarningMessage = computed<string | null>(() => {
    if (!this.requiresChange()) return null;
    return `¡Atención! El monto acumulado ($ ${this.totalPaidUSD().toFixed(2)}) sobrepasa el saldo pendiente actual ($ ${this.initialDebtUSD().toFixed(2)}) por $ ${this.changeAmountUSD().toFixed(2)}. Verifique si este pago ya fue procesado en otra estación o registre el vuelto correspondiente.`;
  });

  public remainingBalanceUSD = computed(() => {
    const remaining = this.initialDebtUSD() - this.totalPaidUSD();
    return remaining <= 0.005 ? 0 : remaining;
  });

  public readonly tasaEfectivaCobro = computed<number>(() => {
    const ar = this.selectedAR();
    if (ar?.esTasaFija && (ar.tasaFijaBs ?? 0) > 0) {
      return ar.tasaFijaBs!;
    }
    return this.tasaCambio();
  });

  public remainingBalanceBs = computed(() => {
    return this.remainingBalanceUSD() * this.tasaEfectivaCobro();
  });

  ngOnInit() {
    if (this.route.snapshot?.data?.['soloTasaFija'] === true) {
      this.modoTasaFija.set(true);
    }
    this.queryParamsSubscription = this.route.queryParams?.subscribe(params => {
      const modoParam = params?.['modo'];
      if (modoParam === 'tasa-fija') {
        this.modoTasaFija.set(true);
      } else if (this.route.snapshot?.data?.['soloTasaFija'] === undefined) {
        this.modoTasaFija.set(false);
      }
      const search = params?.['search'] || params?.['cedula'];
      if (search) {
        this.searchTerm.set(search);
        this.filterArea.set('Todas');
      }
      this.refresh();
    });
    if (!this.route.queryParams) {
      this.refresh();
    }
    this.loadPaymentCatalogs();
    // 3FN: cargar catálogo de motivos de autorización para el diálogo de compromisos
    this.catalogLookup.loadMotivosAutorizacion().subscribe();
    // Forzar actualización de tasa al entrar al módulo (Senior Pattern)
    this.settingsService.refreshTasa();

    this.tasaSubscription = this.settingsService.tasa$.subscribe(tasa => {
      this.tasaCambio.set(tasa);
    });
  }

  loadPaymentCatalogs() {
    this.catalogService.getPaymentMethods().subscribe(res => {
      const methods = res.filter(x => !x.isVuelto);
      const changes = res.filter(x => x.isVuelto);
      
      this.catalogMethods.set(methods);
      this.catalogVueltos.set(changes);
      
      if (changes.length > 0) {
        this.methodVuelto.set(changes[0].value);
      }
      
      // Intentar setear un default si existe
      if (methods.some(m => m.value === 'Punto')) {
          this.pmSelected.set('Punto');
      } else if (methods.length > 0) {
          this.pmSelected.set(methods[0].value);
      }
    });
  }

  public isPaymentBs(methodValue: string): boolean {
    const method = this.catalogMethods().find(m => m.value === methodValue || m.name === methodValue);
    if (method) return !method.isUSD || method.grupoMoneda === 2 || method.monedaCodigo === 'VES';
    return false;
  }

  ngOnDestroy() {
    this.tasaSubscription?.unsubscribe();
    this.queryParamsSubscription?.unsubscribe();
  }

  clearDates() {
    this.startDate.set('');
    this.endDate.set('');
    this.refresh();
  }

  setCartera(cartera: 'TODOS' | 'PARTICULAR' | 'SEGURO') {
    this.filterCartera.set(cartera);
    if (cartera === 'PARTICULAR') {
      this.filterSeguro.set('Todos');
    }
    this.refresh();
  }

  refresh() {
    this.isLoading.set(true);
    const cartera = this.filterCartera();
    const soloGar = this.soloGarantia() ? true : undefined;
    this.arService.getPending(
      this.searchTerm(),
      this.filterEstado(),
      this.startDate(),
      this.endDate(),
      this.soloCompromiso(),
      cartera === 'TODOS' ? undefined : cartera,
      soloGar,
      this.modoTasaFija()
    ).subscribe({
      next: (res: PendingAR[]) => {
        this.receivables.set(res);
        this.isLoading.set(false);
      },
      error: () => {
        this.errorMessage.set("Error al cargar cuentas por cobrar.");
        this.isLoading.set(false);
      }
    });
  }

  exportarReporteCxC() {
    this.errorMessage.set(null);
    this.isExportingReport.set(true);
    const cartera = this.filterCartera();
    const esTasaFija = this.modoTasaFija();
    this.arService.exportarReporteCxCExcel(
      this.startDate() || undefined,
      this.endDate() || undefined,
      cartera === 'TODOS' ? undefined : cartera,
      this.soloCompromiso() || undefined,
      this.soloGarantia() || undefined,
      this.filterEstado() || undefined,
      this.searchTerm() || undefined,
      false,
      esTasaFija
    ).subscribe({
      next: (blob) => {
        let sufijo = 'General';
        if (esTasaFija) {
          sufijo = 'TasaFija';
        } else if (cartera !== 'TODOS') {
          sufijo = cartera;
        }
        triggerFileDownload(blob, `Reporte_CxC_${sufijo}_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        this.isExportingReport.set(false);
      },
      error: (err) => {
        this.isExportingReport.set(false);
        this.handleBlobExportError(err, 'Error al exportar el reporte de Cuentas por Cobrar.');
      }
    });
  }

  exportarReporteGarantias() {
    this.errorMessage.set(null);
    this.isExportingReport.set(true);
    this.arService.exportarReporteGarantiasExcel(
      this.startDate() || undefined,
      this.endDate() || undefined
    ).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Reporte_Garantias_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        this.isExportingReport.set(false);
      },
      error: (err) => {
        this.isExportingReport.set(false);
        this.handleBlobExportError(err, 'Error al exportar el reporte de Garantías.');
      }
    });
  }

  private handleBlobExportError(err: any, fallbackMessage: string): void {
    const blob = err?.error;
    if (blob instanceof Blob) {
      blob.text().then(raw => {
        try {
          const parsed = JSON.parse(raw);
          this.errorMessage.set(extractErrorMessage({ error: parsed }, fallbackMessage));
        } catch {
          const trimmed = raw?.trim();
          this.errorMessage.set(trimmed && trimmed.length <= 240 ? trimmed : fallbackMessage);
        }
      }).catch(() => {
        this.errorMessage.set(fallbackMessage);
      });
      return;
    }

    this.errorMessage.set(extractErrorMessage(err, fallbackMessage));
  }

  abrirCobro(ar: PendingAR) {
    this.selectedAR.set(ar);
    this.payments.set([]);
    this.observaciones.set('');
    this.settlementErrorMessage.set(null);
    this.resetNewPayment(ar.saldoPendiente);
  }

  onMethodChange(newMethod: string) {
    this.pmSelected.set(newMethod);
    this.resetNewPayment(this.remainingBalanceUSD());
  }

  resetNewPayment(amountUSD: number = 0) {
    const isUSD = this.catalogMethods().find(m => m.value === this.pmSelected())?.isUSD ?? false;
    const tasa = this.tasaEfectivaCobro();
    const initialAmount = isUSD ? amountUSD : amountUSD * tasa;
    
    this.amSelected.set(Math.max(0, initialAmount));
    this.rfSelected.set('');
  }

  addPayment() {
    this.settlementErrorMessage.set(null);
    const amountOriginal = this.amSelected();
    if (amountOriginal <= 0) return;
    
    const tasa = this.tasaEfectivaCobro();
    let amountUSD = 0;

    // Normalización: Todo se convierte a USD ($) para el monto base
    if (this.currentCurrency() === 'USD') {
        amountUSD = amountOriginal;
    } else {
        // Bs -> USD: Dividir por la tasa efectiva (tasa fija si aplica)
        amountUSD = tasa > 0 ? (amountOriginal / tasa) : 0;
    }

    this.payments.update(p => [...p, { 
        method: this.pmSelected(),
        amount: amountUSD, // Guardar normalizado en USD
        amountMoneda: amountOriginal, // Guardar original (Bs o $)
        tasaAplicada: tasa,
        reference: this.rfSelected()
    }]);
    
    this.resetNewPayment(this.remainingBalanceUSD());
  }

  addVuelto() {
    const amountUSD = this.changeAmountUSD();
    if (amountUSD <= 0) return;

    const method = this.catalogVueltos().find(m => m.value === this.methodVuelto());
    const isUSD = method?.isUSD ?? false;
    const tasa = this.tasaEfectivaCobro();
    
    const amountOriginal = isUSD ? amountUSD : amountUSD * tasa;

    this.payments.update(p => [...p, { 
        method: this.methodVuelto(),
        amount: -amountUSD, // Valor negativo para salida de caja
        amountMoneda: -amountOriginal, // Valor negativo para salida
        tasaAplicada: tasa,
        reference: 'VUELTO AL PACIENTE'
    }]);
  }

  removePayment(index: number) {
    this.payments.update(p => p.filter((_, i) => i !== index));
    this.resetNewPayment(this.remainingBalanceUSD());
  }

  liquidar() {
    if (this.isSettling() || !this.selectedAR() || this.payments().length === 0) return;

    if ((this.selectedAR()?.saldoPendiente ?? 0) <= 0.005 || this.selectedAR()?.estado === 'Cobrada' || this.selectedAR()?.estado === 'Saldada') {
      this.settlementErrorMessage.set("Operación cancelada: La cuenta ya se encuentra saldada en su totalidad.");
      return;
    }

    if (this.tasaEfectivaCobro() <= 0) {
      this.settlementErrorMessage.set("No se puede procesar el cobro: No existe una tasa de cambio cargada. Por favor espere a que se sincronice o contacte al administrador.");
      return;
    }

    this.isSettling.set(true);
    this.settlementErrorMessage.set(null);

    try {
      const idempotencyKey = generateSecureUuid();
      const command: SettleARRequest = {
        arId: this.selectedAR()!.id,
        payments: this.payments(),
        observaciones: this.observaciones(),
        idempotencyKey
      };

      const paciente = this.selectedAR()?.pacienteNombre;
      const total = this.totalPaidUSD();

      this.arService.settle(command, idempotencyKey).subscribe({
        next: () => {
          this.isSettling.set(false);
          this.settlementErrorMessage.set(null);
          this.selectedAR.set(null);
          this.payments.set([]);
          this.refresh();

          // Mensaje de éxito "que anuncie bien" (Senior UX)
          this.actionMessage.set(`¡LIQUIDACIÓN COMPLETADA! Se procesó el cobro de $${total.toFixed(2)} para ${paciente} exitosamente.`);
          setTimeout(() => this.actionMessage.set(null), 8000);
        },
        error: (err: any) => {
          this.isSettling.set(false);
          const serverError = extractErrorMessage(err, "Error al procesar el cobro.");
          this.settlementErrorMessage.set(serverError);
        }
      });
    } catch (err: any) {
      this.isSettling.set(false);
      const localError = extractErrorMessage(err, "Error inesperado al preparar la liquidación.");
      this.settlementErrorMessage.set(localError);
    }
  }

  onFilterChange(newVal: any) {
    this.filterEstado.set(newVal);
    this.refresh();
  }

  // --- Lógica de Seguros (Reutilizada de Seguros Dashboard) ---
  private toLocalDateInput(value?: string | Date | null): string {
    if (value instanceof Date && !Number.isNaN(value.getTime())) {
      const y = value.getFullYear();
      const m = String(value.getMonth() + 1).padStart(2, '0');
      const d = String(value.getDate()).padStart(2, '0');
      return `${y}-${m}-${d}`;
    }
    if (typeof value === 'string' && value.trim()) {
      const match = /^(\d{4}-\d{2}-\d{2})/.exec(value.trim());
      if (match) return match[1];
      const parsed = new Date(value);
      if (!Number.isNaN(parsed.getTime())) {
        return this.toLocalDateInput(parsed);
      }
    }
    return this.toLocalDateInput(new Date());
  }

  private parseLocalDate(dateStr?: string | null): Date {
    if (dateStr) {
      const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(dateStr.trim());
      if (match) {
        return new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3]));
      }
      const parsed = new Date(dateStr);
      if (!Number.isNaN(parsed.getTime())) {
        return parsed;
      }
    }
    const now = new Date();
    return new Date(now.getFullYear(), now.getMonth(), now.getDate());
  }

  setDiasCompromiso(dias: number): void {
    this.compromisoData.diasLiquidar = Math.max(1, Number(dias) || 1);
  }

  getFechaVencimientoModal(): Date {
    const dias = Math.max(1, Number(this.compromisoData?.diasLiquidar) || 21);
    const base = this.parseLocalDate(this.compromisoData?.fechaCompromiso);
    base.setDate(base.getDate() + dias);
    return base;
  }

  openCompromiso(ar: PendingAR, garantia: boolean = false) {
    const diasIniciales = ar.diasLiquidar && ar.diasLiquidar > 0 ? ar.diasLiquidar : 30;
    const cuotasIniciales = ar.cuotas && ar.cuotas > 0 ? ar.cuotas : 1;
    const fechaBaseStr = this.toLocalDateInput(ar.fechaCompromiso || undefined);
    const futureDate = this.parseLocalDate(fechaBaseStr);
    futureDate.setDate(futureDate.getDate() + diasIniciales);

    this.insuranceModalError.set(null);
    this.isGarantia.set(garantia);
    const isCobrada = ar.estado === 'Cobrada';
    const tieneResponsable = !!ar.responsableNombre?.trim();
    const nombreResp = tieneResponsable ? ar.responsableNombre!.trim() : ar.pacienteNombre;
    const cedulaResp = tieneResponsable ? (ar.responsableCedula?.trim() || 'S/C') : ar.pacienteCedula;
    const relacionResp = tieneResponsable ? (ar.responsableParentesco?.trim() || 'Familiar') : 'Titular';
    const telResp = formatTelefonoVenezolano(undefined, tieneResponsable ? ar.responsableTelefono : ar.telefonoContact);
    const dirResp = tieneResponsable ? (ar.responsableDireccion?.trim() || 'No especificada') : 'No especificada';

    const montoTotal = Number(ar.montoTotal || 0);
    const saldoPendiente = ar.estado === 'Cobrada'
      ? 0
      : Number((ar.saldoPendiente ?? montoTotal).toFixed(2));
    const montoAbonado = Math.min(montoTotal, Math.max(0, Number((ar.montoAbonado ?? (montoTotal - saldoPendiente)).toFixed(2))));
    const abonosReconocidos = (ar.pagos || [])
      .filter(p => Number(p.montoBase) > 0)
      .map(p => ({
        fechaPago: p.fecha,
        metodoPago: p.metodo || 'Método no especificado',
        referencia: p.referencia || undefined,
        montoEquivalenteUSD: Number(p.montoBase)
      }));

    this.compromisoData = {
      cuentaPorCobrarId: ar.id,
      tipoIngreso: ar.tipoIngreso,
      convenioId: ar.convenioId,
      nombreResponsable: nombreResp,
      relacionResponsable: relacionResp,
      cedulaResponsable: cedulaResp,
      direccionResponsable: dirResp,
      telefonoResponsable: telResp,
      conceptos: this.obtenerConceptosCompromiso(ar.conceptos),
      nombrePaciente: ar.pacienteNombre,
      edadPaciente: this.calcularEdad(ar.fechaNacimiento),
      cedulaPaciente: ar.pacienteCedula,
      montoTotal,
      montoAbonado,
      saldoPendiente,
      abonosReconocidos,
      diasLiquidar: diasIniciales,
      cuotas: cuotasIniciales,
      quienAutorizo: ar.quienAutorizo || '',
      doctorProcedimiento: ar.doctorProcedimiento || '',
      informacionAdicional: ar.informacionAdicional || '',
      esPagoCompletado: isCobrada,
      fechaCompromiso: fechaBaseStr,
      fechaVencimiento: this.toLocalDateInput(futureDate),
      anexarGarantia: false,
      montoGarantia: 0,
      descripcionGarantia: '',
      seguroNombre: ar.seguroNombre,
      nombreFiador: '',
      cedulaFiador: '',
      telefonoFiador: '',
      direccionFiador: ''
    };
    // Cargar items de garantía guardados desde el backend
    this.facturacionService.getGarantiasItems(ar.id).subscribe({
      next: (items) => {
        const list = items || [];
        this.garantiasItems.set(list);
        if (list.length > 0 && !garantia) {
          this.compromisoData.anexarGarantia = true;
        }
        this.showInsuranceModal.set(true);
      },
      error: () => {
        this.garantiasItems.set([]);
        this.showInsuranceModal.set(true);
      }
    });
  }

  private validarGarantias(items: { descripcion: string; valorEstimado: number }[]): string | null {
    if (items.length === 0) {
      return 'Debe registrar al menos un bien u objeto en garantía con descripción.';
    }
    if (items.some(i => (i.valorEstimado ?? 0) <= 0)) {
      return 'Cada objeto en garantía debe tener un valor estimado mayor a $0.00.';
    }
    return null;
  }

  generarPdfSeguro() {
    this.insuranceModalError.set(null);

    const isInsurance =
      (this.compromisoData.convenioId ?? 0) > 0 ||
      (this.compromisoData.tipoIngreso || '').toUpperCase() === 'SEGURO' ||
      (this.compromisoData.seguroNombre &&
        this.compromisoData.seguroNombre.toUpperCase() !== 'PARTICULAR' &&
        this.compromisoData.seguroNombre.toUpperCase() !== 'N/A');

    // Map list inputs
    const validItems = (this.isGarantia() || this.compromisoData.anexarGarantia ? this.garantiasItems() : [])
      .filter(i => i.descripcion && i.descripcion.trim() !== '');

    const requiresGarantia = !isInsurance && (this.isGarantia() || !!this.compromisoData.anexarGarantia);
    if (requiresGarantia) {
      const errMsg = this.validarGarantias(validItems);
      if (errMsg) {
        this.insuranceModalError.set(errMsg);
        return;
      }
    }

    this.isGenerating.set(true);

    const dias = Math.max(1, Number(this.compromisoData.diasLiquidar) || 21);
    const cuotas = Math.max(1, Number(this.compromisoData.cuotas) || 1);
    this.compromisoData.diasLiquidar = dias;
    this.compromisoData.cuotas = cuotas;
    const futureDate = this.getFechaVencimientoModal();
    this.compromisoData.fechaVencimiento = this.toLocalDateInput(futureDate);

    this.compromisoData.garantiasItems = validItems;
    this.compromisoData.montoGarantia = validItems.reduce((acc, curr) => acc + (curr.valorEstimado || 0), 0);
    this.compromisoData.descripcionGarantia = validItems.map(i => i.descripcion).join(', ');

    let request;
    if (isInsurance) {
      request = this.facturacionService.generarConformidadPdf(this.compromisoData);
    } else if (this.isGarantia()) {
      request = this.facturacionService.generarGarantiaPdf(this.compromisoData);
    } else {
      request = this.facturacionService.generarCompromisoPdf(this.compromisoData);
    }

    request.subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGenerating.set(false);
        this.showInsuranceModal.set(false);
        let msg = 'Compromiso de pago generado con éxito';
        if (isInsurance) {
          msg = 'Conformidad de servicios generada con éxito';
        } else if (this.isGarantia()) {
          msg = 'Garantía generada con éxito';
        }
        this.actionMessage.set(msg);
        this.refresh();
      },
      error: (err) => {
        this.insuranceModalError.set(extractErrorMessage(err, 'Error al generar el documento PDF'));
        this.isGenerating.set(false);
      }
    });
  }

  guardarGarantias() {
    if (!this.compromisoData.cuentaPorCobrarId) return;
    this.insuranceModalError.set(null);

    const items = (this.isGarantia() || this.compromisoData.anexarGarantia ? this.garantiasItems() : [])
      .filter(i => i.descripcion && i.descripcion.trim() !== '');

    const validationError = this.validarGarantias(items);
    if (validationError) {
      this.insuranceModalError.set(validationError);
      return;
    }

    this.isGenerating.set(true);
    this.facturacionService.guardarGarantiasItems(this.compromisoData.cuentaPorCobrarId, items).subscribe({
      next: () => {
        this.isGenerating.set(false);
        this.showInsuranceModal.set(false);
        this.actionMessage.set('Garantías guardadas exitosamente.');
        setTimeout(() => this.actionMessage.set(null), 5000);
        this.refresh();
      },
      error: (err) => {
        const serverError = extractErrorMessage(err, 'Error al guardar las garantías');
        this.insuranceModalError.set(serverError);
        this.isGenerating.set(false);
      }
    });
  }

  private calcularEdad(fechaNacimiento?: string): number {
    if (!fechaNacimiento) return 0;
    const today = new Date();
    const birth = new Date(fechaNacimiento);
    let age = today.getFullYear() - birth.getFullYear();
    const m = today.getMonth() - birth.getMonth();
    if (m < 0 || (m === 0 && today.getDate() < birth.getDate())) {
      age--;
    }
    return age;
  }

  private obtenerConceptosCompromiso(conceptos?: ConceptoFacturadoDto[]): string {
    if (!conceptos || conceptos.length === 0) {
      return 'Servicios Médicos Hospitalarios';
    }
    const marcados = conceptos.filter(c => c.mostrarEnCompromiso);
    if (marcados.length > 0) {
      return marcados.map(c => c.descripcion).join(', ');
    }
    return conceptos.map(c => c.descripcion).join(', ');
  }

  private createDocDto(ar: PendingAR, items?: any[], garantias: boolean = false) {
    const conceptosStr = this.obtenerConceptosCompromiso(ar.conceptos);
    const validItems = (items || []).filter((i: any) => i.descripcion && i.descripcion.trim() !== '');
    const tieneResponsable = !!ar.responsableNombre?.trim();
    const responsable: ResponsableDocInfo | undefined = tieneResponsable
      ? {
          nombreResp: ar.responsableNombre!.trim(),
          relacionResp: ar.responsableParentesco?.trim() || 'Familiar',
          cedulaResp: ar.responsableCedula?.trim() || 'S/C',
          direccionResp: ar.responsableDireccion?.trim() || 'No especificada',
          telefonoResp: formatTelefonoVenezolano(undefined, ar.responsableTelefono || ar.telefonoContact)
        }
      : undefined;

    const montoTotal = Number(ar.montoTotal || 0);
    const saldoPendiente = ar.estado === 'Cobrada'
      ? 0
      : Number((ar.saldoPendiente ?? montoTotal).toFixed(2));
    const montoAbonado = Math.min(montoTotal, Math.max(0, Number((ar.montoAbonado ?? (montoTotal - saldoPendiente)).toFixed(2))));
    const abonosReconocidos = (ar.pagos || [])
      .filter(p => Number(p.montoBase) > 0)
      .map(p => ({
        fechaPago: p.fecha,
        metodoPago: p.metodo || 'Método no especificado',
        referencia: p.referencia || undefined,
        montoEquivalenteUSD: Number(p.montoBase)
      }));

    return buildCompromisoDto({
      cuentaPorCobrarId: ar.id,
      patient: {
        nombre: ar.pacienteNombre,
        cedula: ar.pacienteCedula,
        fechaNacimiento: ar.fechaNacimiento,
        telefono: formatTelefonoVenezolano(undefined, ar.telefonoContact)
      },
      responsable,
      conceptosTexto: conceptosStr,
      montoTotal,
      montoAbonado,
      saldoPendiente,
      abonosReconocidos,
      diasLiquidar: ar.diasLiquidar && ar.diasLiquidar > 0 ? ar.diasLiquidar : 21,
      cuotas: ar.cuotas && ar.cuotas > 0 ? ar.cuotas : 1,
      quienAutorizo: ar.quienAutorizo,
      doctorProcedimiento: ar.doctorProcedimiento,
      informacionAdicional: ar.informacionAdicional,
      esPagoCompletado: ar.estado === 'Cobrada',
      fechaCompromiso: ar.fechaCompromiso || ar.fechaEmision,
      fechaVencimiento: ar.fechaVencimiento || undefined,
      garantias: validItems,
      anexarGarantia: garantias && validItems.length > 0
    });
  }

  reimprimirCompromiso(ar: PendingAR) {
    if (this.esCuentaSeguro(ar)) {
      this.reimprimirConformidad(ar);
      return;
    }

    this.errorMessage.set(null);
    this.isGenerating.set(true);
    this.facturacionService.getGarantiasItems(ar.id).subscribe({
      next: (items: any[]) => {
        const dto = this.createDocDto(ar, items, items && items.length > 0);
        this.facturacionService.generarCompromisoPdf(dto).subscribe({
          next: (blob) => {
            openBlobInNewTab(blob);
            this.isGenerating.set(false);
          },
          error: (err) => {
            this.errorMessage.set(extractErrorMessage(err, 'Error al generar compromiso de pago'));
            this.isGenerating.set(false);
          }
        });
      },
      error: (err) => {
        this.isGenerating.set(false);
        this.errorMessage.set(extractErrorMessage(err, 'Error al cargar ítems de garantía'));
      }
    });
  }

  reimprimirConformidad(ar: PendingAR) {
    this.errorMessage.set(null);
    this.isGenerating.set(true);
    const dto = this.createDocDto(ar);
    this.facturacionService.generarConformidadPdf(dto).subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGenerating.set(false);
      },
      error: (err) => {
        this.errorMessage.set(extractErrorMessage(err, 'Error al generar conformidad de servicios'));
        this.isGenerating.set(false);
      }
    });
  }

  // --- Liquidación Agrupada (Pago Múltiple / Lote CxC) ---
  public readonly selectedBatchIds = signal<Set<string>>(new Set<string>());
  public readonly showBatchModal = signal<boolean>(false);
  public readonly isSettlingBatch = signal<boolean>(false);
  public readonly batchErrorMessage = signal<string | null>(null);
  public readonly batchAllocations = signal<{ ar: PendingAR; montoAplicadoUSD: number }[]>([]);
  public readonly batchPayments = signal<PaymentItemDto[]>([]);
  public readonly batchPmSelected = signal<string>('Punto');
  public readonly batchAmSelected = signal<number>(0);
  public readonly batchRfSelected = signal<string>('');
  public readonly batchNombrePagador = signal<string>('');
  public readonly batchIdentificacionPagador = signal<string>('');
  public readonly batchTipoAgrupacion = signal<'PACIENTE' | 'CONVENIO' | 'RESPONSABLE'>('PACIENTE');
  public readonly batchObservaciones = signal<string>('');
  public readonly batchConfirmMultiCliente = signal<boolean>(false);

  public readonly pendingSelectableReceivables = computed<PendingAR[]>(() =>
    this.filteredReceivables().filter(ar => (ar.estado === 'Pendiente' || ar.estado === 'Parcial') && ar.saldoPendiente > 0.005)
  );

  public readonly selectedBatchAccounts = computed<PendingAR[]>(() => {
    const ids = this.selectedBatchIds();
    if (ids.size === 0) return [];
    return this.pendingSelectableReceivables().filter(ar => ids.has(ar.id));
  });

  public readonly allPendingSelected = computed<boolean>(() => {
    const selectable = this.pendingSelectableReceivables();
    if (selectable.length === 0) return false;
    const ids = this.selectedBatchIds();
    return selectable.every(ar => ids.has(ar.id));
  });

  public readonly selectedBatchSummary = computed(() => {
    const list = this.selectedBatchAccounts();
    const totalUSD = Math.round(list.reduce((acc, ar) => acc + Number(ar.saldoPendiente || 0), 0) * 100) / 100;
    const totalBs = Math.round(
      list.reduce((acc, ar) => {
        const tasa = ar.esTasaFija && (ar.tasaFijaBs ?? 0) > 0 ? ar.tasaFijaBs! : this.tasaCambio();
        const bs = ar.esTasaFija && ar.saldoPendienteBs != null
          ? Number(ar.saldoPendienteBs)
          : Math.round(Number(ar.saldoPendiente || 0) * tasa * 100) / 100;
        return acc + bs;
      }, 0) * 100
    ) / 100;
    const cedulas = new Set(list.map(ar => (ar.pacienteCedula || '').trim().toUpperCase()).filter(Boolean));
    const convenios = new Set(list.map(ar => (ar.seguroNombre || 'Particular').trim().toUpperCase()));
    let etiquetaPagador = `${cedulas.size} clientes seleccionados`;
    if (cedulas.size === 1 && list.length > 0) {
      etiquetaPagador = list[0].pacienteNombre;
    } else if (convenios.size === 1 && list.length > 0 && this.esCuentaSeguro(list[0])) {
      etiquetaPagador = list[0].seguroNombre;
    }
    return {
      count: list.length,
      totalUSD,
      totalBs,
      distintosClientes: cedulas.size,
      conveniosCount: convenios.size,
      etiquetaPagador
    };
  });

  public readonly batchCurrentCurrency = computed(() => {
    const methodValue = this.batchPmSelected();
    const method = this.catalogMethods().find(m => m.value === methodValue);
    return method?.isUSD ? 'USD' : 'Bs.';
  });

  public readonly batchTotalAsignadoUSD = computed(() =>
    Math.round(this.batchAllocations().reduce((acc, item) => acc + (Number(item.montoAplicadoUSD) || 0), 0) * 100) / 100
  );

  public readonly batchTotalAsignadoBs = computed(() =>
    Math.round(
      this.batchAllocations().reduce((acc, item) => {
        const tasa = item.ar.esTasaFija && (item.ar.tasaFijaBs ?? 0) > 0 ? item.ar.tasaFijaBs! : this.tasaCambio();
        return acc + Math.round((Number(item.montoAplicadoUSD) || 0) * tasa * 100) / 100;
      }, 0) * 100
    ) / 100
  );

  public readonly batchTasaEfectiva = computed<number>(() => {
    if (this.modoTasaFija()) {
      const usd = this.batchTotalAsignadoUSD();
      const bs = this.batchTotalAsignadoBs();
      if (usd > 0 && bs > 0) return Math.round((bs / usd) * 10000) / 10000;
      const first = this.batchAllocations()[0]?.ar;
      if (first?.tasaFijaBs && first.tasaFijaBs > 0) return first.tasaFijaBs;
    }
    return this.tasaCambio();
  });

  public readonly batchTotalPagadoUSD = computed(() =>
    Math.round(this.batchPayments().reduce((acc, p) => acc + Number(p.amount || 0), 0) * 100) / 100
  );

  public readonly batchTotalPagadoBs = computed(() => {
    const tasaFallback = this.batchTasaEfectiva();
    return Math.round(
      this.batchPayments().reduce((acc, p) => {
        if (this.isPaymentBs(p.method)) {
          return acc + Number(p.amountMoneda || 0);
        }
        const t = p.tasaAplicada > 1 ? p.tasaAplicada : tasaFallback;
        return acc + Math.round(Number(p.amount || 0) * t * 100) / 100;
      }, 0) * 100
    ) / 100;
  });

  public readonly batchDiferenciaUSD = computed(() =>
    Math.round((this.batchTotalAsignadoUSD() - this.batchTotalPagadoUSD()) * 100) / 100
  );

  public readonly batchDiferenciaBs = computed(() =>
    Math.round((this.batchTotalAsignadoBs() - this.batchTotalPagadoBs()) * 100) / 100
  );

  public readonly batchRequiereConfirmacionMultiCliente = computed<boolean>(() => {
    const allocs = this.batchAllocations();
    const cedulas = new Set(allocs.map(a => (a.ar.pacienteCedula || '').trim().toUpperCase()).filter(Boolean));
    if (cedulas.size <= 1) return false;
    const todosMismoConvenio = allocs.every(a => this.esCuentaSeguro(a.ar) && a.ar.convenioId && a.ar.convenioId === allocs[0].ar.convenioId);
    return !todosMismoConvenio;
  });

  public readonly batchCuadrado = computed<boolean>(() => {
    if (this.batchAllocations().length === 0 || this.batchPayments().length === 0) return false;
    if (this.batchTotalAsignadoUSD() <= 0) return false;
    if (this.batchAllocations().some(a => a.montoAplicadoUSD <= 0 || a.montoAplicadoUSD > a.ar.saldoPendiente + 0.01)) {
      return false;
    }
    if (this.modoTasaFija()) {
      return Math.abs(this.batchDiferenciaBs()) <= 0.15;
    }
    return Math.abs(this.batchDiferenciaUSD()) <= 0.02;
  });

  isBatchSelected(arId: string): boolean {
    return this.selectedBatchIds().has(arId);
  }

  toggleBatchSelection(ar: PendingAR, event?: Event): void {
    event?.stopPropagation();
    if ((ar.estado !== 'Pendiente' && ar.estado !== 'Parcial') || ar.saldoPendiente <= 0.005) return;
    const next = new Set(this.selectedBatchIds());
    if (next.has(ar.id)) next.delete(ar.id);
    else next.add(ar.id);
    this.selectedBatchIds.set(next);
  }

  toggleSelectAllPending(): void {
    const selectable = this.pendingSelectableReceivables();
    if (this.allPendingSelected()) {
      this.selectedBatchIds.set(new Set<string>());
    } else {
      this.selectedBatchIds.set(new Set<string>(selectable.map(ar => ar.id)));
    }
  }

  contarPendientesMismoGrupo(ar: PendingAR): number {
    const selectable = this.pendingSelectableReceivables();
    if (this.esCuentaSeguro(ar) && ar.convenioId) {
      return selectable.filter(x => x.convenioId === ar.convenioId).length;
    }
    const cedula = (ar.pacienteCedula || '').trim().toUpperCase();
    if (!cedula) return 1;
    return selectable.filter(x => (x.pacienteCedula || '').trim().toUpperCase() === cedula).length;
  }

  seleccionarGrupoDe(ar: PendingAR, event?: Event): void {
    event?.stopPropagation();
    const selectable = this.pendingSelectableReceivables();
    let grupo: PendingAR[];
    if (this.esCuentaSeguro(ar) && ar.convenioId) {
      grupo = selectable.filter(x => x.convenioId === ar.convenioId);
    } else {
      const cedula = (ar.pacienteCedula || '').trim().toUpperCase();
      grupo = selectable.filter(x => (x.pacienteCedula || '').trim().toUpperCase() === cedula);
    }
    this.selectedBatchIds.set(new Set<string>(grupo.map(x => x.id)));
  }

  clearBatchSelection(): void {
    this.selectedBatchIds.set(new Set<string>());
  }

  abrirModalLote(): void {
    const selected = this.selectedBatchAccounts();
    if (selected.length === 0) return;

    const ordenadas = [...selected].sort(
      (a, b) => new Date(a.fechaEmision).getTime() - new Date(b.fechaEmision).getTime()
    );

    this.batchAllocations.set(
      ordenadas.map(ar => ({
        ar,
        montoAplicadoUSD: Math.round(Number(ar.saldoPendiente) * 100) / 100
      }))
    );

    const cedulas = new Set(ordenadas.map(a => (a.pacienteCedula || '').trim().toUpperCase()).filter(Boolean));
    const todosMismoConvenio = ordenadas.every(a => this.esCuentaSeguro(a) && a.convenioId && a.convenioId === ordenadas[0].convenioId);

    if (todosMismoConvenio) {
      this.batchTipoAgrupacion.set('CONVENIO');
      this.batchNombrePagador.set(ordenadas[0].seguroNombre || 'Convenio');
      this.batchIdentificacionPagador.set('');
    } else if (cedulas.size === 1) {
      this.batchTipoAgrupacion.set('PACIENTE');
      this.batchNombrePagador.set(ordenadas[0].pacienteNombre || '');
      this.batchIdentificacionPagador.set(ordenadas[0].pacienteCedula || '');
    } else {
      this.batchTipoAgrupacion.set('RESPONSABLE');
      this.batchNombrePagador.set(ordenadas[0].responsableNombre || ordenadas[0].pacienteNombre || '');
      this.batchIdentificacionPagador.set(ordenadas[0].responsableCedula || ordenadas[0].pacienteCedula || '');
    }

    this.batchPayments.set([]);
    this.batchObservaciones.set('');
    this.batchErrorMessage.set(null);
    this.batchConfirmMultiCliente.set(false);
    this.batchPmSelected.set(this.pmSelected() || this.catalogMethods()[0]?.value || 'Punto');
    this.showBatchModal.set(true);
    this.resetBatchNewPayment();
  }

  cerrarModalLote(): void {
    this.showBatchModal.set(false);
    this.batchErrorMessage.set(null);
  }

  actualizarMontoAsignadoLote(index: number, nuevoMonto: number): void {
    this.batchAllocations.update(list =>
      list.map((item, i) => {
        if (i !== index) return item;
        const clamped = Math.max(0, Math.min(Number(nuevoMonto) || 0, Number(item.ar.saldoPendiente)));
        return { ...item, montoAplicadoUSD: Math.round(clamped * 100) / 100 };
      })
    );
    this.resetBatchNewPayment();
  }

  distribuirFifoDesdePagos(): void {
    const pagadoUSD = this.batchTotalPagadoUSD();
    if (pagadoUSD <= 0) {
      this.batchErrorMessage.set('Registre primero el monto del pago recibido para distribuirlo por FIFO (más antigua primero).');
      return;
    }
    this.batchErrorMessage.set(null);
    let restante = pagadoUSD;
    this.batchAllocations.update(list =>
      list.map(item => {
        if (restante <= 0.005) {
          return { ...item, montoAplicadoUSD: 0 };
        }
        const aplicar = Math.min(restante, Number(item.ar.saldoPendiente));
        restante = Math.round((restante - aplicar) * 100) / 100;
        return { ...item, montoAplicadoUSD: Math.round(aplicar * 100) / 100 };
      })
    );
  }

  onBatchMethodChange(newMethod: string): void {
    this.batchPmSelected.set(newMethod);
    this.resetBatchNewPayment();
  }

  resetBatchNewPayment(): void {
    const isUSD = this.batchCurrentCurrency() === 'USD';
    if (this.modoTasaFija()) {
      const diffBs = Math.max(0, this.batchDiferenciaBs());
      const diffUsd = Math.max(0, this.batchDiferenciaUSD());
      this.batchAmSelected.set(isUSD ? diffUsd : diffBs);
    } else {
      const diffUsd = Math.max(0, this.batchDiferenciaUSD());
      const tasa = this.batchTasaEfectiva();
      this.batchAmSelected.set(isUSD ? diffUsd : Math.round(diffUsd * tasa * 100) / 100);
    }
    this.batchRfSelected.set('');
  }

  addBatchPayment(): void {
    this.batchErrorMessage.set(null);
    const amountOriginal = Number(this.batchAmSelected()) || 0;
    if (amountOriginal <= 0) return;

    const tasa = this.batchTasaEfectiva();
    const isUSD = this.batchCurrentCurrency() === 'USD';
    if (!isUSD && tasa <= 0) {
      this.batchErrorMessage.set('No hay una tasa de cambio válida para convertir Bolívares.');
      return;
    }

    const amountUSD = isUSD ? amountOriginal : Math.round((amountOriginal / tasa) * 100) / 100;
    this.batchPayments.update(p => [
      ...p,
      {
        method: this.batchPmSelected(),
        amount: amountUSD,
        amountMoneda: Math.round(amountOriginal * 100) / 100,
        tasaAplicada: tasa,
        reference: this.batchRfSelected().trim()
      }
    ]);
    this.resetBatchNewPayment();
  }

  removeBatchPayment(index: number): void {
    this.batchPayments.update(p => p.filter((_, i) => i !== index));
    this.resetBatchNewPayment();
  }

  liquidarLote(): void {
    if (this.isSettlingBatch()) return;
    this.batchErrorMessage.set(null);

    const cuentasActivas = this.batchAllocations().filter(a => a.montoAplicadoUSD > 0.005);
    if (cuentasActivas.length === 0) {
      this.batchErrorMessage.set('Debe asignar un monto mayor a cero en al menos una cuenta.');
      return;
    }
    if (this.batchPayments().length === 0) {
      this.batchErrorMessage.set('Debe agregar al menos un instrumento de pago.');
      return;
    }
    if (this.batchRequiereConfirmacionMultiCliente() && !this.batchConfirmMultiCliente()) {
      this.batchErrorMessage.set('Confirme la casilla de autorización para liquidar cuentas de distintos pacientes bajo un mismo responsable.');
      return;
    }
    if (!this.batchCuadrado()) {
      const msgDiff = this.modoTasaFija()
        ? `El pago en Bolívares no cuadra con el total asignado (diferencia: Bs. ${this.batchDiferenciaBs().toFixed(2)}).`
        : `El pago no cuadra con el total asignado (diferencia: $ ${this.batchDiferenciaUSD().toFixed(2)}). Puede usar "Distribuir FIFO" si es un abono parcial.`;
      this.batchErrorMessage.set(msgDiff);
      return;
    }

    this.isSettlingBatch.set(true);
    const idempotencyKey = generateSecureUuid();
    const request: SettleBatchARRequest = {
      cuentas: cuentasActivas.map(a => ({
        arId: a.ar.id,
        montoAplicadoUSD: Math.round(a.montoAplicadoUSD * 100) / 100
      })),
      payments: this.batchPayments(),
      nombrePagador: this.batchNombrePagador().trim() || undefined,
      identificacionPagador: this.batchIdentificacionPagador().trim() || undefined,
      tipoAgrupacion: this.batchTipoAgrupacion(),
      observaciones: this.batchObservaciones().trim(),
      idempotencyKey
    };

    this.arService.settleBatch(request, idempotencyKey).subscribe({
      next: (res) => {
        this.isSettlingBatch.set(false);
        this.showBatchModal.set(false);
        this.clearBatchSelection();
        this.refresh();
        this.actionMessage.set(
          `¡LOTE ${res.codigoLote} LIQUIDADO! Se aplicó pago único a ${res.cantidadCuentas} cuenta(s) por Bs. ${res.montoTotalAplicadoBs.toFixed(2)} (Ref. $${res.montoTotalAplicadoUSD.toFixed(2)}).`
        );
        setTimeout(() => this.actionMessage.set(null), 10000);
        if (res.liquidacionLoteId) {
          this.descargarPdfLote(res.liquidacionLoteId);
        }
      },
      error: (err: any) => {
        this.isSettlingBatch.set(false);
        this.batchErrorMessage.set(extractErrorMessage(err, 'Error al procesar la liquidación agrupada.'));
      }
    });
  }

  descargarPdfLote(loteId?: string | null, event?: Event): void {
    event?.stopPropagation();
    if (!loteId) return;
    this.arService.downloadBatchPdf(loteId).subscribe({
      next: (blob) => openBlobInNewTab(blob),
      error: (err) => this.handleBlobExportError(err, 'Error al generar la Relación de Pago Agrupado.')
    });
  }

  reimprimirGarantia(ar: PendingAR) {
    this.errorMessage.set(null);
    this.isGenerating.set(true);
    this.facturacionService.getGarantiasItems(ar.id).subscribe({
      next: (items: any[]) => {
        const dto = this.createDocDto(ar, items, true);
        this.facturacionService.generarGarantiaPdf(dto).subscribe({
          next: (blob) => {
            openBlobInNewTab(blob);
            this.isGenerating.set(false);
          },
          error: (err) => {
            this.errorMessage.set(extractErrorMessage(err, 'Error al generar garantía de pago'));
            this.isGenerating.set(false);
          }
        });
      },
      error: (err) => {
        this.isGenerating.set(false);
        this.errorMessage.set(extractErrorMessage(err, 'Error al cargar ítems de garantía'));
      }
    });
  }
}
