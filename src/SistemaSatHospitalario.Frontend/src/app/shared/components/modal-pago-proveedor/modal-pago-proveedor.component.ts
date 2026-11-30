import { Component, inject, signal, computed, effect, input, output } from '@angular/core';
import { CommonModule, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import {
  OrdenCompraInventario,
  CatalogoMetodoPagoDto,
  RegistrarPagoRequest,
  MONEDA_USD_ID,
  MONEDA_BS_ID
} from '../../../core/models/cuentas-por-pagar.model';
import { extractErrorMessage } from '../../../core/utils/error-handler.util';

@Component({
  selector: 'app-modal-pago-proveedor',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe],
  templateUrl: './modal-pago-proveedor.component.html'
})
export class ModalPagoProveedorComponent {
  private readonly cuentasService = inject(CuentasPorPagarService);

  // Inputs
  public readonly orden = input<OrdenCompraInventario | null>(null);
  public readonly tasaOficial = input<number>(50.00);
  public readonly metodosPago = input<CatalogoMetodoPagoDto[]>([]);

  // Outputs
  public readonly closeModal = output<void>();
  public readonly pagoRegistrado = output<void>();

  // Estado del Formulario
  public readonly montoAbonarInput = signal<number>(0);
  public readonly tasaCambioInput = signal<number>(50.00);
  public readonly metodoPagoInput = signal<string>('');
  public readonly referenciaInput = signal<string>('');
  public readonly observacionesInput = signal<string>('');
  public readonly isSubmittingPago = signal<boolean>(false);

  // Alertas
  public readonly errorMessage = signal<string | null>(null);
  public readonly successMessage = signal<string | null>(null);

  constructor() {
    effect(() => {
      const ord = this.orden();
      const metodos = this.metodosPago();
      const tasa = this.tasaOficial();

      if (ord) {
        this.tasaCambioInput.set(tasa > 0 ? tasa : 1);
        this.referenciaInput.set('');
        this.observacionesInput.set('');
        this.errorMessage.set(null);
        this.successMessage.set(null);

        if (metodos.length > 0) {
          const defaultId = metodos[0].id;
          this.metodoPagoInput.set(defaultId);
          this.onMetodoPagoChange(defaultId);
        } else {
          this.montoAbonarInput.set(ord.saldoPendienteUSD);
        }
      }
    });
  }

  // Computados DB-Driven
  public readonly esMetodoBs = computed(() => {
    const selectedId = this.metodoPagoInput();
    const metodo = this.metodosPago().find(m => m.id === selectedId);
    return metodo ? metodo.monedaId === MONEDA_BS_ID : false;
  });

  public readonly montoAbonoUSDCalculado = computed(() => {
    const val = this.montoAbonarInput() || 0;
    const tasa = this.tasaCambioInput() || 1;
    if (this.esMetodoBs()) {
      return tasa > 0 ? this.redondearDosDecimales(val / tasa) : 0;
    }
    return val;
  });

  public readonly montoAbonarBsCalculado = computed(() => {
    const val = this.montoAbonarInput() || 0;
    const tasa = this.tasaCambioInput() || 1;
    if (this.esMetodoBs()) {
      return val;
    }
    return this.redondearDosDecimales(val * tasa);
  });

  public readonly saldoRestanteCalculado = computed(() => {
    const ord = this.orden();
    if (!ord) return 0;
    const abonoUSD = this.montoAbonoUSDCalculado();
    return Math.max(0, this.redondearDosDecimales(ord.saldoPendienteUSD - abonoUSD));
  });

  public parseNumeric(val: unknown): number {
    if (val === null || val === undefined || val === '') return 0;
    if (typeof val === 'number') return Number.isNaN(val) ? 0 : val;
    const str = String(val).replace(',', '.').trim();
    const parsed = Number.parseFloat(str);
    return Number.isNaN(parsed) ? 0 : parsed;
  }

  public onMontoAbonarChange(val: unknown): void {
    this.montoAbonarInput.set(this.parseNumeric(val));
  }

  public onTasaCambioChange(val: unknown): void {
    this.tasaCambioInput.set(this.parseNumeric(val));
  }

  private calcularTasaEfectiva(): number {
    const tasaInput = this.tasaCambioInput();
    if (tasaInput > 0) return tasaInput;
    const tasaOficial = this.tasaOficial();
    return tasaOficial > 0 ? tasaOficial : 1;
  }

  public onMetodoPagoChange(metodoPagoId: string): void {
    this.metodoPagoInput.set(metodoPagoId);

    const ord = this.orden();
    if (!ord) return;

    const metodoSeleccionado = this.metodosPago().find(m => m.id === metodoPagoId);
    if (!metodoSeleccionado) return;

    const tasa = this.calcularTasaEfectiva();

    if (metodoSeleccionado.monedaId === MONEDA_BS_ID) {
      const montoCalculadoBs = this.redondearDosDecimales(ord.saldoPendienteUSD * tasa);
      this.montoAbonarInput.set(montoCalculadoBs);
    } else {
      this.montoAbonarInput.set(ord.saldoPendienteUSD);
    }
  }

  public redondearDosDecimales(valor: number): number {
    return Math.round(valor * 100) / 100;
  }

  public close(): void {
    this.closeModal.emit();
  }

  public confirmarPago(): void {
    if (this.isSubmittingPago()) return;
    const ord = this.orden();
    if (!ord) return;

    const abonoUSD = this.montoAbonoUSDCalculado();
    if (!abonoUSD || abonoUSD <= 0) {
      this.errorMessage.set('El monto a abonar debe ser mayor a cero.');
      return;
    }

    const tasa = this.tasaCambioInput();
    if (!tasa || tasa <= 0) {
      this.errorMessage.set('La tasa de cambio debe ser mayor a cero.');
      return;
    }

    if (abonoUSD > ord.saldoPendienteUSD + 0.005) {
      this.errorMessage.set(`El abono ($${abonoUSD.toFixed(2)}) supera el saldo pendiente ($${ord.saldoPendienteUSD.toFixed(2)}).`);
      return;
    }

    if (!this.referenciaInput().trim()) {
      this.errorMessage.set('Debe ingresar un número de referencia para la auditoría.');
      return;
    }

    this.isSubmittingPago.set(true);
    this.errorMessage.set(null);

    const metodoSeleccionado = this.metodosPago().find(m => m.id === this.metodoPagoInput());
    const nombreMetodo = metodoSeleccionado ? metodoSeleccionado.nombre : this.metodoPagoInput();

    const montoFinalUSD = Math.abs(abonoUSD - ord.saldoPendienteUSD) < 0.005
      ? ord.saldoPendienteUSD
      : abonoUSD;

    const request: RegistrarPagoRequest = {
      ordenCompraId: ord.id,
      montoAbonadoUSD: montoFinalUSD,
      tasaCambio: tasa,
      metodoPago: nombreMetodo,
      referencia: this.referenciaInput().trim(),
      observaciones: this.observacionesInput().trim()
    };

    this.cuentasService.registrarPago(request).subscribe({
      next: () => {
        this.isSubmittingPago.set(false);
        this.successMessage.set(`Pago de $${montoFinalUSD.toFixed(2)} USD abonado exitosamente a la factura #${ord.numeroFactura}.`);
        setTimeout(() => {
          this.pagoRegistrado.emit();
          this.close();
        }, 1200);
      },
      error: (err: unknown) => {
        this.isSubmittingPago.set(false);
        this.errorMessage.set(extractErrorMessage(err, 'Ocurrió un error al procesar el pago al proveedor.'));
      }
    });
  }
}
