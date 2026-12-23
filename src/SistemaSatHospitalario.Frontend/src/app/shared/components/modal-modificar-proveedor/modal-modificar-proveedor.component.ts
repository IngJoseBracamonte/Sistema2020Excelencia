import { Component, input, output, signal, effect } from '@angular/core';
import { CommonModule, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Building2, X, AlertCircle } from 'lucide-angular';
import { OrdenCompraInventario } from '../../../core/models/cuentas-por-pagar.model';
import { Proveedor } from '../../../core/models/inventory.model';

@Component({
  selector: 'app-modal-modificar-proveedor',
  standalone: true,
  imports: [CommonModule, FormsModule, DecimalPipe, LucideAngularModule],
  templateUrl: './modal-modificar-proveedor.component.html'
})
export class ModalModificarProveedorComponent {
  public readonly orden = input<OrdenCompraInventario | null>(null);
  public readonly proveedores = input<Proveedor[]>([]);
  public readonly isOpen = input<boolean>(false);
  public readonly isSaving = input<boolean>(false);
  public readonly errorMessage = input<string | null>(null);

  public readonly dismissRequested = output<void>();
  public readonly confirm = output<{ nuevoProveedorId: string; motivo: string }>();

  public readonly nuevoProveedorId = signal<string>('');
  public readonly motivo = signal<string>('');

  readonly icons = {
    Building2,
    X,
    AlertCircle
  };

  constructor() {
    effect(() => {
      const ord = this.orden();
      if (ord) {
        this.nuevoProveedorId.set(ord.proveedorId || '');
        this.motivo.set('');
      }
    });
  }

  public onClose(): void {
    this.dismissRequested.emit();
  }

  public onConfirm(): void {
    const provId = this.nuevoProveedorId();
    if (!provId) return;
    this.confirm.emit({
      nuevoProveedorId: provId,
      motivo: this.motivo().trim()
    });
  }
}

