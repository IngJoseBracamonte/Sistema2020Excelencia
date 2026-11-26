import { Component, EventEmitter, Input, Output, inject, computed, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { LucideAngularModule, User, Edit3, Check, X, ShieldCheck, Slash, Trash2, RefreshCcw, ChevronDown } from 'lucide-angular';
import { FormsModule } from '@angular/forms';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { CurrencyBsPipe } from '../../../../../shared/pipes/currency-bs.pipe';
import { esEstudioTecnico, esServicioInforme, hayInformeEnCuenta } from '../../../../../core/utils/servicio-informe.resolver';

import { formatHoraRango } from '../../../../../core/utils/date-time.util';
import { resolveItemPriceBs, resolveItemPriceUsd } from '../../../../../core/utils/currency.util';
import { isConsultationItem } from '../../../../../core/models/priced-item.model';
import { ACCIONES_CIERRE, AccionCierreType } from '../../../../../core/constants/billing-action.constants';

/**
 * BillingCartComponent (Pachón Pro V7.0 - SOLID SRP)
 * Encapsula el resumen financiero, el listado de servicios cargados y la acción final de cobro.
 * Centraliza los cálculos de totales delegando al Facade.
 */
import { FacturacionService } from '../../../../../core/services/facturacion.service';

@Component({
  selector: 'app-billing-cart',
  standalone: true,
  imports: [CommonModule, LucideAngularModule, CurrencyBsPipe, FormsModule],
  templateUrl: './billing-cart.component.html'
})
export class BillingCartComponent {
  public readonly billingFacade = inject(BillingFacadeService);
  private readonly facturacionService = inject(FacturacionService);

  // --- Inputs de Contexto ---
  @Input() isAdmin = false;
  @Input() pacienteSeleccionado = false;
  @Input() patientData: any = null;
  @Input() currentStep = 1;
  @Input() isLoading = false;
  @Input() isInsuranceFlow = false;
  @Input() isAssistantOnly = false;
  @Input() abonadoParcialPendiente = false;

  // --- Outputs de Acción ---
  @Output() verCitas = new EventEmitter<void>();
  @Output() procesar = new EventEmitter<void>();
  @Output() omitir = new EventEmitter<boolean>();
  @Output() dejarAbierta = new EventEmitter<void>();
  @Output() quitar = new EventEmitter<{ index: number, isBackend: boolean }>();
  @Output() editarPrecio = new EventEmitter<{ index: number, isBackend: boolean }>();
  @Output() precioCambiado = new EventEmitter<{ index: number, isBackend: boolean, newPrice: number, newHonorary: number }>();
  @Output() guardarCargos = new EventEmitter<void>();

  // Selectores del Facade
  public serviciosCargados = this.billingFacade.serviciosCargados;
  public totalCargadoBS = this.billingFacade.totalCargadoBS;
  public totalCargadoUSD = this.billingFacade.totalCargadoUSD;
  public totalFacturadoUSD = this.billingFacade.totalFacturadoUSD;
  public tasaCambio = this.billingFacade.tasaCambioDia;
  public cuentaId = this.billingFacade.cuentaId;

  // --- Estado de Edición Inline ---
  public editingIndex = signal<number | null>(null);
  public isEditingBackend = signal<boolean>(false);
  public tempPrice = signal<number>(0);
  public tempHonorary = signal<number>(0);

  // Cálculos Derivados para UI (resiliente a mocks parciales en specs)
  public totalFacturadoBS = computed(() => this.totalFacturadoUSD() * this.tasaCambio());

  public abonadoPrevioUSD = computed(() =>
    this.billingFacade.abonadoPrevioUSD ? this.billingFacade.abonadoPrevioUSD() : 0
  );

  public totalAbonadoGlobalUSD = computed(() => this.abonadoPrevioUSD() + this.totalFacturadoUSD());

  public totalAbonadoGlobalBS = computed(() => this.totalAbonadoGlobalUSD() * this.tasaCambio());

  public saldoPendienteUSD = computed(() => {
    if (this.billingFacade.saldoPendienteUSD) {
      return this.billingFacade.saldoPendienteUSD();
    }
    const diff = this.totalCargadoUSD() - this.totalAbonadoGlobalUSD();
    return diff <= 0.005 ? 0 : Math.max(0, Math.round(diff * 100) / 100);
  });

  public saldoPendienteBS = computed(() => this.saldoPendienteUSD() * this.tasaCambio());

  public vueltoUSD = computed(() => {
    if (this.billingFacade.vueltoEstimadoUSD) {
      return this.billingFacade.vueltoEstimadoUSD();
    }
    const ex = this.totalAbonadoGlobalUSD() - this.totalCargadoUSD();
    return ex > 0.005 ? Math.round(ex * 100) / 100 : 0;
  });

  public vueltoBS = computed(() => this.vueltoUSD() * this.tasaCambio());

  public isConsultationItem(s: any): boolean {
    return isConsultationItem(s);
  }

  public isImagingStudyItem(s: any): boolean {
    if (s.isImagingStudy !== undefined) {
      if (typeof s.isImagingStudy === 'function') {
        return s.isImagingStudy();
      }
      return !!s.isImagingStudy;
    }
    return esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
  }

  public hasInformeInCart = computed(() => {
    return hayInformeEnCuenta(this.serviciosCargados());
  });

  public itemRequiereInforme(s: any): boolean {
    if (esServicioInforme(s)) {
      return false;
    }
    // Regla Clínica: El requiere informe es SOLO si ingresan el Informe Médico Especializado
    if (!this.hasInformeInCart()) {
      return false;
    }
    return !!s.requiereInforme || this.isImagingStudyItem(s);
  }

  public getItemBasePriceUsd(s: any): number {
    const total = s.precioUsd ?? s.PrecioUsd ?? 0;
    const honorary = s.honorarioUsd ?? s.HonorarioUsd ?? 0;
    return total - honorary;
  }

  public getItemHonoraryUsd(s: any): number {
    return s.honorarioUsd ?? s.HonorarioUsd ?? 0;
  }

  // --- Desglose de Totales para Consultas y Honorarios ---
  public totalBaseConsultasUSD = computed(() => {
    return this.serviciosCargados().reduce((acc: number, s: any) => {
      if (this.isConsultationItem(s) || this.getItemHonoraryUsd(s) > 0) {
        return acc + this.getItemBasePriceUsd(s);
      }
      return acc;
    }, 0);
  });

  public totalHonorariosMedicosUSD = computed(() => {
    return this.serviciosCargados().reduce((acc: number, s: any) => {
      return acc + this.getItemHonoraryUsd(s);
    }, 0);
  });

  public totalOtrosServiciosUSD = computed(() => {
    return this.serviciosCargados().reduce((acc: number, s: any) => {
      if (!this.isConsultationItem(s) && this.getItemHonoraryUsd(s) === 0) {
        return acc + (s.precioUsd ?? s.PrecioUsd ?? 0);
      }
      return acc;
    }, 0);
  });

  public totalBaseConsultasBS = computed(() => this.totalBaseConsultasUSD() * this.tasaCambio());
  public totalHonorariosMedicosBS = computed(() => this.totalHonorariosMedicosUSD() * this.tasaCambio());
  public totalOtrosServiciosBS = computed(() => this.totalOtrosServiciosUSD() * this.tasaCambio());
  
  // Utilidades de Fechas y Moneda delegadas a utilidades puras globales (DRY & SRP)
  public getHoraRango = formatHoraRango;

  public getFormattedBs(s: any): string {
    return resolveItemPriceBs(s, this.tasaCambio());
  }

  public getDisplayPriceUsd(s: any): string {
    return resolveItemPriceUsd(s);
  }

  // --- Handlers de Edición Inline (Premium UX V1.0) ---
  public startEdit(index: number, isBackend: boolean, currentPrice: number, currentHonorary: number = 0) {
    this.editingIndex.set(index);
    this.isEditingBackend.set(isBackend);
    this.tempPrice.set(currentPrice);
    this.tempHonorary.set(currentHonorary);
  }

  public confirmEdit() {
    const index = this.editingIndex();
    if (index !== null) {
      this.precioCambiado.emit({
        index,
        isBackend: this.isEditingBackend(),
        newPrice: this.tempPrice(),
        newHonorary: this.tempHonorary()
      });
    }
    this.cancelEdit();
  }

  public cancelEdit() {
    this.editingIndex.set(null);
    this.tempPrice.set(0);
    this.tempHonorary.set(0);
  }

  // --- Lógica de Garantías (V12.5 - No Tech Debt) ---
  public isGuarantee(s: any): boolean {
    const desc = (s.descripcion || s.Descripcion || '').toUpperCase();
    return desc.includes('GARANTIA');
  }

  public imprimirGarantia(s: any) {
    if (!this.patientData) {
      alert('Debe seleccionar un paciente primero.');
      return;
    }

    const p: any = this.patientData;
    const nombre = p.nombre || p.Nombre || '';
    const apellidos = p.apellidos || p.Apellidos || '';
    const cedula = p.cedula || p.Cedula || '';
    const celular = p.celular || p.Celular || '';
    const telefono = p.telefono || p.Telefono || '';
    const direccion = p.direccion || p.Direccion || 'No especificada';

    const price = s.precioUsd ?? s.PrecioUsd ?? s.precio ?? 0;
    
    const dto = {
      nombreResponsable: `${nombre} ${apellidos}`.trim(),
      relacionResponsable: 'Titular',
      cedulaResponsable: cedula,
      direccionResponsable: direccion,
      telefonoResponsable: celular || telefono || 'No especificado',
      conceptos: (s.descripcion || s.Descripcion || 'GARANTIA DE PAGO'),
      nombrePaciente: `${nombre} ${apellidos}`.trim(),
      edadPaciente: 0,
      cedulaPaciente: cedula,
      montoTotal: price,
      diasLiquidar: 30,
      cuotas: 1,
      fechaCompromiso: new Date().toISOString().split('T')[0],
      fechaVencimiento: new Date(new Date().setDate(new Date().getDate() + 30)).toISOString()
    };

    this.facturacionService.generarGarantiaPdf(dto).subscribe({
      next: (blob) => {
        const url = window.URL.createObjectURL(blob);
        window.open(url, '_blank');
      },
      error: (err) => {
        console.error('Error al generar PDF de garantía:', err);
        alert('No se pudo generar el documento de garantía.');
      }
    });
  }

  // --- Estado del Combobox de Acciones de Cierre ---
  public isComboOpen = signal<boolean>(false);

  public toggleCombo() {
    if (this.isLoading || this.currentStep < 2 || !this.pacienteSeleccionado || this.serviciosCargados().length === 0) {
      return;
    }
    this.isComboOpen.update(v => !v);
  }

  public closeCombo() {
    this.isComboOpen.set(false);
  }

  // Constantes de acciones disponibles en UI
  public readonly ACCIONES = ACCIONES_CIERRE;

  public ejecutarAccionCombo(accion: AccionCierreType) {
    this.isComboOpen.set(false);
    switch (accion) {
      case ACCIONES_CIERRE.COMPROBANTE:
        this.procesar.emit();
        break;
      case ACCIONES_CIERRE.COMPROMISO:
        this.omitir.emit(true);
        break;
      case ACCIONES_CIERRE.OMITIR:
        this.omitir.emit(false);
        break;
    }
  }

  readonly icons = { User, Edit3, Check, X, ShieldCheck, Slash, Trash2, RefreshCcw, ChevronDown };
}
