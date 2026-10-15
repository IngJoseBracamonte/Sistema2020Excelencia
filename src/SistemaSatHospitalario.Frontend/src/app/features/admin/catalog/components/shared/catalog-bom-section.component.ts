import { Component, input } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Package, Search, Plus, Trash2 } from 'lucide-angular';
import { BaseCatalogEditComponent } from '../base-catalog-edit.component';

@Component({
  selector: 'app-catalog-bom-section',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <fieldset class="bg-slate-800/50 border border-slate-700/50 rounded-xl p-5">
      <legend class="text-sm font-medium text-slate-300 mb-4 flex items-center justify-between">
        <span class="flex items-center gap-2">
          <lucide-icon [img]="icons.Package" [size]="16" class="text-violet-400" />
          Receta de Insumos (BOM)
        </span>
        <span class="text-xs text-slate-500">{{ parent().bomLines().length }} insumo(s)</span>
      </legend>

      <!-- Search & Add -->
      <div class="relative mb-4">
        <lucide-icon [img]="icons.Search" [size]="18" class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500" />
        <input aria-label="Buscar insumo para agregar a la receta"
          type="text"
          [ngModel]="parent().insumoSearchQuery()"
          (ngModelChange)="parent().insumoSearchQuery.set($event)"
          (focus)="parent().showInsumoDropdown.set(true)"
          (blur)="parent().onInsumoBlur()"
          (input)="parent().showInsumoDropdown.set(true)"
          class="w-full pl-10 pr-3 py-2 bg-slate-900 border border-slate-700 rounded-lg text-slate-100 placeholder-slate-500 focus:border-violet-500 focus:ring-1 focus:ring-violet-500 transition"
          [placeholder]="searchPlaceholder()"
        />
        @if (parent().showInsumoDropdown() && parent().filteredInsumos().length > 0) {
          <div class="absolute top-full left-0 right-0 mt-1 bg-slate-800 border border-slate-700 rounded-lg shadow-lg z-20 max-h-60 overflow-y-auto">
            @for (insumo of parent().filteredInsumos(); track insumo.id) {
              <button
                type="button"
                (click)="parent().addInsumoToBOM(insumo)"
                class="w-full px-3 py-2 text-left hover:bg-slate-700/50 flex items-center gap-3 border-b border-slate-700/50 last:border-0"
              >
                <div class="w-8 h-8 rounded-lg bg-violet-500/10 border border-violet-500/20 flex items-center justify-center flex-shrink-0">
                  <lucide-icon [img]="icons.Package" [size]="16" class="text-violet-400" />
                </div>
                <div class="flex-1 min-w-0">
                  <p class="text-sm font-medium text-slate-100 truncate">{{ insumo.nombre }}</p>
                  <p class="text-xs text-slate-500">{{ insumo.codigo }} • Stock: {{ insumo.stockActual }} {{ insumo.unidadMedidaBase }}</p>
                </div>
                <lucide-icon [img]="icons.Plus" [size]="16" class="text-slate-500" />
              </button>
            }
          </div>
        }
      </div>

      <!-- BOM Table -->
      @if (parent().bomLines().length > 0) {
        <div class="overflow-x-auto">
          <table class="w-full text-sm">
            <thead>
              <tr class="text-left text-xs text-slate-500 uppercase tracking-wider border-b border-slate-700/50">
                <th class="pb-2">Insumo</th>
                <th class="pb-2 w-28">Código</th>
                <th class="pb-2 w-24 text-center">Cantidad</th>
                <th class="pb-2 w-28 text-center">Unidad</th>
                <th class="pb-2 w-12"></th>
              </tr>
            </thead>
            <tbody>
              @for (line of parent().bomLines(); track line.insumoId; let i = $index) {
                <tr class="border-b border-slate-700/30 hover:bg-slate-700/30 transition-colors">
                  <td class="py-3">
                    <div class="flex items-center gap-2">
                      <div class="w-6 h-6 rounded bg-violet-500/10 border border-violet-500/20 flex items-center justify-center">
                        <lucide-icon [img]="icons.Package" [size]="12" class="text-violet-400" />
                      </div>
                      <span class="text-slate-100 font-medium">{{ line.insumoNombre }}</span>
                    </div>
                  </td>
                  <td class="py-3 text-slate-400 font-mono text-xs">{{ line.insumoCodigo }}</td>
                  <td class="py-3 text-center">
                    <input aria-label="Cantidad o monto"
                      type="number"
                      min="0"
                      step="0.01"
                      [value]="line.cantidad"
                      (change)="parent().updateBOMCantidad(i, $any($event.target).valueAsNumber)"
                      class="w-20 px-2 py-1 bg-slate-900 border border-slate-700 rounded text-slate-100 text-center focus:border-violet-500 focus:ring-1 focus:ring-violet-500"
                    />
                  </td>
                  <td class="py-3 text-center text-slate-400 text-xs">{{ line.unidadMedida }}</td>
                  <td class="py-3 text-center">
                    <button
                      type="button"
                      (click)="parent().removeBOMLine(i)"
                      class="p-1.5 text-slate-500 hover:text-rose-400 hover:bg-rose-500/10 rounded transition-colors"
                      aria-label="Eliminar insumo"
                    >
                      <lucide-icon [img]="icons.Trash2" [size]="16" />
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <div class="text-center py-8 text-slate-500 border-2 border-dashed border-slate-700/50 rounded-lg">
          <lucide-icon [img]="icons.Package" [size]="32" class="mx-auto mb-2 text-slate-600" />
          <p class="text-sm">{{ emptyTitle() }}</p>
          <p class="text-xs mt-1">{{ emptySubtitle() }}</p>
        </div>
      }
    </fieldset>
  `
})
export class CatalogBomSectionComponent {
  public readonly parent = input.required<BaseCatalogEditComponent>();
  public readonly searchPlaceholder = input<string>('Buscar insumo para agregar...');
  public readonly emptyTitle = input<string>('No hay insumos configurados para este servicio');
  public readonly emptySubtitle = input<string>('Agregue insumos, medicamentos o materiales requeridos');
  protected readonly icons = { Package, Search, Plus, Trash2 } as const;
}
