import { Component, inject, signal, computed, effect, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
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
  ShieldCheck
} from 'lucide-angular';
import { ReceivablesService, PendingAR, SettleARRequest, PaymentItemDto, ConceptoFacturadoDto } from '../../../core/services/receivables.service';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { SignalrService } from '../../../core/services/signalr.service';
import { extractErrorMessage } from '../../../core/utils/error-handler.util';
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
    ShieldCheck
  };
  private readonly arService = inject(ReceivablesService);
  private readonly facturacionService = inject(FacturacionService);
  private readonly settingsService = inject(SettingsService);
  private readonly catalogService = inject(CatalogService);
  private readonly catalogLookup = inject(CatalogLookupService);
  private readonly signalrService = inject(SignalrService);
  private tasaSubscription?: Subscription;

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
  public tasaCambio = signal<number>(0);
  public receivables = signal<PendingAR[]>([]);
  public searchTerm = signal<string>('');
  public filterEstado = signal<string>('Pendiente');
  public estadosCuentaCatalog = signal<any[]>([
    { id: 'Pendiente', nombre: 'PENDIENTE DE PAGO' },
    { id: 'Saldada', nombre: 'SALDADAS / PAGADAS' },
    { id: 'Todos', nombre: 'TODAS LAS CUENTAS' }
  ]);
  public startDate = signal<string>(new Date().toISOString().split('T')[0]);
  public endDate = signal<string>(new Date().toISOString().split('T')[0]);
  public soloCompromiso = signal<boolean>(false);
  public isLoading = signal<boolean>(false);
  public isSettling = signal<boolean>(false);

  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);
  public settlementErrorMessage = signal<string | null>(null);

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
    return this.totalPaidUSD() > this.initialDebtUSD();
  });

  public changeAmountUSD = computed(() => {
    return this.requiresChange() ? this.totalPaidUSD() - this.initialDebtUSD() : 0;
  });

  public remainingBalanceUSD = computed(() => {
    const remaining = this.initialDebtUSD() - this.totalPaidUSD();
    return Math.max(0, remaining);
  });

  public remainingBalanceBs = computed(() => {
    return this.remainingBalanceUSD() * this.tasaCambio();
  });

  ngOnInit() {
    this.refresh();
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

  ngOnDestroy() {
    this.tasaSubscription?.unsubscribe();
  }

  refresh() {
    this.isLoading.set(true);
    this.arService.getPending(this.searchTerm(), this.filterEstado(), this.startDate(), this.endDate(), this.soloCompromiso()).subscribe({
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

  abrirCobro(ar: PendingAR) {
    this.selectedAR.set(ar);
    this.payments.set([]);
    this.observaciones.set('');
    this.settlementErrorMessage.set(null);
    this.resetNewPayment(ar.saldoPendiente);
  }

  onMethodChange(newMethod: string) {
    this.pmSelected.set(newMethod);
    this.amSelected.set(0); // Limpiar el monto al cambiar de método para evitar errores
  }

  resetNewPayment(amountUSD: number = 0) {
    const isUSD = this.catalogMethods().find(m => m.value === this.pmSelected())?.isUSD ?? false;
    const initialAmount = isUSD ? amountUSD : amountUSD * this.tasaCambio();
    
    this.amSelected.set(Math.max(0, initialAmount));
    this.rfSelected.set('');
  }

  addPayment() {
    this.settlementErrorMessage.set(null);
    const amountOriginal = this.amSelected();
    if (amountOriginal <= 0) return;
    
    let amountUSD = 0;

    // Normalización: Todo se convierte a USD ($) para el monto base
    if (this.currentCurrency() === 'USD') {
        amountUSD = amountOriginal;
    } else {
        // Bs -> USD: Dividir por la tasa
        amountUSD = amountOriginal / this.tasaCambio();
    }

    this.payments.update(p => [...p, { 
        method: this.pmSelected(),
        amount: amountUSD, // Guardar normalizado en USD
        amountMoneda: amountOriginal, // Guardar original (Bs o $)
        tasaAplicada: this.tasaCambio(),
        reference: this.rfSelected()
    }]);
    
    this.resetNewPayment(0);
  }

  addVuelto() {
    const amountUSD = this.changeAmountUSD();
    if (amountUSD <= 0) return;

    const method = this.catalogVueltos().find(m => m.value === this.methodVuelto());
    const isUSD = method?.isUSD ?? false;
    
    const amountOriginal = isUSD ? amountUSD : amountUSD * this.tasaCambio();

    this.payments.update(p => [...p, { 
        method: this.methodVuelto(),
        amount: -amountUSD, // Valor negativo para salida de caja
        amountMoneda: -amountOriginal, // Valor negativo para salida
        tasaAplicada: this.tasaCambio(),
        reference: 'VUELTO AL PACIENTE'
    }]);
  }

  removePayment(index: number) {
    this.payments.update(p => p.filter((_, i) => i !== index));
    this.resetNewPayment(this.remainingBalanceUSD());
  }

  liquidar() {
    if (!this.selectedAR() || this.payments().length === 0) return;

    if ((this.selectedAR()?.saldoPendiente ?? 0) <= 0.005 || this.selectedAR()?.estado === 'Cobrada' || this.selectedAR()?.estado === 'Saldada') {
      this.settlementErrorMessage.set("Operación cancelada: La cuenta ya se encuentra saldada en su totalidad.");
      return;
    }

    if (this.tasaCambio() <= 0) {
      this.settlementErrorMessage.set("No se puede procesar el cobro: No existe una tasa de cambio cargada. Por favor espere a que se sincronice o contacte al administrador.");
      return;
    }

    this.isSettling.set(true);
    this.settlementErrorMessage.set(null);

    const command: SettleARRequest = {
      arId: this.selectedAR()!.id,
      payments: this.payments(),
      observaciones: this.observaciones()
    };

    const paciente = this.selectedAR()?.pacienteNombre;
    const total = this.totalPaidUSD();

    this.arService.settle(command).subscribe({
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
  }

  onFilterChange(newVal: any) {
    this.filterEstado.set(newVal);
    this.refresh();
  }

  // --- Lógica de Seguros (Reutilizada de Seguros Dashboard) ---
  openCompromiso(ar: PendingAR, garantia: boolean = false) {
    const today = new Date();
    const futureDate = new Date();
    futureDate.setDate(futureDate.getDate() + 30);

    this.isGarantia.set(garantia);
    const isCobrada = ar.estado === 'Cobrada';
    this.compromisoData = {
      cuentaPorCobrarId: ar.id,
      nombreResponsable: ar.pacienteNombre,
      relacionResponsable: 'Titular',
      cedulaResponsable: ar.pacienteCedula,
      direccionResponsable: 'No especificada',
      telefonoResponsable: 'No especificado',
      conceptos: this.obtenerConceptosCompromiso(ar.conceptos),
      nombrePaciente: ar.pacienteNombre,
      edadPaciente: 0,
      cedulaPaciente: ar.pacienteCedula,
      montoTotal: ar.montoTotal,
      diasLiquidar: 30,
      cuotas: 1,
      esPagoCompletado: isCobrada,
      fechaCompromiso: today.toISOString().split('T')[0],
      fechaVencimiento: futureDate.toISOString().split('T')[0],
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
        this.garantiasItems.set(items || []);
        this.showInsuranceModal.set(true);
      },
      error: () => {
        this.garantiasItems.set([]);
        this.showInsuranceModal.set(true);
      }
    });
  }

  generarPdfSeguro() {
    this.isGenerating.set(true);
    
    const futureDate = new Date(this.compromisoData.fechaCompromiso);
    futureDate.setDate(futureDate.getDate() + this.compromisoData.diasLiquidar);
    this.compromisoData.fechaVencimiento = futureDate.toISOString();

    // Map list inputs
    const validItems = (this.isGarantia() || this.compromisoData.anexarGarantia ? this.garantiasItems() : [])
      .filter(i => i.descripcion && i.descripcion.trim() !== '');

    this.compromisoData.garantiasItems = validItems;
    this.compromisoData.montoGarantia = validItems.reduce((acc, curr) => acc + (curr.valorEstimado || 0), 0);
    this.compromisoData.descripcionGarantia = validItems.map(i => i.descripcion).join(', ');

    const isInsurance = this.compromisoData.tipoIngreso === 'Seguro' || (this.compromisoData.seguroNombre && this.compromisoData.seguroNombre !== 'Particular');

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
        const url = window.URL.createObjectURL(blob);
        window.open(url, '_blank');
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
      error: () => {
        this.errorMessage.set('Error al generar el documento PDF');
        this.isGenerating.set(false);
      }
    });
  }

  guardarGarantias() {
    if (!this.compromisoData.cuentaPorCobrarId) return;

    this.isGenerating.set(true);
    const items = (this.isGarantia() || this.compromisoData.anexarGarantia ? this.garantiasItems() : [])
      .filter(i => i.descripcion && i.descripcion.trim() !== '');

    this.facturacionService.guardarGarantiasItems(this.compromisoData.cuentaPorCobrarId, items).subscribe({
      next: () => {
        this.isGenerating.set(false);
        this.showInsuranceModal.set(false);
        this.actionMessage.set('Garantías guardadas exitosamente.');
        setTimeout(() => this.actionMessage.set(null), 5000);
        this.refresh();
      },
      error: (err) => {
        const serverError = err.error?.Error || err.error?.error || 'Error al guardar las garantías';
        this.errorMessage.set(serverError);
        setTimeout(() => this.errorMessage.set(null), 5000);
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

  reimprimirCompromiso(ar: PendingAR) {
    if (ar.tipoIngreso === 'Seguro' || (ar.seguroNombre && ar.seguroNombre !== 'Particular')) {
      this.reimprimirConformidad(ar);
      return;
    }

    this.isGenerating.set(true);
    this.facturacionService.getGarantiasItems(ar.id).subscribe({
      next: (items: any[]) => {
        const conceptosStr = this.obtenerConceptosCompromiso(ar.conceptos);
        const totalItemsVal = items?.reduce((acc: number, curr: any) => acc + (curr.valorEstimado || 0), 0) || 0;
        const descItemsVal = items?.map((i: any) => i.descripcion).join(', ') || '';

        const dto = {
          cuentaPorCobrarId: ar.id,
          nombreResponsable: ar.pacienteNombre,
          relacionResponsable: 'Titular',
          cedulaResponsable: ar.pacienteCedula,
          direccionResponsable: 'No especificada',
          telefonoResponsable: ar.telefonoContact || 'No especificado',
          conceptos: conceptosStr,
          nombrePaciente: ar.pacienteNombre,
          edadPaciente: this.calcularEdad(ar.fechaNacimiento),
          cedulaPaciente: ar.pacienteCedula,
          direccionPaciente: 'No especificada',
          telefonoPaciente: ar.telefonoContact || 'No especificado',
          montoTotal: ar.montoTotal,
          diasLiquidar: 21,
          cuotas: 1,
          quienAutorizo: ar.quienAutorizo || 'No especificado',
          doctorProcedimiento: ar.doctorProcedimiento || 'No especificado',
          informacionAdicional: ar.informacionAdicional || '',
          esPagoCompletado: ar.estado === 'Cobrada',
          fechaCompromiso: ar.fechaEmision,
          fechaVencimiento: new Date(new Date(ar.fechaEmision).getTime() + (21 * 24 * 60 * 60 * 1000)).toISOString(),
          anexarGarantia: items && items.length > 0,
          garantiasItems: items || [],
          montoGarantia: totalItemsVal,
          descripcionGarantia: descItemsVal,
          nombreFiador: '',
          cedulaFiador: '',
          telefonoFiador: '',
          direccionFiador: ''
        };

        this.facturacionService.generarCompromisoPdf(dto).subscribe({
          next: (blob) => {
            const url = window.URL.createObjectURL(blob);
            window.open(url, '_blank');
            this.isGenerating.set(false);
          },
          error: (err) => {
            console.error(err);
            alert('Error al generar compromiso de pago');
            this.isGenerating.set(false);
          }
        });
      },
      error: (err) => {
        console.error(err);
        this.isGenerating.set(false);
        alert('Error al cargar ítems de garantía');
      }
    });
  }

  reimprimirConformidad(ar: PendingAR) {
    this.isGenerating.set(true);
    const conceptosStr = ar.conceptos?.map(c => c.descripcion).join(', ') || 'Servicios Médicos Hospitalarios';

    const dto = {
      cuentaPorCobrarId: ar.id,
      nombreResponsable: ar.pacienteNombre,
      relacionResponsable: 'Titular',
      cedulaResponsable: ar.pacienteCedula,
      direccionResponsable: 'No especificada',
      telefonoResponsable: ar.telefonoContact || 'No especificado',
      conceptos: conceptosStr,
      nombrePaciente: ar.pacienteNombre,
      edadPaciente: this.calcularEdad(ar.fechaNacimiento),
      cedulaPaciente: ar.pacienteCedula,
      direccionPaciente: 'No especificada',
      telefonoPaciente: ar.telefonoContact || 'No especificado',
      montoTotal: ar.montoTotal,
      diasLiquidar: 21,
      cuotas: 1,
      quienAutorizo: ar.quienAutorizo || 'No especificado',
      doctorProcedimiento: ar.doctorProcedimiento || 'No especificado',
      informacionAdicional: ar.informacionAdicional || '',
      esPagoCompletado: ar.estado === 'Cobrada',
      fechaCompromiso: ar.fechaEmision,
      fechaVencimiento: new Date(new Date(ar.fechaEmision).getTime() + (21 * 24 * 60 * 60 * 1000)).toISOString()
    };

    this.facturacionService.generarConformidadPdf(dto).subscribe({
      next: (blob) => {
        const url = window.URL.createObjectURL(blob);
        window.open(url, '_blank');
        this.isGenerating.set(false);
      },
      error: (err) => {
        console.error(err);
        alert('Error al generar conformidad de servicios');
        this.isGenerating.set(false);
      }
    });
  }

  reimprimirGarantia(ar: PendingAR) {
    this.isGenerating.set(true);
    this.facturacionService.getGarantiasItems(ar.id).subscribe({
      next: (items: any[]) => {
        const conceptosStr = ar.conceptos?.map((c: any) => c.descripcion).join(', ') || 'Servicios Médicos Hospitalarios';
        const filteredItems = (items || []).filter((i: any) => i.descripcion && i.descripcion.trim() !== '');
        const totalItemsVal = filteredItems.reduce((acc: number, curr: any) => acc + (curr.valorEstimado || 0), 0) || 0;
        const descItemsVal = filteredItems.map((i: any) => i.descripcion).join(', ') || '';

        const dto = {
          cuentaPorCobrarId: ar.id,
          nombreResponsable: ar.pacienteNombre,
          relacionResponsable: 'Titular',
          cedulaResponsable: ar.pacienteCedula,
          direccionResponsable: 'No especificada',
          telefonoResponsable: ar.telefonoContact || 'No especificado',
          conceptos: conceptosStr,
          nombrePaciente: ar.pacienteNombre,
          edadPaciente: this.calcularEdad(ar.fechaNacimiento),
          cedulaPaciente: ar.pacienteCedula,
          direccionPaciente: 'No especificada',
          telefonoPaciente: ar.telefonoContact || 'No especificado',
          montoTotal: ar.montoTotal,
          diasLiquidar: 21,
          cuotas: 1,
          quienAutorizo: ar.quienAutorizo || 'No especificado',
          doctorProcedimiento: ar.doctorProcedimiento || 'No especificado',
          informacionAdicional: ar.informacionAdicional || '',
          esPagoCompletado: ar.estado === 'Cobrada',
          fechaCompromiso: ar.fechaEmision,
          fechaVencimiento: new Date(new Date(ar.fechaEmision).getTime() + (21 * 24 * 60 * 60 * 1000)).toISOString(),
          garantiasItems: filteredItems,
          montoGarantia: totalItemsVal,
          descripcionGarantia: descItemsVal,
          nombreFiador: '',
          cedulaFiador: '',
          telefonoFiador: '',
          direccionFiador: ''
        };

        this.facturacionService.generarGarantiaPdf(dto).subscribe({
          next: (blob) => {
            const url = window.URL.createObjectURL(blob);
            window.open(url, '_blank');
            this.isGenerating.set(false);
          },
          error: (err) => {
            console.error(err);
            alert('Error al generar garantía de pago');
            this.isGenerating.set(false);
          }
        });
      },
      error: (err) => {
        console.error(err);
        this.isGenerating.set(false);
        alert('Error al cargar ítems de garantía');
      }
    });
  }
}
