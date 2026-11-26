import { Component, inject, OnInit, computed, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, CreditCard, Trash2 } from 'lucide-angular';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { AtmAmountDirective } from '../../../../../shared/directives/atm-amount.directive';
import { CurrencyBsPipe } from '../../../../../shared/pipes/currency-bs.pipe';
import { parseNumeric } from '../../../../../core/utils/currency.util';

/**
 * PaymentModuleComponent (Pachón Pro V7.0 - SOLID SRP)
 * Encapsula la gestión de abonos, tipos de pago, saldo faltante y referencias bancarias.
 */
@Component({
  selector: 'app-payment-module',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, AtmAmountDirective, CurrencyBsPipe],
  templateUrl: './payment-module.component.html'
})
export class PaymentModuleComponent implements OnInit {
  public readonly billingFacade = inject(BillingFacadeService);

  // --- Estado Local del Formulario de Pago ---
  public currentPago = {
    metodoPago: '',
    referenciaBancaria: '',
    montoAbonadoMoneda: 0
  };
  // Campo de display separado para evitar conflicto con [value] binding de Angular
  public displayMonto = '0,00';

  public metodosDisponibles = this.billingFacade.catalogMetodosPago;

  // Selectores del Facade
  public pagos = this.billingFacade.pagos;
  public tasaCambio = this.billingFacade.tasaCambioDia;
  public totalCargadoUSD = this.billingFacade.totalCargadoUSD;

  public abonadoPrevioUSD = computed(() =>
    this.billingFacade.abonadoPrevioUSD ? this.billingFacade.abonadoPrevioUSD() : 0
  );

  public totalAbonadoUSD = computed(() =>
    this.abonadoPrevioUSD() + this.billingFacade.totalFacturadoUSD()
  );

  public saldoPendienteUSD = computed(() => {
    if (this.billingFacade.saldoPendienteUSD) {
      return this.billingFacade.saldoPendienteUSD();
    }
    const diff = this.totalCargadoUSD() - this.totalAbonadoUSD();
    return diff <= 0.005 ? 0 : Math.max(0, Math.round(diff * 100) / 100);
  });

  public saldoPendienteBS = computed(() => this.saldoPendienteUSD() * this.tasaCambio());

  public vueltoUSD = computed(() => {
    if (this.billingFacade.vueltoEstimadoUSD) {
      return this.billingFacade.vueltoEstimadoUSD();
    }
    const ex = this.totalAbonadoUSD() - this.totalCargadoUSD();
    return ex > 0.005 ? Math.round(ex * 100) / 100 : 0;
  });

  public vueltoBS = computed(() => this.vueltoUSD() * this.tasaCambio());

  constructor() {
    // Selección DB-Driven automática del primer método activo disponible
    effect(() => {
      const metodos = this.metodosDisponibles();
      if (metodos && metodos.length > 0) {
        const existeActual = metodos.some((m: any) => m.value === this.currentPago.metodoPago);
        if (!this.currentPago.metodoPago || !existeActual) {
          this.currentPago.metodoPago = metodos[0].value;
        }
      }
    });
  }

  ngOnInit() {
    // Asegurar que los métodos de pago estén cargados al montar este componente
    this.billingFacade.reloadPaymentCatalogIfEmpty();
  }

  // Icons proxy (lucide objects - V1.1 Fix)
  public readonly icons = {
    CreditCard,
    Trash2
  };

  public onMontoChanged(newAmount: number) {
    this.currentPago.montoAbonadoMoneda = newAmount;
    this.displayMonto = newAmount.toFixed(2).replace('.', ',');
  }

  /**
   * Manejador para entrada manual (cuando la directiva ATM está desactivada para USD)
   */
  public onManualInput(event: any) {
    const rawValue = event?.target?.value ?? '';
    const numeric = parseNumeric(rawValue);
    this.currentPago.montoAbonadoMoneda = !Number.isNaN(numeric) && numeric >= 0 ? numeric : 0;
  }

  public isBs(): boolean {
    return this.billingFacade.isMethodBs(this.currentPago.metodoPago);
  }

  public getMethodSymbol(methodName: string): string {
    return this.billingFacade.getMethodSymbol(methodName);
  }

  public isPaymentBs(methodName: string): boolean {
    return this.billingFacade.isMethodBs(methodName);
  }

  public equivalenteUsdEnVivo(): number {
    const tasa = this.tasaCambio();
    if (this.isBs() && tasa > 0) {
      return this.currentPago.montoAbonadoMoneda / tasa;
    }
    return this.currentPago.montoAbonadoMoneda;
  }

  public equivalenteBsEnVivo(): number {
    const tasa = this.tasaCambio();
    if (!this.isBs() && tasa > 0) {
      return this.currentPago.montoAbonadoMoneda * tasa;
    }
    return this.currentPago.montoAbonadoMoneda;
  }

  public restanteEnMonedaElegida(): number {
    const restUsd = this.saldoPendienteUSD();
    if (restUsd <= 0.005) return 0;
    if (this.isBs()) {
      const tasa = this.tasaCambio() || 1;
      return Math.round(restUsd * tasa * 100) / 100;
    }
    return Math.round(restUsd * 100) / 100;
  }

  public restanteProyectadoEnEdicionUSD(): number {
    const diff = this.saldoPendienteUSD() - this.equivalenteUsdEnVivo();
    return diff <= 0.005 ? 0 : Math.round(diff * 100) / 100;
  }

  public restanteProyectadoEnEdicionBS(): number {
    return this.restanteProyectadoEnEdicionUSD() * this.tasaCambio();
  }

  public cargarRestante() {
    const restante = this.restanteEnMonedaElegida();
    if (restante <= 0) return;
    this.onMontoChanged(restante);
  }

  public agregarPago() {
    if (this.currentPago.montoAbonadoMoneda <= 0) return;

    const montoMoneda = this.currentPago.montoAbonadoMoneda;
    const isUSD = !this.isBs();
    
    this.billingFacade.addPago({
      metodoPago: this.currentPago.metodoPago,
      referenciaBancaria: this.currentPago.referenciaBancaria,
      montoAbonadoMoneda: montoMoneda,
      // Normalización a USD base ($)
      equivalenteAbonadoBase: isUSD ? montoMoneda : montoMoneda / this.tasaCambio()
    });

    // Reset Form
    this.currentPago.referenciaBancaria = '';
    this.currentPago.montoAbonadoMoneda = 0;
    this.displayMonto = '0,00';
  }

  public removerPago(index: number) {
    this.billingFacade.removePago(index);
  }
}
