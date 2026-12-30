import { Component, Input, Output, EventEmitter, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, Search, Filter, FilterX, X } from 'lucide-angular';
import { Medico } from '../../../../core/services/medico.service';
import { AreaClinica } from '../../../../core/services/multi-sede.service';

@Component({
  selector: 'app-step-doctor-select',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
    <div class="space-y-4">
      <div>
        <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-2 mb-1.5">
          <label for="selectMedicoFastCharge" class="text-[10px] uppercase font-black tracking-widest text-slate-400 block">
            {{ isDoctorRequired ? 'Médico Tratante (Obligatorio)' : 'Médico Tratante (Opcional - Para Asignación de Honorario)' }}
          </label>

          <!-- Botón de Quitar/Restaurar Filtro de Especialidad -->
          @if (tieneFiltroEspecialidadActivo()) {
            <button
              type="button"
              (click)="toggleMostrarTodos()"
              class="inline-flex items-center gap-1.5 text-[9px] font-black uppercase tracking-wider px-2.5 py-1 rounded-lg border transition-all cursor-pointer"
              [ngClass]="mostrarTodos() 
                ? 'bg-amber-500/10 border-amber-500/30 text-amber-300 hover:bg-amber-500/20' 
                : 'bg-indigo-500/10 border-indigo-500/30 text-indigo-300 hover:bg-indigo-500/20'"
              [attr.aria-label]="mostrarTodos() ? 'Restaurar filtro por especialidad' : 'Eliminar filtro de especialidad y ver todos los médicos'"
            >
              <lucide-icon [name]="mostrarTodos() ? icons.Filter : icons.FilterX" class="w-3 h-3"></lucide-icon>
              <span>{{ mostrarTodos() ? 'Restaurar Filtro Especialidad' : 'Eliminar Filtro (Ver Todos ' + totalMedicosDisponibles() + ')' }}</span>
            </button>
          }
        </div>

        <!-- Buscador por Nombre o Especialidad -->
        <div class="relative mb-2">
          <lucide-icon [name]="icons.Search" class="absolute left-3 top-1/2 -translate-y-1/2 text-slate-500 w-3.5 h-3.5 pointer-events-none"></lucide-icon>
          <input
            type="text"
            id="buscarMedicoInput"
            aria-label="Buscar médico por nombre o especialidad"
            [ngModel]="filtroBusqueda()"
            (ngModelChange)="filtroBusqueda.set($event)"
            placeholder="Buscar médico por nombre o especialidad (ej. Dra. Zea, Cirugía, Pediatría)..."
            class="w-full bg-slate-950/80 border border-slate-700/80 rounded-xl py-2 pl-9 pr-8 text-xs text-white focus:outline-none focus:border-indigo-500 placeholder-slate-500 font-medium"
            autocomplete="off"
          />
          @if (filtroBusqueda()) {
            <button
              type="button"
              (click)="filtroBusqueda.set('')"
              aria-label="Limpiar búsqueda"
              class="absolute right-2.5 top-1/2 -translate-y-1/2 text-slate-400 hover:text-white p-0.5 rounded cursor-pointer"
            >
              <lucide-icon [name]="icons.X" class="w-3.5 h-3.5"></lucide-icon>
            </button>
          }
        </div>

        <!-- Select de Médicos -->
        <select 
          id="selectMedicoFastCharge"
          aria-label="Médico Tratante"
          [ngModel]="selectedMedicoId"
          (ngModelChange)="onMedicoChange($event)"
          class="w-full bg-slate-950/60 border border-slate-700 rounded-lg py-2 px-3 text-xs text-white focus:outline-none focus:border-indigo-500"
        >
          <option [ngValue]="null">-- Sin Médico Asignado (Institucional / Clínica) --</option>
          @for (m of medicosVisibles(); track m.id) {
            <option [value]="m.id">{{ m.nombre | uppercase }} - {{ (m.especialidad || 'GENERAL') | uppercase }}</option>
          }
          @if (medicosVisibles().length === 0) {
            <option disabled [value]="null">-- No se encontraron médicos con esa búsqueda --</option>
          }
        </select>
        
        <!-- Estado informativo -->
        <div class="flex items-center justify-between text-[9px] text-slate-500 mt-1 px-1">
          <span>Mostrando {{ medicosVisibles().length }} de {{ totalMedicosDisponibles() }} médico(s)</span>
          @if (mostrarTodos() || filtroBusqueda()) {
            <span class="text-amber-400/80 font-semibold">Búsqueda global en catálogo completo</span>
          } @else if (tieneFiltroEspecialidadActivo()) {
            <span class="text-indigo-400/80 font-semibold">Filtrado por especialidad sugerida</span>
          }
        </div>
      </div>

      @if (showLocationSelector) {
      <div>
        <label for="selectAreaClinicaFastCharge" class="text-[10px] uppercase font-black tracking-widest text-slate-400 block mb-1">Ubicación / Sede de Atención</label>
        <select 
          id="selectAreaClinicaFastCharge"
          aria-label="Ubicación o Sede de Atención"
          [ngModel]="selectedAreaClinicaId"
          (ngModelChange)="areaSelected.emit($event)"
          class="w-full bg-slate-950/60 border border-slate-700 rounded-lg py-2 px-3 text-xs text-white focus:outline-none focus:border-indigo-500"
        >
          <option [value]="null">-- Seleccione Ubicación --</option>
          @for (a of areasClinicas; track a.id) {
            <option [value]="a.id">{{ a.nombre | uppercase }}</option>
          }
        </select>
      </div>
      }

      @if (showMonetary) {
        <div class="grid grid-cols-2 gap-4 pt-2">
          <div>
            <label for="inputPrecioBaseUSD" class="text-[9px] uppercase font-black tracking-widest text-slate-500 block mb-0.5">Precio Base USD</label>
            <input 
              type="number"
              id="inputPrecioBaseUSD"
              aria-label="Precio Base USD"
              [ngModel]="customPrecio"
              (ngModelChange)="precioChange.emit($event)"
              class="w-full bg-slate-950/60 border border-slate-700 rounded-lg py-2 px-3 text-xs text-white focus:outline-none focus:border-indigo-500 font-mono"
              placeholder="0.00"
            />
          </div>
          <div>
            <label for="inputHonorarioMedicoUSD" class="text-[9px] uppercase font-black tracking-widest text-slate-500 block mb-0.5">Honorario Médico USD</label>
            <input 
              type="number"
              id="inputHonorarioMedicoUSD"
              aria-label="Honorario Médico USD"
              [ngModel]="customHonorario"
              (ngModelChange)="honorarioChange.emit($event)"
              class="w-full bg-slate-950/60 border border-slate-700 rounded-lg py-2 px-3 text-xs text-white focus:outline-none focus:border-indigo-500 font-mono"
              placeholder="0.00"
            />
          </div>
        </div>

        <div class="mt-4 p-3 bg-white/5 rounded-lg border border-white/5 flex items-center justify-between">
          <span class="text-xs font-bold text-slate-400">{{ totalLabel }}:</span>
          <span class="text-base font-mono font-bold text-emerald-400">\${{ precioFinalCalculado | number:'1.2-2' }}</span>
        </div>
      }
    </div>
  `
})
export class StepDoctorSelectComponent {
  @Input() medicos: Medico[] = [];
  @Input() allMedicos?: Medico[];
  @Input() selectedMedicoId: string | null = null;
  @Input() areasClinicas: AreaClinica[] = [];
  @Input() selectedAreaClinicaId: string | null = null;
  @Input() customPrecio: number | null = null;
  @Input() customHonorario: number | null = null;
  @Input() precioFinalCalculado = 0;
  @Input() isDoctorRequired = true;
  @Input() showLocationSelector = true;
  @Input() totalLabel = 'Total Estimado de Consulta';
  @Input() showMonetary = true;

  @Output() medicoSelected = new EventEmitter<string | null>();
  @Output() areaSelected = new EventEmitter<string | null>();
  @Output() precioChange = new EventEmitter<number>();
  @Output() honorarioChange = new EventEmitter<number>();

  readonly icons = {
    Search,
    Filter,
    FilterX,
    X
  };

  public mostrarTodos = signal<boolean>(false);
  public filtroBusqueda = signal<string>('');

  public totalMedicosDisponibles = computed(() => {
    const pool = (this.allMedicos && this.allMedicos.length > 0) ? this.allMedicos : this.medicos;
    return pool.length;
  });

  public tieneFiltroEspecialidadActivo = computed(() => {
    if (!this.allMedicos || this.allMedicos.length === 0) return false;
    return this.allMedicos.length > this.medicos.length;
  });

  public medicosVisibles = computed(() => {
    const pool = (this.allMedicos && this.allMedicos.length > 0) ? this.allMedicos : this.medicos;
    const baseList = (this.mostrarTodos() || this.filtroBusqueda().trim().length > 0) ? pool : this.medicos;

    const term = this.filtroBusqueda().trim().toLowerCase();
    let result = baseList;
    if (term) {
      result = pool.filter(m => {
        const nom = (m.nombre || '').toLowerCase();
        const esp = (m.especialidad || '').toLowerCase();
        return nom.includes(term) || esp.includes(term);
      });
    }

    // Preservar médico seleccionado para evitar reseteo visual del <select>
    const currentId = this.selectedMedicoId;
    if (currentId && !result.some(m => m.id === currentId)) {
      const selectedDoc = pool.find(m => m.id === currentId);
      if (selectedDoc) {
        result = [selectedDoc, ...result];
      }
    }

    return result;
  });

  public toggleMostrarTodos(): void {
    this.mostrarTodos.update(v => !v);
  }

  onMedicoChange(val: string | null) {
    const sanitized = (!val || val === 'null' || val.trim() === '') ? null : val;
    this.medicoSelected.emit(sanitized);
  }
}
