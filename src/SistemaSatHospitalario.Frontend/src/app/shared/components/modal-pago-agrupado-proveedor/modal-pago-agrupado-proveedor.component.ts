import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule,
  X,
  Layers,
  CheckCircle2,
  AlertCircle,
  Clock,
  BadgeDollarSign
} from 'lucide-angular';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import {
  CatalogoMetodoPagoDto,
  LotePagoProveedor,
  MONEDA_USD_ID,
  OrdenCompraInventario,
  ProveedorCxpAgrupado
} from '../../../core/models/cuentas-por-pagar.model';
import { parseNumeric } from '../../../core/utils/currency.util';

export interface SimuladoFacturaFifo {
  orden: OrdenCompraInventario;
  seleccionada: boolean;
  aplicadoUsd: number;
  saldoRestanteUsd: number;
  estadoPrevisto: 'Pagado' | 'Abono Parcial' | 'Sin Cobertura' | 'No Incluida';
}

@Component({
  selector: 'app-modal-pago-agrupado-proveedor',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './modal-pago-agrupado-proveedor.component.html'
})
export class ModalPagoAgrupadoProveedorComponent {
  private readonly cuentasService = inject(CuentasPorPagarService);

  readonly proveedor = input<ProveedorCxpAgrupado | null>(null);
  readonly ordenesInicialesSeleccionadas = input<string[] | null>(null);
  readonly tasaOficial = input<number>(1);
  readonly metodosPago = input<CatalogoMetodoPagoDto[]>([]);

  readonly closeModal = output<void>();
  readonly pagoRegistrado = output<LotePagoProveedor>();

  readonly icons = { X, Layers, CheckCircle2, AlertCircle, Clock, BadgeDollarSign };

  readonly selectedOrderIds = signal<string[]>([]);
  readonly metodoPago = signal<string>('');
  readonly montoInput = signal<number>(0);
  readonly montoTexto = signal<string>('');
  readonly tasaCambioInput = signal<number>(1);
  readonly referencia = signal<string>('');
  readonly observaciones = signal<string>('');
  readonly isSubmitting = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);

  readonly tasaValida = computed(() => {
    const t = this.tasaCambioInput();
    return t > 0 ? t : 1;
  });

  readonly metodoSeleccionadoObj = computed(() => {
    const metodos = this.metodosPago();
    const nombre = this.metodoPago();
    return metodos.find((m) => m.nombre === nombre) ?? metodos[0] ?? null;
  });

  readonly esMetodoUsd = computed(() => {
    const metodo = this.metodoSeleccionadoObj();
    return metodo ? metodo.monedaId === MONEDA_USD_ID : true;
  });

  readonly facturasDisponiblesFifo = computed(() => {
    const p = this.proveedor();
    if (!p?.facturasPendientes) return [];
    return [...p.facturasPendientes].sort(
      (a, b) =>
        new Date(a.fechaEmision).getTime() - new Date(b.fechaEmision).getTime() ||
        a.numeroFactura.localeCompare(b.numeroFactura)
    );
  });

  readonly facturasSeleccionadasFifo = computed(() => {
    const ids = new Set(this.selectedOrderIds());
    return this.facturasDisponiblesFifo().filter((f) => ids.has(f.id));
  });

  readonly totalPendienteSeleccionadoUSD = computed(() => {
    const sum = this.facturasSeleccionadasFifo().reduce((acc, f) => acc + f.saldoPendienteUSD, 0);
    return Math.round(sum * 100) / 100;
  });

  readonly totalPendienteSeleccionadoBs = computed(() =>
    Math.round(this.totalPendienteSeleccionadoUSD() * this.tasaValida() * 100) / 100
  );

  readonly montoTotalUSD = computed(() => {
    const val = Math.max(0, this.montoInput());
    if (this.esMetodoUsd()) return Math.round(val * 10000) / 10000;
    return Math.round((val / this.tasaValida()) * 10000) / 10000;
  });

  readonly montoTotalBs = computed(() => {
    if (!this.esMetodoUsd()) return Math.round(Math.max(0, this.montoInput()) * 100) / 100;
    return Math.round(this.montoTotalUSD() * this.tasaValida() * 100) / 100;
  });

  readonly excedeSaldo = computed(
    () => this.montoTotalUSD() > this.totalPendienteSeleccionadoUSD() + 0.005
  );

  readonly simulacionFifo = computed<SimuladoFacturaFifo[]>(() => {
    const disponibles = this.facturasDisponiblesFifo();
    const seleccionadasSet = new Set(this.selectedOrderIds());
    const totalPendiente = this.totalPendienteSeleccionadoUSD();
    const ingresadoUsd = this.montoTotalUSD();

    let restante =
      ingresadoUsd >= totalPendiente - 0.005 && ingresadoUsd <= totalPendiente + 0.005
        ? totalPendiente
        : Math.min(totalPendiente, Math.round(ingresadoUsd * 100) / 100);

    return disponibles.map((orden) => {
      if (!seleccionadasSet.has(orden.id)) {
        return {
          orden,
          seleccionada: false,
          aplicadoUsd: 0,
          saldoRestanteUsd: orden.saldoPendienteUSD,
          estadoPrevisto: 'No Incluida'
        };
      }

      if (ingresadoUsd <= 0 || restante <= 0.005) {
        return {
          orden,
          seleccionada: true,
          aplicadoUsd: 0,
          saldoRestanteUsd: orden.saldoPendienteUSD,
          estadoPrevisto: 'Sin Cobertura'
        };
      }

      const pendiente = orden.saldoPendienteUSD;
      let aplicado = Math.round(Math.min(pendiente, restante) * 100) / 100;
      if (pendiente - aplicado <= 0.005 && restante >= pendiente - 0.005) {
        aplicado = pendiente;
      }

      restante = Math.max(0, Math.round((restante - aplicado) * 100) / 100);
      const saldoRestanteUsd = Math.max(0, Math.round((pendiente - aplicado) * 100) / 100);

      let estadoPrevisto: SimuladoFacturaFifo['estadoPrevisto'] = 'Sin Cobertura';
      if (saldoRestanteUsd <= 0.005 && aplicado > 0) {
        estadoPrevisto = 'Pagado';
      } else if (aplicado > 0) {
        estadoPrevisto = 'Abono Parcial';
      }

      return { orden, seleccionada: true, aplicadoUsd: aplicado, saldoRestanteUsd, estadoPrevisto };
    });
  });

  constructor() {
    effect(() => {
      const prov = this.proveedor();
      const iniciales = this.ordenesInicialesSeleccionadas();
      const tasa = this.tasaOficial();
      const metodos = this.metodosPago();

      if (!prov) return;

      this.errorMessage.set(null);
      this.referencia.set('');
      this.observaciones.set('');
      this.tasaCambioInput.set(tasa > 0 ? tasa : 1);

      const metodoInicial = metodos[0]?.nombre ?? '';
      this.metodoPago.set(metodoInicial);

      const todasIds = (prov.facturasPendientes ?? []).map((f) => f.id);
      const preseleccionadas =
        iniciales && iniciales.length > 0
          ? todasIds.filter((id) => iniciales.includes(id))
          : todasIds;

      this.selectedOrderIds.set(preseleccionadas.length > 0 ? preseleccionadas : todasIds);
      queueMicrotask(() => this.establecerPagoTotal());
    });
  }

  establecerPagoTotal(): void {
    const val = this.esMetodoUsd()
      ? this.totalPendienteSeleccionadoUSD()
      : this.totalPendienteSeleccionadoBs();
    this.montoInput.set(val);
    this.montoTexto.set(val > 0 ? val.toFixed(2) : '');
    this.errorMessage.set(null);
  }

  onMetodoChange(nombre: string): void {
    const usdPrevio = this.montoTotalUSD();
    this.metodoPago.set(nombre);
    const nuevoVal = this.esMetodoUsd()
      ? Math.round(usdPrevio * 100) / 100
      : Math.round(usdPrevio * this.tasaValida() * 100) / 100;
    this.montoInput.set(nuevoVal);
    this.montoTexto.set(nuevoVal > 0 ? nuevoVal.toFixed(2) : '');
  }

  onMontoTextChange(val: unknown): void {
    this.montoTexto.set(String(val ?? ''));
    this.montoInput.set(Math.max(0, parseNumeric(val, 0)));
    this.errorMessage.set(null);
  }

  onTasaChange(val: unknown): void {
    const parsed = parseNumeric(val, 1);
    this.tasaCambioInput.set(parsed > 0 ? parsed : 1);
    this.errorMessage.set(null);
  }

  toggleFactura(id: string): void {
    const actuales = this.selectedOrderIds();
    const siguiente = actuales.includes(id)
      ? actuales.filter((item) => item !== id)
      : [...actuales, id];
    this.selectedOrderIds.set(siguiente);
    this.establecerPagoTotal();
  }

  seleccionarTodas(): void {
    const todas = this.facturasDisponiblesFifo().map((f) => f.id);
    this.selectedOrderIds.set(todas);
    this.establecerPagoTotal();
  }

  isFacturaSelected(id: string): boolean {
    return this.selectedOrderIds().includes(id);
  }

  confirmarPago(): void {
    const prov = this.proveedor();
    if (!prov) return;

    const seleccionadas = this.selectedOrderIds();
    if (!seleccionadas.length) {
      this.errorMessage.set('Debe seleccionar al menos una factura para aplicar el pago.');
      return;
    }

    if (!this.metodoPago()) {
      this.errorMessage.set('Debe seleccionar un método de pago.');
      return;
    }

    const montoUsd = this.montoTotalUSD();
    if (montoUsd <= 0) {
      this.errorMessage.set('El monto total del pago debe ser mayor a cero.');
      return;
    }

    if (this.excedeSaldo()) {
      this.errorMessage.set(
        `El monto ingresado ($ ${montoUsd.toFixed(2)}) excede el saldo acumulado ($ ${this.totalPendienteSeleccionadoUSD().toFixed(2)}).`
      );
      return;
    }

    if (this.tasaValida() <= 0) {
      this.errorMessage.set('La tasa de cambio debe ser mayor a cero.');
      return;
    }

    this.isSubmitting.set(true);
    this.errorMessage.set(null);

    this.cuentasService
      .registrarPagoAgrupado({
        proveedorId: prov.proveedorId,
        ordenCompraIds: seleccionadas,
        montoTotalUSD: montoUsd,
        tasaCambio: this.tasaValida(),
        metodoPago: this.metodoPago(),
        referencia: this.referencia().trim(),
        observaciones: this.observaciones().trim() || undefined
      })
      .subscribe({
        next: (lote) => {
          this.isSubmitting.set(false);
          this.pagoRegistrado.emit(lote);
        },
        error: (err) => {
          this.isSubmitting.set(false);
          this.errorMessage.set(
            err.error?.message || 'Ocurrió un error al registrar el pago agrupado al proveedor.'
          );
        }
      });
  }
}
