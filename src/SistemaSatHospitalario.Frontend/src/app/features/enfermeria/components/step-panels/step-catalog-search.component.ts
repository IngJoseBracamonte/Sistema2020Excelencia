import { Component, Input, Output, EventEmitter } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ServicioCatalogo } from '../../enfermeria.component';
import { LucideAngularModule, Search, Filter, CheckCircle, Package } from 'lucide-angular';

@Component({
  selector: 'app-step-catalog-search',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <div class="space-y-4">
      <div class="flex flex-col sm:flex-row items-stretch sm:items-center gap-3">
        <div class="relative flex-1">
          <lucide-icon [name]="icons.Search" class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500 w-4 h-4 pointer-events-none"></lucide-icon>
          <input 
            type="text"
            id="fastChargeSearchInput"
            [ngModel]="searchTerm"
            (ngModelChange)="searchChange.emit($event)"
            class="w-full bg-slate-950/60 border border-slate-700 rounded-xl py-2.5 pl-10 pr-4 text-xs text-white focus:outline-none focus:border-indigo-500 placeholder-slate-500 font-medium"
            placeholder="Escriba código o nombre de insumo, medicamento o examen..."
            autocomplete="off"
          />
        </div>

        <!-- Filtro Toggle: Solo con Existencia -->
        <button
          type="button"
          id="btnToggleSoloConStock"
          (click)="toggleSoloConStock.emit(!soloConStock)"
          class="flex items-center justify-center gap-2 px-3.5 py-2.5 rounded-xl border text-[10px] font-bold tracking-wider uppercase transition-all select-none"
          [ngClass]="soloConStock ? 'bg-emerald-500/10 border-emerald-500/30 text-emerald-400' : 'bg-slate-900 border-slate-700 text-slate-400 hover:text-slate-200'"
          title="Alternar para ver solo ítems con stock disponible en esta sede o todo el catálogo"
        >
          <lucide-icon [name]="soloConStock ? icons.CheckCircle : icons.Filter" class="w-3.5 h-3.5"></lucide-icon>
          <span>Solo con Existencia</span>
        </button>
      </div>

      <!-- Autocomplete Dropdown list -->
      @if (filteredServices && filteredServices.length > 0) {
        <div class="bg-slate-900/90 border border-slate-800 rounded-2xl max-h-[340px] overflow-y-auto divide-y divide-slate-800/60 shadow-2xl backdrop-blur-md custom-scrollbar">
          @for (service of filteredServices; track service.id) {
            <div 
              (click)="itemSelected.emit(service)"
              class="p-3 hover:bg-white/5 cursor-pointer flex items-center justify-between gap-4 transition-colors duration-150"
            >
              <div class="min-w-0 flex-1">
                <div class="flex items-center gap-2 flex-wrap">
                  <span class="text-xs font-bold text-slate-100 truncate block">{{ service.descripcion }}</span>
                  
                  <!-- Badge Clasificación -->
                  <span class="text-[9px] font-black uppercase px-2 py-0.5 rounded tracking-wider"
                    [ngClass]="service.esInventariable ? 'bg-sky-500/10 text-sky-400 border border-sky-500/20' : 'bg-slate-800 text-slate-400 border border-slate-700'">
                    {{ service.tipo || (service.esInventariable ? 'INSUMO' : 'SERVICIO') }}
                  </span>

                  <!-- Badge de Stock en Sede si es inventariable -->
                  @if (service.esInventariable) {
                    @if ((service['stockDisponible'] !== undefined ? service['stockDisponible'] : (service.stockActual ?? 0)) > 5) {
                      <span class="text-[9px] font-black px-2 py-0.5 rounded bg-emerald-500/10 text-emerald-400 border border-emerald-500/20 flex items-center gap-1">
                        <span class="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse"></span>
                        Stock: {{ service['stockDisponible'] ?? service.stockActual }} {{ service.unidadMedida || 'UD' }}
                      </span>
                    } @else if ((service['stockDisponible'] !== undefined ? service['stockDisponible'] : (service.stockActual ?? 0)) > 0) {
                      <span class="text-[9px] font-black px-2 py-0.5 rounded bg-amber-500/10 text-amber-400 border border-amber-500/20 flex items-center gap-1">
                        <span class="w-1.5 h-1.5 rounded-full bg-amber-400"></span>
                        Stock Bajo: {{ service['stockDisponible'] ?? service.stockActual }} {{ service.unidadMedida || 'UD' }}
                      </span>
                    } @else {
                      <span class="text-[9px] font-black px-2 py-0.5 rounded bg-rose-500/10 text-rose-400 border border-rose-500/20">
                        Agotado en Sede
                      </span>
                    }
                  }

                  <!-- Badge si ya está en carrito -->
                  @if ((service['enCarrito'] || 0) > 0) {
                    <span class="text-[9px] font-bold px-1.5 py-0.5 rounded bg-indigo-500/15 text-indigo-300 border border-indigo-500/25">
                      {{ service['enCarrito'] }} en carro
                    </span>
                  }
                </div>
                <span class="text-[10px] text-slate-500 font-mono mt-0.5 block">{{ service.codigo }}</span>
              </div>

              @if (showMonetary) {
                <div class="text-right shrink-0">
                  <span class="text-xs font-mono font-bold text-indigo-400 block">\${{ service.precioUsd | number:'1.2-2' }}</span>
                  @if ((service.honorarioBase ?? 0) > 0) {
                    <span class="text-[9px] text-emerald-400">+\${{ service.honorarioBase }} Hon</span>
                  }
                </div>
              }
            </div>
          }
        </div>
      }
    </div>
  `
})
export class StepCatalogSearchComponent {
  @Input() searchTerm = '';
  @Input() filteredServices: ServicioCatalogo[] = [];
  @Input() soloConStock = true;
  @Input() sedeNombre = '';
  @Input() showMonetary = true;
  @Output() searchChange = new EventEmitter<string>();
  @Output() itemSelected = new EventEmitter<ServicioCatalogo>();
  @Output() toggleSoloConStock = new EventEmitter<boolean>();

  readonly icons = { Search, Filter, CheckCircle, Package };
}
