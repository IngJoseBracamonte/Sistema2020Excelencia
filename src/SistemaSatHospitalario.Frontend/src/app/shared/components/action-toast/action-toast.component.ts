import { Component, input, output } from '@angular/core';
import { CommonModule } from '@angular/common';
import { LucideAngularModule, Check, X } from 'lucide-angular';

@Component({
  selector: 'app-action-toast',
  standalone: true,
  imports: [CommonModule, LucideAngularModule],
  template: `
    <div class="fixed top-8 right-8 z-[110] space-y-4 max-w-sm pointer-events-none">
      <!-- Notificación de Éxito -->
      <div *ngIf="actionMessage()" 
           class="pointer-events-auto bg-[#0a0f1d]/90 backdrop-blur-2xl p-6 rounded-[1.5rem] border border-emerald-500/30 shadow-[0_20px_60px_-15px_rgba(16,185,129,0.3)] animate-toast-in flex items-center gap-4 group">
        <div class="h-10 w-10 bg-emerald-500 text-white rounded-xl flex items-center justify-center shadow-lg shadow-emerald-500/20 group-hover:scale-110 transition-transform">
          <lucide-icon [name]="icons.Check" class="w-6 h-6"></lucide-icon>
        </div>
        <div class="flex-1">
          <p class="text-[9px] font-black text-emerald-500 uppercase tracking-widest opacity-60">Operación Exitosa</p>
          <p class="text-sm font-black text-white leading-tight mt-0.5">{{ actionMessage() }}</p>
        </div>
        <button (click)="closeAction.emit()" class="text-slate-500 hover:text-white transition-colors" aria-label="Cerrar notificación">
          <lucide-icon [name]="icons.X" class="w-4 h-4"></lucide-icon>
        </button>
      </div>

      <!-- Notificación de Error -->
      <div *ngIf="errorMessage()" 
           class="pointer-events-auto bg-[#1a0f16]/90 backdrop-blur-2xl p-6 rounded-[1.5rem] border border-rose-500/30 shadow-[0_20px_60px_-15px_rgba(225,29,72,0.3)] animate-toast-in flex items-center gap-4 group">
        <div class="h-10 w-10 bg-rose-500 text-white rounded-xl flex items-center justify-center shadow-lg shadow-rose-500/20 group-hover:scale-110 transition-transform">
          <lucide-icon [name]="icons.X" class="w-6 h-6"></lucide-icon>
        </div>
        <div class="flex-1">
          <p class="text-[9px] font-black text-rose-500 uppercase tracking-widest opacity-60">Atención / Error</p>
          <p class="text-sm font-black text-white leading-tight mt-0.5">{{ errorMessage() }}</p>
        </div>
        <button (click)="closeError.emit()" class="text-slate-500 hover:text-white transition-colors" aria-label="Cerrar error">
          <lucide-icon [name]="icons.X" class="w-4 h-4"></lucide-icon>
        </button>
      </div>
    </div>
  `
})
export class ActionToastComponent {
  readonly actionMessage = input<string | null>(null);
  readonly errorMessage = input<string | null>(null);
  readonly closeAction = output<void>();
  readonly closeError = output<void>();

  readonly icons = {
    Check,
    X
  };
}
