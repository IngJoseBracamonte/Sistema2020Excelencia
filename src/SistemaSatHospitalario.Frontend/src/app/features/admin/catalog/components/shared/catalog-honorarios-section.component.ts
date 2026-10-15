import { Component, input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, UserCog, Search, Plus, Trash2 } from 'lucide-angular';
import { BaseCatalogEditComponent } from '../base-catalog-edit.component';

@Component({
  selector: 'app-catalog-honorarios-section',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <fieldset class="bg-slate-800/50 border border-slate-700/50 rounded-xl p-5">
      <legend class="text-sm font-medium text-slate-300 mb-4 flex items-center justify-between">
        <span class="flex items-center gap-2">
          <lucide-icon [img]="icons.UserCog" [size]="16" class="text-violet-400" />
          Honorarios Médicos Específicos
        </span>
        <span class="text-xs text-slate-500">{{ parent().honorariosMedicos().length }} médico(s) asignado(s)</span>
      </legend>

      <!-- Search & Add Médico -->
      <div class="relative mb-4">
        <lucide-icon [img]="icons.Search" [size]="18" class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500" />
        <input aria-label="Buscar médico para asignar honorario específico"
          type="text"
          [ngModel]="parent().medicoSearchQuery()"
          (ngModelChange)="parent().medicoSearchQuery.set($event)"
          (focus)="parent().showMedicoDropdown.set(true)"
          (blur)="parent().onMedicoBlur()"
          (input)="parent().showMedicoDropdown.set(true)"
          class="w-full pl-10 pr-3 py-2 bg-slate-900 border border-slate-700 rounded-lg text-slate-100 placeholder-slate-500 focus:border-violet-500 focus:ring-1 focus:ring-violet-500 transition"
          placeholder="Buscar médico para asignar honorario específico..."
        />
        @if (parent().showMedicoDropdown() && parent().filteredMedicos().length > 0) {
          <div class="absolute top-full left-0 right-0 mt-1 bg-slate-800 border border-slate-700 rounded-lg shadow-lg z-20 max-h-60 overflow-y-auto">
            @for (medico of parent().filteredMedicos(); track medico.id) {
              <button
                type="button"
                (click)="parent().addMedicoToHonorarios(medico, parent().honorarioBase())"
                class="w-full px-3 py-2 text-left hover:bg-slate-700/50 flex items-center justify-between border-b border-slate-700/50 last:border-0"
              >
                <div>
                  <p class="text-sm font-medium text-slate-100">{{ medico.nombre }}</p>
                  <p class="text-xs text-slate-500">{{ medico.especialidad || 'Especialista' }}</p>
                </div>
                <lucide-icon [img]="icons.Plus" [size]="16" class="text-slate-500" />
              </button>
            }
          </div>
        }
      </div>

      <!-- List of Assigned Doctor Fees -->
      @if (parent().honorariosMedicos().length > 0) {
        <div class="space-y-2">
          @for (h of parent().honorariosMedicos(); track h.medicoId) {
            <div class="flex items-center justify-between p-3 bg-slate-900 border border-slate-700 rounded-lg">
              <div>
                <p class="text-sm font-medium text-slate-100">{{ h.medicoNombre }}</p>
                <p class="text-xs text-slate-500">Honorario Específico</p>
              </div>
              <div class="flex items-center gap-3">
                <div class="relative w-32">
                  <span class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500 text-xs">$</span>
                  <input aria-label="Cantidad o monto"
                    type="number"
                    step="0.01"
                    min="0"
                    [value]="h.honorarioUsd"
                    (change)="parent().updateHonorarioUsd(h.medicoId, $any($event.target).valueAsNumber)"
                    class="w-full pl-6 pr-2 py-1.5 bg-slate-800 border border-slate-700 rounded text-slate-100 text-sm font-mono text-right focus:border-violet-500"
                  />
                </div>
                <button
                  type="button"
                  (click)="parent().removeHonorarioMedico(h.medicoId)"
                  class="p-1.5 text-slate-500 hover:text-rose-400 hover:bg-rose-500/10 rounded transition-colors"
                  aria-label="Eliminar honorario de médico"
                >
                  <lucide-icon [img]="icons.Trash2" [size]="16" />
                </button>
              </div>
            </div>
          }
        </div>
      } @else {
        <div class="text-center py-6 text-slate-500 border border-dashed border-slate-700/50 rounded-lg">
          <lucide-icon [img]="icons.UserCog" [size]="24" class="mx-auto text-slate-600 mb-2" />
          <p class="text-xs">Sin honorarios específicos asignados a médicos individuales</p>
          <p class="text-[10px] text-slate-600 mt-0.5">Se aplicará el Honorario Base predeterminado</p>
        </div>
      }
    </fieldset>
  `
})
export class CatalogHonorariosSectionComponent {
  public readonly parent = input.required<BaseCatalogEditComponent>();
  protected readonly icons = { UserCog, Search, Plus, Trash2 } as const;
}
