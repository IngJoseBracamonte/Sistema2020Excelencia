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
        <div class="flex items-center justify-between w-full px-6 mb-2">
          <label for="fastChargeQuantityInput" class="text-[10px] uppercase font-black tracking-widest text-slate-500">Cantidad de Carga</label>
          @if (!isFractionable) {
            <span class="text-[9px] font-black uppercase px-2 py-0.5 rounded bg-amber-500/10 text-amber-400 border border-amber-500/20">
              Dosis Entera (Sin Decimales)
            </span>
          } @else {
            <span class="text-[9px] font-black uppercase px-2 py-0.5 rounded bg-cyan-500/10 text-cyan-400 border border-cyan-500/20">
              Fraccionable
            </span>
          }
        </div>
        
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
            aria-label="Cantidad de carga de insumo o servicio"
            [ngModel]="quantity"
            (ngModelChange)="onInputChange($event)"
            (keydown)="onKeyDown($event)"
            [step]="isFractionable ? '0.01' : '1'"
            [min]="isFractionable ? '0.01' : '1'"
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

  get isFractionable(): boolean {
    if (!this.permiteFraccionamiento) return false;
    const u = (this.unitLabel || '').trim().toUpperCase();
    if (u === 'UNIDAD' || u === 'UND' || u === 'UD' || u === 'U' || u === 'PZA' || u === 'PIEZA' || u === 'PIEZAS' || u === 'UNIDADES' || u === 'CAJA' || u === 'CAJAS' || u === 'FRASCO' || u === 'AMPOLLA' || u === 'BLISTER') {
      return false;
    }
    return true;
  }

  onKeyDown(event: KeyboardEvent) {
    if (!this.isFractionable) {
      if (event.key === '.' || event.key === ',' || event.key === 'e' || event.key === 'E' || event.key === '-' || event.key === '+') {
        event.preventDefault();
      }
    }
  }

  onInputChange(val: any) {
    if (val === null || val === undefined || val === '') return;
    let num = Number.parseFloat(val);
    if (Number.isNaN(num) || num <= 0) return;

    if (!this.isFractionable) {
      num = Math.max(1, Math.round(num));
    } else {
      num = Number.parseFloat(num.toFixed(2));
    }

    if (this.esInventariable && this.stockDisponible !== undefined && num > this.stockDisponible) {
      num = this.stockDisponible;
    }

    this.quantityChange.emit(num);
  }

  increment() {
    const step = this.isFractionable ? 0.1 : 1;
    const nextVal = this.isFractionable
      ? Number.parseFloat((this.quantity + step).toFixed(2))
      : Math.round(this.quantity + 1);

    if (this.esInventariable && this.stockDisponible !== undefined && nextVal > this.stockDisponible) {
      return;
    }
    this.quantityChange.emit(nextVal);
  }

  decrement() {
    if (!this.isFractionable) {
      if (this.quantity > 1) {
        this.quantityChange.emit(Math.round(this.quantity - 1));
      }
    } else {
      const step = 0.1;
      if (this.quantity > step) {
        this.quantityChange.emit(Number.parseFloat((this.quantity - step).toFixed(2)));
      }
    }
  }
}
