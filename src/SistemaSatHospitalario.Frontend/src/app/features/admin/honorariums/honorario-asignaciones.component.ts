import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpParams } from '@angular/common/http';
import {
  AlertCircle,
  ChevronRight,
  LucideAngularModule,
  RefreshCw,
  User,
  Zap
} from 'lucide-angular';
import { environment } from '../../../../environments/environment';
import { Medico } from '../../../core/services/medico.service';

export interface ServicioSinAsignarDto {
  detalleId: string;
  descripcion: string;
  tipoServicio: string;
  honorario: number;
  pacienteNombre: string;
  fechaCarga: string;
  medicoAsignadoId?: string | null;
  medicoAsignadoNombre?: string | null;
  esAutoAsignado: boolean;
}

@Component({
  selector: 'app-honorario-asignaciones',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="p-6 space-y-6">
      <!-- Header -->
      <div class="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 class="text-2xl font-black text-white tracking-tight uppercase">Panel de Asignaciones</h1>
          <p class="text-xs text-muted font-bold uppercase tracking-widest">Asignación de médicos a servicios facturados y citas atendidas</p>
        </div>

        <div class="flex flex-wrap items-center gap-3 bg-surface-card/40 backdrop-blur-xl p-2 rounded-2xl border border-glass-border">
          <div class="flex flex-col px-3 border-r border-glass-border">
            <span class="text-[8px] font-black text-muted uppercase tracking-[0.2em]">Desde</span>
            <input type="date"
                   [ngModel]="fechaDesde()"
                   (ngModelChange)="fechaDesde.set($event); cargarPendientes()"
                   aria-label="Fecha desde para panel de asignaciones"
                   class="bg-transparent text-xs font-black text-white focus:outline-none">
          </div>
          <div class="flex flex-col px-3 border-r border-glass-border">
            <span class="text-[8px] font-black text-muted uppercase tracking-[0.2em]">Hasta</span>
            <input type="date"
                   [ngModel]="fechaHasta()"
                   (ngModelChange)="fechaHasta.set($event); cargarPendientes()"
                   aria-label="Fecha hasta para panel de asignaciones"
                   class="bg-transparent text-xs font-black text-white focus:outline-none">
          </div>
          <div class="flex flex-col px-4 border-r border-glass-border">
            <span class="text-[8px] font-black text-muted uppercase tracking-[0.2em]">Estado</span>
            <select [ngModel]="estadoFiltro()" (ngModelChange)="estadoFiltro.set($event); cargarPendientes()"
                    aria-label="Filtrar servicios por estado de asignación"
                    class="bg-transparent text-xs font-black text-white focus:outline-none uppercase">
              <option value="TODOS" class="bg-slate-900 text-white">Todos</option>
              <option value="PENDIENTE" class="bg-slate-900 text-white">Pendientes</option>
              <option value="ASIGNADO" class="bg-slate-900 text-white">Asignados</option>
            </select>
          </div>
          <button type="button"
                  (click)="cargarPendientes()"
                  aria-label="Actualizar lista de asignaciones"
                  class="p-2 bg-primary/10 text-primary hover:bg-primary hover:text-white rounded-xl transition-all">
            <lucide-icon [name]="icons.RefreshCw" [class.animate-spin]="isLoading()" class="w-4 h-4"></lucide-icon>
          </button>
        </div>
      </div>

      @if (errorMessage()) {
        <div class="p-4 bg-rose-500/10 border border-rose-500/30 rounded-2xl flex items-center gap-3 text-rose-400 text-xs font-bold">
          <lucide-icon [name]="icons.AlertCircle" class="w-5 h-5 shrink-0"></lucide-icon>
          <span>{{ errorMessage() }}</span>
        </div>
      }

      <!-- Main Table -->
      <div class="bg-surface-card/40 backdrop-blur-xl border border-glass-border rounded-2xl shadow-2xl p-6">
        <div class="overflow-x-auto">
          <table class="w-full text-left border-separate border-spacing-y-2">
            <thead>
              <tr class="text-[10px] font-black text-muted uppercase tracking-[0.2em]">
                <th class="px-4 py-3">Paciente</th>
                <th class="px-4 py-3">Servicio / Categoría</th>
                <th class="px-4 py-3">Honorario</th>
                <th class="px-4 py-3">Médico Asignado</th>
                <th class="px-4 py-3">Estado</th>
                <th class="px-4 py-3 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody>
              @for (item of items(); track item.detalleId) {
                <tr class="group bg-white/[0.02] hover:bg-white/[0.05] transition-all border border-white/5 rounded-xl">
                  <td class="px-4 py-4">
                    <div class="flex items-center space-x-3">
                      <div class="w-8 h-8 rounded-full bg-surface-card flex items-center justify-center text-[10px] font-black text-primary border border-glass-border">
                        {{ getInitials(item.pacienteNombre) }}
                      </div>
                      <div class="flex flex-col">
                        <span class="text-sm font-black text-white uppercase truncate max-w-[200px]">{{ item.pacienteNombre }}</span>
                        <span class="text-[9px] font-medium text-slate-500">{{ item.fechaCarga | date:'dd/MM/yyyy HH:mm' }}</span>
                      </div>
                    </div>
                  </td>
                  <td class="px-4 py-4">
                    <div class="flex flex-col">
                      <span class="text-xs font-bold text-white uppercase">{{ item.descripcion }}</span>
                      <span class="text-[9px] font-black text-muted uppercase tracking-widest">{{ item.tipoServicio }}</span>
                    </div>
                  </td>
                  <td class="px-4 py-4 font-mono text-xs font-black text-emerald-400">
                    $ {{ item.honorario | number:'1.2-2' }}
                  </td>
                  <td class="px-4 py-4">
                    @if (item.medicoAsignadoId) {
                      <div class="flex items-center space-x-2">
                        <div class="w-6 h-6 rounded-md bg-blue-500/10 flex items-center justify-center">
                          <lucide-icon [name]="icons.User" class="w-3 h-3 text-blue-500"></lucide-icon>
                        </div>
                        <span class="text-xs font-bold text-white uppercase">{{ item.medicoAsignadoNombre }}</span>
                      </div>
                    } @else {
                      <span class="text-[10px] font-black text-slate-600 uppercase">Sin Médico</span>
                    }
                  </td>
                  <td class="px-4 py-4">
                    @if (!item.medicoAsignadoId) {
                      <span class="px-3 py-1 bg-rose-500/5 border border-rose-500/10 text-rose-500/80 rounded-lg text-[8px] font-black uppercase">
                        PENDIENTE
                      </span>
                    } @else if (!item.esAutoAsignado) {
                      <span class="px-3 py-1 bg-emerald-500/5 border border-emerald-500/10 text-emerald-500/80 rounded-lg text-[8px] font-black uppercase">
                        ASIGNADO
                      </span>
                    } @else {
                      <span class="px-3 py-1 bg-indigo-500/5 border border-indigo-500/10 text-indigo-400 rounded-lg text-[8px] font-black uppercase flex items-center w-fit">
                        <lucide-icon [name]="icons.Zap" class="w-2 h-2 mr-1 fill-indigo-500"></lucide-icon>
                        AUTO
                      </span>
                    }
                  </td>
                  <td class="px-4 py-4 text-right">
                    <button type="button"
                            (click)="openAsignar(item)"
                            [attr.aria-label]="'Asignar médico a ' + item.descripcion"
                            class="px-4 py-2 bg-primary text-white rounded-xl text-[10px] font-black uppercase tracking-widest hover:scale-105 active:scale-95 transition-all shadow-lg shadow-primary/20">
                      {{ item.medicoAsignadoId ? 'Reasignar' : 'Asignar' }}
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="6" class="px-4 py-12 text-center text-xs font-bold text-slate-500 uppercase tracking-widest">
                    {{ isLoading() ? 'Cargando servicios...' : 'No se encontraron servicios para los filtros seleccionados' }}
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Modal de Asignación -->
      @if (showModal()) {
        <div class="fixed inset-0 z-[100] flex items-center justify-center p-4">
          <div class="absolute inset-0 bg-black/60 backdrop-blur-sm"
               (click)="showModal.set(false)"
               (keydown.enter)="showModal.set(false)"
               tabindex="0"
               role="button"
               aria-label="Cerrar modal de asignación"></div>

          <div class="relative w-full max-w-lg bg-surface-card/90 backdrop-blur-xl border border-glass-border rounded-2xl shadow-2xl overflow-hidden animate-in fade-in zoom-in duration-200">
            <div class="p-6 border-b border-glass-border">
              <h3 class="text-lg font-black text-white uppercase">Asignar Médico</h3>
              <p class="text-[10px] font-bold text-muted uppercase tracking-widest">
                {{ selectedItem()?.descripcion }} - $ {{ selectedItem()?.honorario | number:'1.2-2' }}
              </p>
            </div>

            @if (modalError()) {
              <div class="mx-6 mt-4 p-3 bg-rose-500/10 border border-rose-500/30 rounded-xl flex items-center gap-2 text-rose-400 text-xs font-bold">
                <lucide-icon [name]="icons.AlertCircle" class="w-4 h-4 shrink-0"></lucide-icon>
                <span>{{ modalError() }}</span>
              </div>
            }

            <div class="p-6 max-h-[400px] overflow-y-auto custom-scrollbar space-y-2">
              @for (m of medicos(); track m.id) {
                <div (click)="confirmarAsignacion(m)"
                     (keydown.enter)="confirmarAsignacion(m)"
                     tabindex="0"
                     role="button"
                     [attr.aria-label]="'Seleccionar médico ' + m.nombre"
                     class="flex items-center justify-between p-3 bg-white/[0.02] hover:bg-primary/10 border border-white/5 rounded-xl cursor-pointer group transition-all">
                  <div class="flex items-center space-x-3">
                    <div class="w-10 h-10 rounded-full bg-surface-card flex items-center justify-center border border-glass-border">
                      <lucide-icon [name]="icons.User" class="w-5 h-5 text-muted group-hover:text-primary"></lucide-icon>
                    </div>
                    <div>
                      <p class="text-sm font-black text-white uppercase tracking-tight">{{ m.nombre }}</p>
                      <p class="text-[9px] font-bold text-muted uppercase">{{ m.especialidad || 'Sin Especialidad' }}</p>
                    </div>
                  </div>
                  <lucide-icon [name]="icons.ChevronRight" class="w-4 h-4 text-muted group-hover:text-primary opacity-0 group-hover:opacity-100 transition-all"></lucide-icon>
                </div>
              }
            </div>

            <div class="p-4 bg-surface/30 flex justify-end">
              <button type="button" (click)="showModal.set(false)" class="px-6 py-2 text-[10px] font-black text-muted uppercase tracking-widest">Cancelar</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
  styles: [`
    input[type="date"]::-webkit-calendar-picker-indicator {
      filter: invert(1);
      opacity: 0.5;
      cursor: pointer;
    }
  `]
})
export class HonorarioAsignacionesComponent implements OnInit {
  private readonly http = inject(HttpClient);

  readonly icons = {
    RefreshCw,
    User,
    Zap,
    ChevronRight,
    AlertCircle
  };

  items = signal<ServicioSinAsignarDto[]>([]);
  medicos = signal<Medico[]>([]);
  estadoFiltro = signal<string>('PENDIENTE');
  fechaDesde = signal<string>('');
  fechaHasta = signal<string>('');
  isLoading = signal<boolean>(false);
  isSaving = signal<boolean>(false);
  errorMessage = signal<string | null>(null);
  modalError = signal<string | null>(null);

  showModal = signal(false);
  selectedItem = signal<ServicioSinAsignarDto | null>(null);

  ngOnInit() {
    this.cargarPendientes();
    this.cargarMedicos();
  }

  cargarPendientes() {
    this.isLoading.set(true);
    this.errorMessage.set(null);
    let params = new HttpParams().set('estado', this.estadoFiltro());
    if (this.fechaDesde()) {
      params = params.set('desde', this.fechaDesde());
    }
    if (this.fechaHasta()) {
      params = params.set('hasta', this.fechaHasta());
    }

    this.http.get<ServicioSinAsignarDto[]>(`${environment.apiUrl}/api/AsignacionHonorarios/pendientes`, { params }).subscribe({
      next: (data) => {
        this.items.set(data || []);
        this.isLoading.set(false);
      },
      error: (err) => {
        console.error('Error al cargar asignaciones de honorarios:', err);
        this.errorMessage.set('No se pudo cargar el listado de servicios por asignar.');
        this.isLoading.set(false);
      }
    });
  }

  cargarMedicos() {
    this.http.get<Medico[]>(`${environment.apiUrl}/api/Medicos`).subscribe({
      next: (data) => {
        this.medicos.set((data || []).filter(m => m.activo !== false));
      },
      error: (err) => {
        console.error('Error al cargar médicos:', err);
      }
    });
  }

  getInitials(name: string): string {
    return (name || 'PA')
      .split(' ')
      .filter(Boolean)
      .map(n => n[0])
      .join('')
      .substring(0, 2)
      .toUpperCase();
  }

  openAsignar(item: ServicioSinAsignarDto) {
    this.selectedItem.set(item);
    this.modalError.set(null);
    this.showModal.set(true);
  }

  confirmarAsignacion(medico: Medico) {
    const item = this.selectedItem();
    if (!item || !medico.id || this.isSaving()) return;

    this.isSaving.set(true);
    this.modalError.set(null);

    this.http.post(`${environment.apiUrl}/api/AsignacionHonorarios/asignar`, {
      detalleServicioId: item.detalleId,
      medicoId: medico.id
    }).subscribe({
      next: () => {
        this.isSaving.set(false);
        this.showModal.set(false);
        this.cargarPendientes();
      },
      error: (err) => {
        console.error('Error al asignar médico:', err);
        this.modalError.set('Error al asignar el médico seleccionado al servicio.');
        this.isSaving.set(false);
      }
    });
  }
}
