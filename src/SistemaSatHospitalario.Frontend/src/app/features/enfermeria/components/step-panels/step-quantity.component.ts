import { Component, Input, Output, EventEmitter } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AreaClinica } from '../../../../core/services/multi-sede.service';
import { LucideAngularModule, Plus, Minus, AlertTriangle, CheckCircle, Package } from 'lucide-angular';

@Component({
  selector: 'app-step-quantity',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <div class="space-y-4">
      <div>
        <label for="selectAreaClinicaFastCharge" class="text-[10px] uppercase font-black tracking-widest text-slate-400 block mb-1">Ubicación / Sede de Carga</label>
        <select 
          id="selectAreaClinicaFastCharge"
          [ngModel]="selectedAreaClinicaId"
          (ngModelChange)="areaSelected.emit($event)"
          class="w-full bg-slate-950/60 border border-slate-700 rounded-xl py-2 px-3 text-xs text-white focus:outline-none focus:border-indigo-500 font-semibold"
        >
          <option [value]="null">-- Seleccione Ubicación --</option>
          @for (a of areasClinicas; track a.id) {
            <option [value]="a.id">{{ a.nombre | uppercase }}</option>
          }
        </select>
      </div>

      <!-- Disponibilidad de Stock en Sede si es inventariable -->
      @if (esInventariable && stockDisponible !== undefined) {
        <div class="p-3.5 rounded-xl border flex items-center justify-between gap-3 text-xs"
          [ngClass]="stockDisponible > 5 ? 'bg-emerald-500/10 border-emerald-500/20 text-emerald-300' : (stockDisponible > 0 ? 'bg-amber-500/10 border-amber-500/20 text-amber-300' : 'bg-rose-500/10 border-rose-500/20 text-rose-300')">
          <div class="flex items-center gap-2">
            <lucide-icon [name]="stockDisponible > 0 ? icons.Package : icons.AlertTriangle" class="w-4 h-4 shrink-0"></lucide-icon>
            <span class="font-bold">Existencia en Sede Seleccionada:</span>
          </div>
          <span class="font-mono font-black text-sm">
            {{ stockDisponible }} {{ unitLabel }}
          </span>
        </div>
      }

      <!-- Cantidad Select Panel -->
      <div class="flex flex-col items-center py-4 bg-white/5 border border-white/5 rounded-2xl">
        <label class="text-[10px] uppercase font-black tracking-widest text-slate-500 mb-2">Cantidad de Carga</label>
        
        <div class="flex items-center gap-4">
          <button 
            type="button"
            (click)="decrement()"
            class="w-10 h-10 rounded-xl bg-slate-800 border border-slate-700 text-slate-200 hover:bg-slate-700 hover:border-slate-600 active:scale-95 transition-all flex items-center justify-center font-bold text-lg"
          >
            <lucide-icon [name]="icons.Minus" class="w-4 h-4"></lucide-icon>
          </button>
          
          <input 
            type="number"
            id="fastChargeQuantityInput"
            [ngModel]="quantity"
            (ngModelChange)="onInputChange($event)"
            [step]="permiteFraccionamiento ? '0.01' : '1'"
            min="0.01"
            [max]="esInventariable && stockDisponible !== undefined ? stockDisponible : null"
            class="w-24 text-center bg-slate-950 border border-slate-800 rounded-xl py-2 text-lg font-mono font-bold text-slate-200 focus:outline-none focus:border-indigo-500"
          />

          <button 
            type="button"
            (click)="increment()"
            [disabled]="esInventariable && stockDisponible !== undefined && quantity >= stockDisponible"
            class="w-10 h-10 rounded-xl bg-slate-800 border border-slate-700 text-slate-200 hover:bg-slate-700 hover:border-slate-600 active:scale-95 transition-all flex items-center justify-center font-bold text-lg disabled:opacity-30 disabled:pointer-events-none"
          >
            <lucide-icon [name]="icons.Plus" class="w-4 h-4"></lucide-icon>
          </button>
        </div>
        @if (unitLabel) {
          <span class="text-[10px] font-bold text-slate-400 mt-2 uppercase tracking-wide">Unidad: {{ unitLabel }}</span>
        }

        <!-- Alerta de Exceso de Existencia -->
        @if (esInventariable && stockDisponible !== undefined && quantity > stockDisponible) {
          <div class="mt-3 px-3 py-1.5 rounded-lg bg-rose-500/10 border border-rose-500/30 text-rose-400 text-[11px] font-bold flex items-center gap-1.5">
            <lucide-icon [name]="icons.AlertTriangle" class="w-3.5 h-3.5 shrink-0"></lucide-icon>
            <span>La cantidad ({{ quantity }}) excede la existencia disponible ({{ stockDisponible }}).</span>
          </div>
        }
      </div>

      <div class="p-3 bg-white/5 rounded-xl border border-white/5 flex items-center justify-between">
        <span class="text-xs font-bold text-slate-400">Total Estimado de Insumos:</span>
        <span class="text-base font-mono font-bold text-emerald-400">\${{ precioFinalCalculado | number:'1.2-2' }}</span>
      </div>
    </div>
  `
})
export class StepQuantityComponent {
  @Input() quantity = 1;
  @Input() unitLabel = 'UD';
  @Input() permiteFraccionamiento = false;
  @Input() areasClinicas: AreaClinica[] = [];
  @Input() selectedAreaClinicaId: string | null = null;
  @Input() precioFinalCalculado = 0;
  @Input() esInventariable = false;
  @Input() stockDisponible?: number;

  @Output() quantityChange = new EventEmitter<number>();
  @Output() areaSelected = new EventEmitter<string | null>();

  readonly icons = { Plus, Minus, AlertTriangle, CheckCircle, Package };

  onInputChange(val: any) {
    const num = Number.parseFloat(val);
    if (!Number.isNaN(num)) {
      this.quantityChange.emit(num);
    }
  }

  increment() {
    const step = this.permiteFraccionamiento ? 0.1 : 1;
    const nextVal = Number.parseFloat((this.quantity + step).toFixed(2));
    if (this.esInventariable && this.stockDisponible !== undefined && nextVal > this.stockDisponible) {
      return;
    }
    this.quantityChange.emit(nextVal);
  }

  decrement() {
    const step = this.permiteFraccionamiento ? 0.1 : 1;
    if (this.quantity > step) {
      this.quantityChange.emit(Number.parseFloat((this.quantity - step).toFixed(2)));
    }
  }
}
