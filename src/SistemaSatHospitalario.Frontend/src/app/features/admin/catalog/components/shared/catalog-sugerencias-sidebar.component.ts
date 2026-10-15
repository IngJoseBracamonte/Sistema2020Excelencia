import { Component, input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Brain, Search, Check, X } from 'lucide-angular';
import { BaseCatalogEditComponent } from '../base-catalog-edit.component';

@Component({
  selector: 'app-catalog-sugerencias-sidebar',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <aside class="lg:col-span-1 space-y-4">
      <div class="bg-slate-800/50 border border-slate-700/50 rounded-xl p-5 sticky top-24">
        <h3 class="text-sm font-medium text-slate-300 mb-4 flex items-center gap-2">
          <lucide-icon [img]="icons.Brain" [size]="16" class="text-violet-400" />
          Sugerencias Vinculadas
        </h3>

        <!-- Search -->
        <div class="relative mb-4">
          <lucide-icon [img]="icons.Search" [size]="18" class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500" />
          <input aria-label="Buscar servicio"
            type="text"
            [ngModel]="parent().sugerenciasSearchQuery()"
            (ngModelChange)="parent().sugerenciasSearchQuery.set($event)"
            class="w-full pl-10 pr-3 py-2 bg-slate-900 border border-slate-700 rounded-lg text-slate-100 placeholder-slate-500 focus:border-violet-500 focus:ring-1 focus:ring-violet-500 transition"
            placeholder="Buscar servicio..."
          />
        </div>

        <!-- Available Services -->
        <div class="max-h-64 overflow-y-auto space-y-1.5 mb-4">
          @if (parent().filteredSugerencias().length === 0) {
            <div class="text-center py-6 text-slate-500">
              <lucide-icon [img]="icons.Brain" [size]="24" class="mx-auto text-slate-600 mb-2" />
              <p class="text-xs">No hay servicios disponibles</p>
            </div>
          } @else {
            @for (svc of parent().filteredSugerencias(); track svc.id) {
              <button
                type="button"
                (click)="parent().toggleSugerencia(svc.id)"
                [class]="parent().isSugerenciaSelected(svc.id)
                  ? 'bg-violet-500/10 border-violet-500/30'
                  : 'bg-slate-900/50 border-slate-700/50'"
                class="w-full p-2.5 rounded-lg border transition-all text-left hover:border-violet-500/50"
              >
                <div class="flex items-start gap-2">
                  <div class="w-4 h-4 mt-0.5 flex-shrink-0">
                    @if (parent().isSugerenciaSelected(svc.id)) {
                      <div class="w-4 h-4 rounded border-2 border-violet-500 flex items-center justify-center">
                        <lucide-icon [img]="icons.Check" [size]="8" class="text-violet-500" />
                      </div>
                    } @else {
                      <div class="w-4 h-4 rounded border-2 border-slate-600"></div>
                    }
                  </div>
                  <div class="flex-1 min-w-0">
                    <p class="text-xs font-medium text-slate-100 truncate">{{ svc.descripcion }}</p>
                    <p class="text-[10px] text-slate-500">{{ svc.codigo }}</p>
                    <span class="inline-block mt-1 px-1.5 py-0.5 text-[10px] rounded" [ngClass]="parent().getTipoColor(svc.tipo)">
                      {{ svc.tipo }}
                    </span>
                  </div>
                </div>
              </button>
            }
          }
        </div>

        <!-- Selected Chips -->
        @if (parent().selectedSugerenciasCards().length > 0) {
          <div class="pt-4 border-t border-slate-700/50">
            <h4 class="text-xs font-medium text-slate-400 mb-2 uppercase tracking-wide">Seleccionados ({{ parent().selectedSugerenciasCards().length }})</h4>
            <div class="flex flex-wrap gap-1.5 max-h-32 overflow-y-auto">
              @for (svc of parent().selectedSugerenciasCards(); track svc.id) {
                <span class="inline-flex items-center gap-1 px-2 py-1 bg-violet-500/10 border border-violet-500/30 rounded-full text-xs">
                  <span class="text-slate-100 truncate max-w-[100px]">{{ svc.descripcion }}</span>
                  <button
                    type="button"
                    (click)="parent().removeSugerencia(svc.id)"
                    class="text-violet-400 hover:text-violet-300 p-0.5"
                    aria-label="Quitar sugerencia"
                  >
                    <lucide-icon [img]="icons.X" [size]="10" />
                  </button>
                </span>
              }
            </div>
          </div>
        }
      </div>
    </aside>
  `
})
export class CatalogSugerenciasSidebarComponent {
  public readonly parent = input.required<BaseCatalogEditComponent>();
  protected readonly icons = { Brain, Search, Check, X } as const;
}
