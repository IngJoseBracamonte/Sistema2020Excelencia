import { Component, Input, Output, EventEmitter, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, LogOut, X } from 'lucide-angular';

@Component({
  selector: 'app-modal-alta-medica',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <div *ngIf="visible" class="fixed inset-0 z-[120] flex items-center justify-center p-4">
      <div (keydown.enter)="onClose()" tabindex="0" role="button" aria-label="Cerrar modal" class="absolute inset-0 bg-slate-950/90 backdrop-blur-md" (click)="onClose()"></div>
      <div class="relative bg-surface-card border border-rose-500/30 rounded-[2rem] p-8 max-w-lg w-full shadow-2xl space-y-6">
        <div class="flex items-center justify-between border-b border-white/5 pb-4">
          <div class="flex items-center space-x-3">
            <div class="h-10 w-10 bg-rose-500/10 text-rose-500 rounded-xl flex items-center justify-center border border-rose-500/20">
              <lucide-icon [name]="icons.LogOut" class="w-5 h-5"></lucide-icon>
            </div>
            <div>
              <h3 class="text-sm font-black text-white uppercase tracking-wider">Registrar Alta Médica</h3>
              <p class="text-[9px] text-slate-400 uppercase font-mono">{{ pacienteNombre }}</p>
            </div>
          </div>
          <button type="button" (click)="onClose()" class="text-slate-500 hover:text-white">
            <lucide-icon [name]="icons.X" class="w-5 h-5"></lucide-icon>
          </button>
        </div>

        <div class="space-y-4">
          <div>
            <span class="block text-[9px] font-black text-slate-400 uppercase tracking-widest mb-1">Tipo de Alta Médica</span>
            <div class="grid grid-cols-3 gap-2">
              <button type="button" (click)="tipoAlta.set(0)"
                [class]="tipoAlta() === 0 ? 'bg-emerald-600 text-white border-emerald-500' : 'bg-black/40 text-slate-400 border-white/10'"
                class="py-3 border rounded-xl font-black text-[9px] uppercase tracking-widest transition-all">
                🟢 Normal
              </button>
              <button type="button" (click)="tipoAlta.set(1)"
                [class]="tipoAlta() === 1 ? 'bg-amber-600 text-white border-amber-500' : 'bg-black/40 text-slate-400 border-white/10'"
                class="py-3 border rounded-xl font-black text-[9px] uppercase tracking-widest transition-all">
                🟠 Voluntaria
              </button>
              <button type="button" (click)="tipoAlta.set(2)"
                [class]="tipoAlta() === 2 ? 'bg-rose-600 text-white border-rose-500' : 'bg-black/40 text-slate-400 border-white/10'"
                class="py-3 border rounded-xl font-black text-[9px] uppercase tracking-widest transition-all">
                🔴 Defunción
              </button>
            </div>
          </div>

          <div>
            <span class="block text-[9px] font-black text-slate-400 uppercase tracking-widest mb-1">Observaciones / Justificación Médica</span>
            <textarea aria-label="Detalles de egreso o indicaciones especiales" [ngModel]="observaciones()" (ngModelChange)="observaciones.set($event)" rows="3"
              placeholder="Detalles de egreso o indicaciones especiales..."
              class="w-full bg-black/40 border border-white/10 rounded-xl p-3 text-xs text-white outline-none focus:border-rose-500/40"></textarea>
          </div>
        </div>

        <div class="flex items-center justify-end space-x-3 pt-4 border-t border-white/5">
          <button type="button" (click)="onClose()"
            class="px-5 py-3 bg-white/5 hover:bg-white/10 text-slate-300 rounded-xl text-xs font-black uppercase tracking-widest">
            Cancelar
          </button>
          <button type="button" (click)="onConfirm()" [disabled]="isProcessing"
            class="px-6 py-3 bg-rose-600 hover:bg-rose-500 text-white rounded-xl text-xs font-black uppercase tracking-widest shadow-lg shadow-rose-600/20 active:scale-95 disabled:opacity-50">
            {{ isProcessing ? 'Procesando...' : 'Confirmar y Registrar Alta' }}
          </button>
        </div>
      </div>
    </div>
  `
})
export class ModalAltaMedicaComponent {
  readonly icons = { LogOut, X };

  @Input() visible: boolean = false;
  @Input() pacienteNombre: string = '';
  @Input() isProcessing: boolean = false;

  @Output() dismissRequested = new EventEmitter<void>();
  @Output() confirm = new EventEmitter<{ tipo: number; observaciones: string }>();

  public tipoAlta = signal<number>(0);
  public observaciones = signal<string>('');

  onClose(): void {
    this.dismissRequested.emit();
  }

  onConfirm(): void {
    this.confirm.emit({
      tipo: this.tipoAlta(),
      observaciones: this.observaciones()
    });
  }
}
