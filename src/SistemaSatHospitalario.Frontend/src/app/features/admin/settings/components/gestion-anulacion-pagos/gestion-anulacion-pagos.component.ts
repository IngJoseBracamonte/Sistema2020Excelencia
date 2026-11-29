import { Component, ChangeDetectionStrategy, OnInit, inject, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule,
  Search,
  RefreshCw,
  Trash2,
  Check,
  X,
  AlertCircle,
  AlertTriangle,
  CreditCard,
  Package,
  Shield,
  FileText
} from 'lucide-angular';
import {
  AnulacionPagosService,
  LogAnulacionAuditoria,
  PagoPacienteAuditoria
} from '../../../../../core/services/anulacion-pagos.service';
import { CuentasPorPagarService } from '../../../../../core/services/cuentas-por-pagar.service';
import { OrdenCompraInventario, PagoProveedor } from '../../../../../core/models/cuentas-por-pagar.model';
import {
  ModalAnularPagoComponent,
  AnulacionPagoModalContext
} from '../../../../../shared/components/modal-anular-pago/modal-anular-pago.component';

export type SubTabAnulaciones = 'pacientes' | 'proveedores' | 'pagos-anulados' | 'ordenes-anuladas' | 'logs-anulaciones';

@Component({
  selector: 'app-gestion-anulacion-pagos',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, ModalAnularPagoComponent],
  templateUrl: './gestion-anulacion-pagos.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class GestionAnulacionPagosComponent implements OnInit {
  private readonly anulacionService = inject(AnulacionPagosService);
  private readonly cuentasService = inject(CuentasPorPagarService);

  public readonly activeSubTab = signal<SubTabAnulaciones>('pacientes');
  public readonly isLoading = signal<boolean>(false);
  public readonly isProcessingAction = signal<string | null>(null);

  // Filtros
  public readonly busqueda = signal<string>('');
  public readonly fechaDesde = signal<string>('');
  public readonly fechaHasta = signal<string>('');
  public readonly soloPosiblesDuplicados = signal<boolean>(false);

  // Datos
  public readonly pagosPacientes = signal<PagoPacienteAuditoria[]>([]);
  public readonly pagosProveedores = signal<PagoProveedor[]>([]);
  public readonly pagosPacientesAnulados = signal<PagoPacienteAuditoria[]>([]);
  public readonly pagosProveedoresAnulados = signal<PagoProveedor[]>([]);
  public readonly ordenesAnuladas = signal<OrdenCompraInventario[]>([]);
  public readonly logsAnulaciones = signal<LogAnulacionAuditoria[]>([]);

  // Modal y Feedback
  public readonly modalContext = signal<AnulacionPagoModalContext | null>(null);
  public readonly isDeletingModal = signal<boolean>(false);
  public readonly modalErrorMessage = signal<string | null>(null);
  public readonly bannerMessage = signal<{ type: 'success' | 'error'; text: string } | null>(null);

  public readonly conteoDuplicadosPacientes = computed(
    () => this.pagosPacientes().filter((p) => p.esPosibleDuplicado).length
  );

  public readonly conteoDuplicadosProveedores = computed(
    () => this.pagosProveedores().filter((p) => p.esPosibleDuplicado).length
  );

  public readonly icons = {
    Search,
    RefreshCw,
    Trash2,
    Check,
    X,
    AlertCircle,
    AlertTriangle,
    CreditCard,
    Package,
    Shield,
    FileText
  };

  ngOnInit(): void {
    this.recargarSubTabActiva();
  }

  cambiarSubTab(tab: SubTabAnulaciones): void {
    this.activeSubTab.set(tab);
    this.bannerMessage.set(null);
    this.recargarSubTabActiva();
  }

  recargarSubTabActiva(): void {
    const tab = this.activeSubTab();
    if (tab === 'pacientes') {
      this.cargarPagosPacientes();
    } else if (tab === 'proveedores') {
      this.cargarPagosProveedores();
    } else if (tab === 'pagos-anulados') {
      this.cargarPagosAnulados();
    } else if (tab === 'logs-anulaciones') {
      this.cargarLogsAnulaciones();
    } else {
      this.cargarOrdenesAnuladas();
    }
  }

  onToggleSoloDuplicados(checked: boolean): void {
    this.soloPosiblesDuplicados.set(checked);
    this.recargarSubTabActiva();
  }

  limpiarFiltros(): void {
    this.busqueda.set('');
    this.fechaDesde.set('');
    this.fechaHasta.set('');
    this.soloPosiblesDuplicados.set(false);
    this.recargarSubTabActiva();
  }

  cargarPagosPacientes(): void {
    this.isLoading.set(true);
    this.anulacionService
      .getPagosPacientes({
        busqueda: this.busqueda(),
        fechaDesde: this.fechaDesde() || undefined,
        fechaHasta: this.fechaHasta() || undefined,
        soloAnulados: false,
        soloPosiblesDuplicados: this.soloPosiblesDuplicados()
      })
      .subscribe({
        next: (data) => {
          this.pagosPacientes.set(data ?? []);
          this.isLoading.set(false);
        },
        error: () => {
          this.pagosPacientes.set([]);
          this.isLoading.set(false);
        }
      });
  }

  cargarPagosProveedores(): void {
    this.isLoading.set(true);
    this.anulacionService
      .getPagosProveedores({
        busqueda: this.busqueda(),
        fechaDesde: this.fechaDesde() || undefined,
        fechaHasta: this.fechaHasta() || undefined,
        soloAnulados: false,
        soloPosiblesDuplicados: this.soloPosiblesDuplicados()
      })
      .subscribe({
        next: (data) => {
          this.pagosProveedores.set(data ?? []);
          this.isLoading.set(false);
        },
        error: () => {
          this.pagosProveedores.set([]);
          this.isLoading.set(false);
        }
      });
  }

  cargarPagosAnulados(): void {
    this.isLoading.set(true);
    const filtro = {
      busqueda: this.busqueda(),
      fechaDesde: this.fechaDesde() || undefined,
      fechaHasta: this.fechaHasta() || undefined,
      soloAnulados: true
    };

    this.anulacionService.getPagosPacientes(filtro).subscribe({
      next: (pac) => {
        this.pagosPacientesAnulados.set(pac ?? []);
        this.anulacionService.getPagosProveedores(filtro).subscribe({
          next: (prov) => {
            this.pagosProveedoresAnulados.set(prov ?? []);
            this.isLoading.set(false);
          },
          error: () => {
            this.pagosProveedoresAnulados.set([]);
            this.isLoading.set(false);
          }
        });
      },
      error: () => {
        this.pagosPacientesAnulados.set([]);
        this.isLoading.set(false);
      }
    });
  }

  cargarOrdenesAnuladas(): void {
    this.isLoading.set(true);
    this.cuentasService
      .getOrdenesAnuladas(
        this.busqueda().trim() || undefined,
        this.fechaDesde() || undefined,
        this.fechaHasta() || undefined
      )
      .subscribe({
        next: (data) => {
          this.ordenesAnuladas.set(data ?? []);
          this.isLoading.set(false);
        },
        error: () => {
          this.ordenesAnuladas.set([]);
          this.isLoading.set(false);
        }
      });
  }

  cargarLogsAnulaciones(): void {
    this.isLoading.set(true);
    this.anulacionService
      .getLogsAnulaciones({
        busqueda: this.busqueda(),
        fechaDesde: this.fechaDesde() || undefined,
        fechaHasta: this.fechaHasta() || undefined
      })
      .subscribe({
        next: (logs) => {
          this.logsAnulaciones.set(logs ?? []);
          this.isLoading.set(false);
        },
        error: () => {
          this.logsAnulaciones.set([]);
          this.isLoading.set(false);
        }
      });
  }

  calcularMontoBsPaciente(pago: PagoPacienteAuditoria): number | null {
    if (pago.grupoMoneda === 2) {
      return pago.montoAbonadoMoneda;
    }
    if (pago.tasaCambioAplicada > 1) {
      return pago.equivalenteAbonadoBase * pago.tasaCambioAplicada;
    }
    return null;
  }

  abrirModalAnularPaciente(pago: PagoPacienteAuditoria): void {
    this.modalErrorMessage.set(null);
    this.modalContext.set({
      tipo: 'paciente',
      id: pago.id,
      documentoLabel: 'Nº Recibo / Comp.',
      documentoNumero: pago.numeroComprobante
        ? `${pago.numeroRecibo} (${pago.numeroComprobante})`
        : pago.numeroRecibo,
      titularLabel: 'Paciente',
      titularNombre: `${pago.pacienteNombre} (${pago.pacienteCedula || 'S/C'})`,
      metodoPago: pago.metodoPagoNombre,
      referencia: pago.referenciaBancaria,
      montoUSD: pago.equivalenteAbonadoBase,
      montoBs: this.calcularMontoBsPaciente(pago),
      cajaCerrada: pago.cajaCerrada
    });
  }

  abrirModalAnularProveedor(pago: PagoProveedor): void {
    this.modalErrorMessage.set(null);
    this.modalContext.set({
      tipo: 'proveedor',
      id: pago.id,
      documentoLabel: 'Nº Factura Compra',
      documentoNumero: pago.numeroFactura,
      titularLabel: 'Proveedor',
      titularNombre: pago.proveedorNombre,
      metodoPago: pago.metodoPago,
      referencia: pago.referencia,
      montoUSD: pago.montoAbonadoUSD,
      montoBs: pago.montoAbonadoBs
    });
  }

  cerrarModalAnular(): void {
    this.modalContext.set(null);
    this.modalErrorMessage.set(null);
    this.isDeletingModal.set(false);
  }

  confirmarAnulacionModal(motivoRaw: string): void {
    const ctx = this.modalContext();
    if (!ctx) return;

    const motivo = (motivoRaw ?? '').trim();
    if (!motivo) {
      this.modalErrorMessage.set('Debe escribir el motivo de la anulación antes de continuar.');
      return;
    }

    this.isDeletingModal.set(true);
    this.modalErrorMessage.set(null);

    if (ctx.tipo === 'paciente') {
      this.anulacionService.anularPagoPaciente(ctx.id, motivo).subscribe({
        next: (res) => {
          this.cerrarModalAnular();
          const sufijoCaja = res.cajaEstabaCerrada
            ? ' Arqueo de caja cerrada actualizado y log post-cierre registrado.'
            : ' Log de auditoría registrado.';
          this.bannerMessage.set({
            type: 'success',
            text: `Pago anulado exitosamente. Saldo pendiente de la cuenta: $${res.nuevoSaldoPendienteUSD.toFixed(2)} (${res.estadoCuentaPorCobrar}).${sufijoCaja}`
          });
          this.cargarPagosPacientes();
        },
        error: (err) => {
          this.isDeletingModal.set(false);
          this.modalErrorMessage.set(
            err?.error?.message || err?.error?.Error || 'No se pudo anular el pago seleccionado.'
          );
        }
      });
    } else {
      this.anulacionService.anularPagoProveedor(ctx.id, motivo).subscribe({
        next: () => {
          this.cerrarModalAnular();
          this.bannerMessage.set({
            type: 'success',
            text: `Abono de la factura ${ctx.documentoNumero} anulado correctamente y saldo recalculado.`
          });
          this.cargarPagosProveedores();
        },
        error: (err) => {
          this.isDeletingModal.set(false);
          this.modalErrorMessage.set(
            err?.error?.message || err?.error?.Error || 'No se pudo anular el abono al proveedor.'
          );
        }
      });
    }
  }

  restaurarPagoPaciente(pago: PagoPacienteAuditoria): void {
    this.isProcessingAction.set(pago.id);
    this.bannerMessage.set(null);
    this.anulacionService.restaurarPagoPaciente(pago.id).subscribe({
      next: () => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'success',
          text: `Cobro de ${pago.pacienteNombre} ($${pago.equivalenteAbonadoBase.toFixed(2)}) restaurado exitosamente.`
        });
        this.cargarPagosAnulados();
      },
      error: (err) => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'error',
          text: err?.error?.message || 'Error al restaurar el cobro de paciente.'
        });
      }
    });
  }

  restaurarPagoProveedor(pago: PagoProveedor): void {
    this.isProcessingAction.set(pago.id);
    this.bannerMessage.set(null);
    this.anulacionService.restaurarPagoProveedor(pago.id).subscribe({
      next: () => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'success',
          text: `Abono de factura ${pago.numeroFactura} ($${pago.montoAbonadoUSD.toFixed(2)}) restaurado exitosamente.`
        });
        this.cargarPagosAnulados();
      },
      error: (err) => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'error',
          text: err?.error?.message || 'Error al restaurar el abono al proveedor.'
        });
      }
    });
  }

  restaurarOrdenCompra(orden: OrdenCompraInventario): void {
    this.isProcessingAction.set(orden.id);
    this.bannerMessage.set(null);
    this.cuentasService.restaurarOrden(orden.id).subscribe({
      next: () => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'success',
          text: `La factura N° ${orden.numeroFactura} (${orden.proveedorNombre}) fue restaurada junto con su stock y saldos.`
        });
        this.cargarOrdenesAnuladas();
      },
      error: (err) => {
        this.isProcessingAction.set(null);
        this.bannerMessage.set({
          type: 'error',
          text: err?.error?.message || 'Error al restaurar la orden de compra.'
        });
      }
    });
  }
}
