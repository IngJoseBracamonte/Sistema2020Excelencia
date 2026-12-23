import { Component, Input, Output, EventEmitter, signal, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Trash2, X, AlertCircle } from 'lucide-angular';
import { OrdenCompraInventario } from '../../../core/models/cuentas-por-pagar.model';

@Component({
  selector: 'app-modal-anular-orden-compra',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './modal-anular-orden-compra.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ModalAnularOrdenCompraComponent {
  @Input() isOpen = false;
  @Input() orden: OrdenCompraInventario | null = null;
  @Input() isDeleting = false;
  @Input() errorMessage: string | null = null;

  @Output() confirm = new EventEmitter<string>();
  @Output() dismissRequested = new EventEmitter<void>();

  public readonly motivo = signal<string>('');

  readonly icons = {
    Trash2,
    X,
    AlertCircle
  };

  onConfirm(): void {
    this.confirm.emit(this.motivo());
  }

  onClose(): void {
    this.motivo.set('');
    this.dismissRequested.emit();
  }
}

