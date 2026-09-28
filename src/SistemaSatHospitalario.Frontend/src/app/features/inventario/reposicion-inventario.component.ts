import { Component, ChangeDetectionStrategy, inject, signal, computed, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule } from 'lucide-angular';
import { InventoryService } from '../../core/services/inventory.service';
import { Insumo, ItemTransferenciaReposicion, TransferenciaReposicionItem } from '../../core/models/inventory.model';
import { AreaClinica, MultiSedeService, Sede } from '../../core/services/multi-sede.service';

@Component({
  selector: 'app-reposicion-inventario',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="space-y-6 animate-fade-in">
      <!-- Encabezado de la Sección -->
      <div class="bg-gray-900/60 border border-gray-800/80 rounded-2xl p-5 backdrop-blur-md shadow-xl flex flex-wrap items-center justify-between gap-4">
        <div class="flex items-center gap-3">
          <div class="p-3 bg-emerald-500/10 border border-emerald-500/20 rounded-2xl text-emerald-400">
            <lucide-icon name="repeat" class="w-6 h-6"></lucide-icon>
          </div>
          <div>
            <h2 class="text-base font-bold text-white uppercase tracking-wider">Apartado de Reposición e Intercambio de Insumos</h2>
            <p class="text-xs text-gray-400">Gestión de reposiciones, devoluciones de insumos y transferencias de múltiples ítems con observaciones individuales</p>
          </div>
        </div>

        <button
          (click)="cargarHistorial()"
          class="px-3.5 py-2 bg-gray-800 hover:bg-gray-700 text-gray-300 rounded-xl text-xs font-semibold transition flex items-center gap-1.5"
        >
          <lucide-icon name="refresh-cw" class="w-3.5 h-3.5"></lucide-icon>
          Actualizar Historial
        </button>
      </div>

      <!-- Formulario de Reposición / Intercambio Multi-Sede -->
      <div class="bg-gray-900/60 border border-gray-800/80 rounded-2xl p-6 backdrop-blur-md shadow-xl space-y-6">
        <div class="flex items-center justify-between border-b border-gray-800 pb-3">
          <h3 class="text-xs font-bold text-gray-300 uppercase tracking-wider flex items-center gap-2">
            <lucide-icon name="arrow-left-right" class="w-4 h-4 text-sky-400"></lucide-icon>
            Registrar Operación de Reposición o Cambio de Insumo
          </h3>
          <span class="text-xs font-mono px-2.5 py-1 rounded-lg bg-sky-500/10 border border-sky-500/20 text-sky-300">
            {{ itemsTransferencia().length }} Insumo(s) en lista
          </span>
        </div>

        <!-- Parámetros Generales de la Operación -->
        <div class="grid grid-cols-1 md:grid-cols-3 gap-4 bg-gray-950/40 p-4 rounded-xl border border-gray-800/60">
          <!-- Sede / Sub-Área Origen -->
          <div>
            <label class="text-[11px] font-semibold text-gray-400 block mb-1.5">Sede / Sub-Área Origen</label>
            <select
              [ngModel]="sedeOrigenId"
              (ngModelChange)="onSedeOrigenChange($event)"
              class="w-full bg-gray-950 border border-gray-800 rounded-xl p-2.5 text-xs text-white focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
            >
              @for (s of sedes(); track s.id) {
                <option [value]="s.id">{{ etiquetaAreaYSubAreas(s) }}</option>
              }
            </select>
          </div>

          <!-- Sede / Sub-Área Destino -->
          <div>
            <label class="text-[11px] font-semibold text-gray-400 block mb-1.5">Sede / Sub-Área Destino</label>
            <select
              [(ngModel)]="sedeDestinoId"
              class="w-full bg-gray-950 border border-gray-800 rounded-xl p-2.5 text-xs text-white focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
            >
              @for (s of sedes(); track s.id) {
                <option [value]="s.id">{{ etiquetaAreaYSubAreas(s) }}</option>
              }
            </select>
          </div>

          <!-- Motivo de la Operación -->
          <div>
            <label class="text-[11px] font-semibold text-gray-400 block mb-1.5">Motivo de la Operación</label>
            <select
              [(ngModel)]="motivoOperacion"
              class="w-full bg-gray-950 border border-gray-800 rounded-xl p-2.5 text-xs text-white focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
            >
              <option value="Devolución por Talla / Calibre Incorrecto">Devolución por Talla / Calibre</option>
              <option value="Reposición por Insumo Dañado o Vencido">Reposición por Insumo Dañado</option>
              <option value="Transferencia Inter-Sede Operativa">Transferencia Inter-Sede</option>
              <option value="Reingreso Sobrante de Quirófano">Reingreso de Quirófano</option>
              <option value="Ajuste de Auditoría de Inventario">Ajuste de Auditoría</option>
            </select>
          </div>
        </div>

        <!-- Entrada de Insumo Individual con su Observación Específica -->
        <div class="bg-gray-950/60 p-4 rounded-xl border border-gray-800/80 space-y-3">
          <div class="flex items-center justify-between">
            <div class="flex items-center gap-2">
              <lucide-icon name="plus-circle" class="w-4 h-4 text-emerald-400"></lucide-icon>
              <h4 class="text-xs font-semibold text-gray-200 uppercase tracking-wider">Agregar Insumo a la Lista de Transferencia</h4>
            </div>
            <!-- Toggle Solo con Stock en Origen -->
            <button
              type="button"
              (click)="soloConExistencia.set(!soloConExistencia())"
              [ngClass]="soloConExistencia() ? 'bg-emerald-500/20 text-emerald-400 border-emerald-500/30' : 'bg-gray-900 text-gray-400 border-gray-800'"
              class="px-2.5 py-1 rounded-lg border text-[11px] font-bold transition flex items-center gap-1.5"
            >
              <span class="w-1.5 h-1.5 rounded-full" [class.bg-emerald-400]="soloConExistencia()" [class.bg-gray-500]="!soloConExistencia()"></span>
              {{ soloConExistencia() ? 'Solo con Stock en Origen' : 'Todos los Insumos' }}
            </button>
          </div>

          <div class="grid grid-cols-1 md:grid-cols-12 gap-3 items-end">
            <!-- Selector / Buscador de Insumo -->
            <div class="md:col-span-5 relative">
              <label class="text-[11px] font-semibold text-gray-400 block mb-1">Insumo o Medicamento</label>
              <input
                type="text"
                [ngModel]="insumoBusqueda()"
                (ngModelChange)="onBusquedaInsumoChange($event)"
                (focus)="mostrarSugerenciasInsumo.set(true)"
                (blur)="onBlurBusquedaInsumo()"
                placeholder="Buscar por nombre o escanear código..."
                class="w-full bg-gray-900 border border-gray-800 rounded-xl p-2 text-xs text-white placeholder-gray-500 focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
                autocomplete="off"
              />
              @if (mostrarSugerenciasInsumo() && sugerenciasInsumo().length > 0) {
                <div class="absolute z-50 left-0 right-0 mt-1 bg-gray-900 border border-gray-700 rounded-xl shadow-2xl max-h-60 overflow-y-auto">
                  @for (ins of sugerenciasInsumo(); track ins.id) {
                    <button
                      type="button"
                      (mousedown)="seleccionarInsumo(ins)"
                      class="w-full text-left px-3 py-2 text-xs hover:bg-sky-500/10 border-b border-gray-800/60 last:border-0 transition"
                    >
                      <div class="flex items-center justify-between">
                        <span class="font-bold text-white block">{{ ins.nombre }}</span>
                        <span
                          [ngClass]="ins.stockActual > 0 ? 'text-emerald-400 bg-emerald-500/10 border-emerald-500/20' : 'text-rose-400 bg-rose-500/10 border-rose-500/20'"
                          class="text-[10px] px-1.5 py-0.5 rounded border font-mono">
                          Stock Origen: {{ ins.stockActual }}
                        </span>
                      </div>
                      <span class="text-[10px] text-gray-400 font-mono">{{ ins.codigo }}</span>
                    </button>
                  }
                </div>
              }
              @if (mostrarSugerenciasInsumo() && insumoBusqueda().length > 0 && sugerenciasInsumo().length === 0) {
                <div class="absolute z-50 left-0 right-0 mt-1 bg-gray-900 border border-gray-700 rounded-xl shadow-2xl p-3 text-xs text-gray-500">
                  No se encontraron insumos con ese código o nombre.
                </div>
              }
            </div>

            <!-- Cantidad -->
            <div class="md:col-span-2">
              <label class="text-[11px] font-semibold text-gray-400 block mb-1">Cantidad</label>
              <input
                type="number"
                min="1"
                [(ngModel)]="cantidadActual"
                class="w-full bg-gray-900 border border-gray-800 rounded-xl p-2 text-xs text-white font-mono focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
              />
            </div>

            <!-- Observación Individual -->
            <div class="md:col-span-3">
              <label class="text-[11px] font-semibold text-gray-400 block mb-1">Observación Individual</label>
              <input
                type="text"
                [(ngModel)]="observacionActual"
                placeholder="Ej. Cambio de talla 7.5 por 8.0..."
                class="w-full bg-gray-900 border border-gray-800 rounded-xl p-2 text-xs text-white placeholder-gray-500 focus:border-sky-500 focus:ring-1 focus:ring-sky-500 transition"
              />
            </div>

            <!-- Botón Agregar a la Lista -->
            <div class="md:col-span-2">
              <button
                type="button"
                (click)="agregarItem()"
                [disabled]="!insumoSeleccionado() || cantidadActual <= 0"
                class="w-full py-2 bg-sky-600 hover:bg-sky-500 disabled:opacity-40 disabled:hover:bg-sky-600 text-white font-semibold text-xs rounded-xl transition flex items-center justify-center gap-1.5 shadow"
              >
                <lucide-icon name="plus" class="w-3.5 h-3.5"></lucide-icon>
                Agregar a la Lista
              </button>
            </div>
          </div>
        </div>

        <!-- Tabla de N Insumos en la Lista -->
        <div class="space-y-2">
          <div class="flex items-center justify-between">
            <span class="text-xs font-semibold text-gray-300 uppercase tracking-wider flex items-center gap-1.5">
              <lucide-icon name="layers" class="w-3.5 h-3.5 text-sky-400"></lucide-icon>
              Insumos Seleccionados para Transferencia ({{ itemsTransferencia().length }})
            </span>
            @if (itemsTransferencia().length > 0) {
              <button
                type="button"
                (click)="limpiarLista()"
                class="text-[11px] text-rose-400 hover:text-rose-300 font-semibold transition"
              >
                Limpiar Lista
              </button>
            }
          </div>

          <div class="border border-gray-800 rounded-xl overflow-hidden bg-gray-950/30">
            <table class="w-full text-left text-xs text-gray-300">
              <thead class="bg-gray-950/80 text-[10px] text-gray-400 uppercase tracking-wider border-b border-gray-800">
                <tr>
                  <th class="p-3 w-12 text-center">#</th>
                  <th class="p-3">Insumo / Medicamento</th>
                  <th class="p-3 w-28 text-center">Cantidad</th>
                  <th class="p-3">Observaciones de Auditoría (Individual)</th>
                  <th class="p-3 w-16 text-center">Acciones</th>
                </tr>
              </thead>
              <tbody class="divide-y divide-gray-800/50">
                @if (itemsTransferencia().length === 0) {
                  <tr>
                    <td colspan="5" class="text-center py-8 text-gray-500 text-xs">
                      No hay insumos en la lista de transferencia. Busque un insumo arriba y presione "Agregar a la Lista".
                    </td>
                  </tr>
                }

                @for (item of itemsTransferencia(); track item.insumoId + '_' + $index; let i = $index) {
                  <tr class="hover:bg-gray-850/40 transition">
                    <td class="p-3 text-center text-[11px] font-mono text-gray-500">{{ i + 1 }}</td>
                    <td class="p-3">
                      <span class="font-bold text-white block">{{ item.insumoNombre }}</span>
                      <span class="text-[10px] text-gray-400 font-mono">{{ item.insumoCodigo }}</span>
                    </td>
                    <td class="p-3 text-center">
                      <input
                        type="number"
                        min="1"
                        [ngModel]="item.cantidad"
                        (ngModelChange)="actualizarCantidadItem(i, $event)"
                        class="w-20 bg-gray-900 border border-gray-800 rounded-lg p-1.5 text-xs text-white font-mono text-center focus:border-sky-500 transition"
                      />
                    </td>
                    <td class="p-3">
                      <input
                        type="text"
                        [ngModel]="item.observaciones"
                        (ngModelChange)="actualizarObservacionItem(i, $event)"
                        placeholder="Observación de auditoría para este insumo..."
                        class="w-full bg-gray-900 border border-gray-800 rounded-lg p-1.5 text-xs text-white placeholder-gray-600 focus:border-sky-500 transition"
                      />
                    </td>
                    <td class="p-3 text-center">
                      <button
                        type="button"
                        (click)="eliminarItem(i)"
                        title="Eliminar de la lista"
                        class="p-1.5 text-rose-400 hover:text-rose-300 hover:bg-rose-500/10 rounded-lg transition"
                      >
                        <lucide-icon name="trash-2" class="w-4 h-4"></lucide-icon>
                      </button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>

        <!-- Alerta de Validación / Mensaje -->
        @if (mensajeFeedback()) {
          <div
            class="p-3 rounded-xl border text-xs font-semibold flex items-center gap-2 animate-fade-in"
            [ngClass]="esErrorFeedback() ? 'bg-rose-500/10 border-rose-500/20 text-rose-300' : 'bg-emerald-500/10 border-emerald-500/20 text-emerald-300'"
          >
            <lucide-icon [name]="esErrorFeedback() ? 'alert-octagon' : 'check-circle-2'" class="w-4 h-4"></lucide-icon>
            <span>{{ mensajeFeedback() }}</span>
          </div>
        }

        <!-- Botón de Ejecución -->
        <div class="flex justify-between items-center pt-2 border-t border-gray-800">
          <div class="text-xs text-gray-400">
            Total Insumos: <span class="text-white font-bold font-mono">{{ totalItems() }}</span> | 
            Total Unidades: <span class="text-sky-400 font-bold font-mono">{{ totalCantidad() }}</span>
          </div>

          <button
            (click)="ejecutarReposicion()"
            [disabled]="procesando() || itemsTransferencia().length === 0"
            class="px-5 py-2.5 bg-emerald-600 hover:bg-emerald-500 text-white rounded-xl text-xs font-bold transition flex items-center gap-2 shadow-lg shadow-emerald-900/30 disabled:opacity-50 disabled:hover:bg-emerald-600"
          >
            <lucide-icon name="check-check" class="w-4 h-4"></lucide-icon>
            {{ procesando() ? 'Procesando Transferencia en Lote...' : 'Confirmar y Actualizar Stock (' + itemsTransferencia().length + ' insumos)' }}
          </button>
        </div>
      </div>

      <!-- Tabla de Historial de Reposiciones y Transferencias -->
      <div class="bg-gray-900/60 border border-gray-800/80 rounded-2xl overflow-hidden backdrop-blur-md shadow-xl">
        <div class="p-4 border-b border-gray-800 flex justify-between items-center bg-gray-950/60">
          <div class="flex items-center gap-2">
            <lucide-icon name="history" class="w-4 h-4 text-sky-400"></lucide-icon>
            <h3 class="text-xs font-bold text-white uppercase tracking-wider">Historial de Reposiciones y Transferencias</h3>
          </div>
          <span class="text-xs font-mono font-bold text-gray-400">{{ historial().length }} Registros</span>
        </div>

        <div class="overflow-x-auto">
          <table class="w-full text-left text-xs text-gray-300">
            <thead class="bg-gray-950/80 text-[10px] text-gray-400 uppercase tracking-wider border-b border-gray-800">
              <tr>
                <th class="p-3.5">Fecha & Hora</th>
                <th class="p-3.5">Insumo</th>
                <th class="p-3.5">Origen (Descuento)</th>
                <th class="p-3.5">Destino (Ingreso)</th>
                <th class="p-3.5 text-center">Cantidad</th>
                <th class="p-3.5">Motivo</th>
                <th class="p-3.5">Observaciones de Auditoría</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-gray-800/60">
              @if (historial().length === 0) {
                <tr>
                  <td colspan="7" class="text-center py-10 text-gray-500 text-xs">
                    No se han registrado reposiciones o transferencias de insumos en el período.
                  </td>
                </tr>
              }

              @for (h of historial(); track h.id) {
                <tr class="hover:bg-gray-850/40 transition">
                  <td class="p-3.5 font-mono text-[11px] text-gray-400">
                    {{ h.fechaTransferencia | date:'dd/MM/yyyy hh:mm a' }}
                  </td>
                  <td class="p-3.5">
                    <span class="font-bold text-white block">{{ h.insumoNombre }}</span>
                    <span class="text-[10px] text-gray-500 font-mono">{{ h.insumoCodigo }}</span>
                  </td>
                  <td class="p-3.5">
                    <span class="text-rose-400 font-semibold bg-rose-500/10 px-2 py-0.5 rounded border border-rose-500/20">
                      {{ h.sedeOrigenNombre }}
                    </span>
                  </td>
                  <td class="p-3.5">
                    <span class="text-emerald-400 font-semibold bg-emerald-500/10 px-2 py-0.5 rounded border border-emerald-500/20">
                      {{ h.sedeDestinoNombre }}
                    </span>
                  </td>
                  <td class="p-3.5 text-center font-mono font-bold text-sky-400">
                    {{ h.cantidad }}
                  </td>
                  <td class="p-3.5">
                    <span class="text-[10px] font-bold text-amber-300 bg-amber-500/10 px-2 py-0.5 rounded border border-amber-500/20">
                      {{ h.motivo }}
                    </span>
                  </td>
                  <td class="p-3.5 text-gray-400 text-[11px]">
                    {{ h.observaciones || '-' }}
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `
})
export class ReposicionInventarioComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly multiSedeService = inject(MultiSedeService);

  catalogoInsumos = signal<Insumo[]>([]);
  sedes = signal<Sede[]>([]);
  subAreas = signal<AreaClinica[]>([]);
  historial = signal<TransferenciaReposicionItem[]>([]);

  // Parámetros de la operación general
  sedeOrigenId = '';
  sedeDestinoId = '';
  motivoOperacion = 'Devolución por Talla / Calibre Incorrecto';

  // N ítems en la lista de transferencia
  itemsTransferencia = signal<ItemTransferenciaReposicion[]>([]);

  // Parámetros temporales para agregar un insumo a la lista
  insumoSeleccionado = signal<Insumo | null>(null);
  cantidadActual = 1;
  observacionActual = '';

  procesando = signal<boolean>(false);
  mensajeFeedback = signal<string>('');
  esErrorFeedback = signal<boolean>(false);

  // Búsqueda de insumo por código o nombre (compatible con lector de código de barras)
  insumoBusqueda = signal<string>('');
  mostrarSugerenciasInsumo = signal<boolean>(false);

  soloConExistencia = signal<boolean>(true);

  sugerenciasInsumo = computed(() => {
    const term = this.insumoBusqueda().trim().toLowerCase();
    let catalogo = this.catalogoInsumos();
    if (this.soloConExistencia()) {
      catalogo = catalogo.filter(i => (i.stockActual ?? 0) > 0);
    }
    if (!term) return catalogo.slice(0, 50);
    return catalogo
      .filter(i =>
        i.nombre.toLowerCase().includes(term) ||
        (i.codigo && i.codigo.toLowerCase().includes(term))
      )
      .slice(0, 50);
  });

  totalItems = computed(() => this.itemsTransferencia().length);
  totalCantidad = computed(() =>
    this.itemsTransferencia().reduce((acc, it) => acc + (Number(it.cantidad) || 0), 0)
  );

  onBusquedaInsumoChange(valor: string) {
    this.insumoBusqueda.set(valor);
    this.mostrarSugerenciasInsumo.set(true);

    // Lector de código de barras: coincidencia exacta por código → selección automática
    const term = valor.trim().toLowerCase();
    if (term.length >= 4) {
      const exacto = this.catalogoInsumos().find(i => i.codigo && i.codigo.toLowerCase() === term);
      if (exacto) {
        this.seleccionarInsumo(exacto);
      }
    }
  }

  seleccionarInsumo(ins: Insumo) {
    this.insumoSeleccionado.set(ins);
    this.insumoBusqueda.set(`${ins.nombre} (${ins.codigo})`);
    this.mostrarSugerenciasInsumo.set(false);
  }

  onBlurBusquedaInsumo() {
    setTimeout(() => this.mostrarSugerenciasInsumo.set(false), 200);
  }

  agregarItem() {
    const ins = this.insumoSeleccionado();
    if (!ins) return;

    const cant = Number(this.cantidadActual) || 1;
    if (cant <= 0) return;

    const nuevoItem: ItemTransferenciaReposicion = {
      insumoId: ins.id,
      insumoNombre: ins.nombre,
      insumoCodigo: ins.codigo,
      cantidad: cant,
      observaciones: this.observacionActual.trim() || undefined
    };

    this.itemsTransferencia.update(items => [...items, nuevoItem]);

    // Limpiar campos temporales para el siguiente insumo
    this.insumoSeleccionado.set(null);
    this.insumoBusqueda.set('');
    this.cantidadActual = 1;
    this.observacionActual = '';
  }

  eliminarItem(index: number) {
    this.itemsTransferencia.update(items => items.filter((_, i) => i !== index));
  }

  actualizarCantidadItem(index: number, cantidad: number) {
    const cant = Number(cantidad);
    this.itemsTransferencia.update(items =>
      items.map((item, i) => i === index ? { ...item, cantidad: cant > 0 ? cant : 1 } : item)
    );
  }

  actualizarObservacionItem(index: number, obs: string) {
    this.itemsTransferencia.update(items =>
      items.map((item, i) => i === index ? { ...item, observaciones: obs } : item)
    );
  }

  limpiarLista() {
    this.itemsTransferencia.set([]);
  }

  ngOnInit() {
    this.cargarDatosMaestros();
    this.cargarHistorial();
  }

  cargarDatosMaestros() {
    this.multiSedeService.getSedes().subscribe(sedes => {
      this.sedes.set(sedes || []);
      if (sedes && sedes.length >= 2) {
        this.sedeOrigenId = sedes[0].id;
        this.sedeDestinoId = sedes[1].id;
      } else if (sedes && sedes.length === 1) {
        this.sedeOrigenId = sedes[0].id;
        this.sedeDestinoId = sedes[0].id;
      }
      this.cargarInsumosPorSede(this.sedeOrigenId);
    });

    this.multiSedeService.getAreasClinicas().subscribe(areas => {
      this.subAreas.set((areas || []).filter(area => area.activo !== false));
    });
  }

  cargarInsumosPorSede(sedeId?: string) {
    this.inventoryService.getInsumos(true, undefined, sedeId).subscribe(ins => {
      this.catalogoInsumos.set(ins || []);
    });
  }

  onSedeOrigenChange(nuevaSedeId: string) {
    this.sedeOrigenId = nuevaSedeId;
    this.insumoSeleccionado.set(null);
    this.insumoBusqueda.set('');
    this.cargarInsumosPorSede(nuevaSedeId);
  }

  etiquetaAreaYSubAreas(sede: Sede): string {
    const subAreas = this.subAreas()
      .filter(area => area.sedeId === sede.id || area.sedeNombre === sede.nombre)
      .map(area => area.nombre);
    const area = sede.esPrincipal ? `${sede.nombre} (Almacén Principal)` : sede.nombre;

    return subAreas.length > 0
      ? `Área: ${area} | Subáreas: ${subAreas.join(', ')}`
      : `Área: ${area}`;
  }

  cargarHistorial() {
    this.inventoryService.getReposicionesHistorial().subscribe(items => {
      this.historial.set(items || []);
    });
  }

  ejecutarReposicion() {
    this.mensajeFeedback.set('');
    this.esErrorFeedback.set(false);

    const items = this.itemsTransferencia();
    if (items.length === 0) {
      this.mostrarMensaje('Debe agregar al menos un insumo a la lista de transferencia.', true);
      return;
    }

    if (!this.sedeOrigenId || !this.sedeDestinoId) {
      this.mostrarMensaje('Debe seleccionar sede de origen y sede de destino.', true);
      return;
    }

    if (this.sedeOrigenId === this.sedeDestinoId) {
      this.mostrarMensaje('La sede de origen y la de destino deben ser distintas para realizar una transferencia.', true);
      return;
    }

    this.procesando.set(true);
    this.inventoryService.procesarReposicion({
      sedeOrigenId: this.sedeOrigenId,
      sedeDestinoId: this.sedeDestinoId,
      motivo: this.motivoOperacion,
      items: items.map(item => ({
        insumoId: item.insumoId,
        insumoNombre: item.insumoNombre,
        insumoCodigo: item.insumoCodigo,
        cantidad: item.cantidad,
        observaciones: item.observaciones
      }))
    }).subscribe({
      next: () => {
        this.procesando.set(false);
        this.mostrarMensaje(`Reposición / Transferencia de ${items.length} insumo(s) procesada exitosamente. Stock actualizado en ambas sedes.`, false);
        this.limpiarLista();
        this.cargarHistorial();
        this.cargarInsumosPorSede(this.sedeOrigenId);
      },
      error: (err) => {
        this.procesando.set(false);
        this.mostrarMensaje(err.error?.message || 'Error al procesar la reposición.', true);
      }
    });
  }

  private mostrarMensaje(msg: string, esError: boolean) {
    this.mensajeFeedback.set(msg);
    this.esErrorFeedback.set(esError);
  }
}
