import { Component, Input, Output, EventEmitter, signal, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Trash2, X, AlertCircle, AlertTriangle } from 'lucide-angular';

export interface AnulacionPagoModalContext {
  tipo: 'paciente' | 'proveedor';
  id: string;
  documentoLabel: string;
  documentoNumero: string;
  titularLabel: string;
  titularNombre: string;
  metodoPago: string;
  referencia: string;
  montoUSD: number;
  montoBs?: number | null;
  cajaCerrada?: boolean;
}

@Component({
  selector: 'app-modal-anular-pago',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './modal-anular-pago.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ModalAnularPagoComponent {
  private _isOpen = false;

  @Input()
  get isOpen(): boolean {
    return this._isOpen;
  }
  set isOpen(value: boolean) {
    if (value && !this._isOpen) {
      this.motivo.set('');
    }
    if (!value) {
      this.motivo.set('');
    }
    this._isOpen = value;
  }

  @Input() contexto: AnulacionPagoModalContext | null = null;
  @Input() isDeleting = false;
  @Input() errorMessage: string | null = null;

  @Output() readonly confirm = new EventEmitter<string>();
  @Output() readonly dismissRequested = new EventEmitter<void>();

  public readonly motivo = signal<string>('');

  public readonly icons = {
    Trash2,
    X,
    AlertCircle,
    AlertTriangle
  };

  onConfirm(): void {
    this.confirm.emit(this.motivo());
  }

  onClose(): void {
    this.motivo.set('');
    this.dismissRequested.emit();
  }
}
