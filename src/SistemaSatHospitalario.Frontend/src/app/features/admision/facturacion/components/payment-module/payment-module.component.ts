import { Component, inject, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, CreditCard, Trash2 } from 'lucide-angular';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { AtmAmountDirective } from '../../../../../shared/directives/atm-amount.directive';

/**
 * PaymentModuleComponent (Pachón Pro V7.0 - SOLID SRP)
 * Encapsula la gestión de abonos, tipos de pago y referencias bancarias.
 */
@Component({
  selector: 'app-payment-module',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, AtmAmountDirective],
  templateUrl: './payment-module.component.html'
})
export class PaymentModuleComponent implements OnInit {
  public readonly billingFacade = inject(BillingFacadeService);

  // --- Estado Local del Formulario de Pago ---
  public currentPago = {
    metodoPago: 'Punto',
    referenciaBancaria: '',
    montoAbonadoMoneda: 0
  };
  // Campo de display separado para evitar conflicto con [value] binding de Angular
  public displayMonto = '0,00';

  public metodosDisponibles = this.billingFacade.catalogMetodosPago;

  ngOnInit() {
    // Asegurar que los métodos de pago estén cargados al montar este componente
    this.billingFacade.reloadPaymentCatalogIfEmpty();
  }

  // Selectores del Facade
  public pagos = this.billingFacade.pagos;
  public tasaCambio = this.billingFacade.tasaCambioDia;

  // Icons proxy (lucide objects - V1.1 Fix)
  public icons = {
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
    const val = event.target.value.replace(',', '.');
    const numeric = Number.parseFloat(val);
    if (!Number.isNaN(numeric)) {
      this.currentPago.montoAbonadoMoneda = numeric;
      // No actualizamos displayMonto aquí para evitar saltos en el cursor mientras el usuario escribe
    } else {
      this.currentPago.montoAbonadoMoneda = 0;
    }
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
