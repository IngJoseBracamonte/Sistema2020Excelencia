import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  DoctorHonorariumSummaryDto,
  Medico,
  MedicoService
} from '../../../core/services/medico.service';
import {
  Activity,
  AlertCircle,
  Calendar,
  ChevronDown,
  FileSpreadsheet,
  Loader2,
  LucideAngularModule,
  Printer,
  Stethoscope
} from 'lucide-angular';
import { openBlobInNewTab, triggerFileDownload } from '../../../core/utils/file-download.util';

@Component({
  selector: 'app-admin-honorariums',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="p-8 max-w-[1600px] space-y-8 animate-fade-in">
      <!-- Header Estilo Estación -->
      <div class="flex flex-wrap items-center justify-between gap-4">
        <div class="flex items-center gap-6">
          <div class="h-14 w-14 bg-blue-500/10 border border-blue-500/20 rounded-2xl flex items-center justify-center text-blue-500 shadow-lg shadow-blue-500/5">
            <lucide-icon [name]="icons.Stethoscope" class="w-7 h-7"></lucide-icon>
          </div>
          <div>
            <h1 class="text-3xl font-black text-white tracking-tight uppercase leading-none">Cálculo de Honorarios</h1>
            <p class="text-[10px] font-black text-slate-500 uppercase tracking-[0.3em] mt-3 opacity-60">Reporte Administrativo Total y por Médico</p>
          </div>
        </div>

        <!-- Filtros de Fecha, Médico y Acciones -->
        <div class="flex flex-wrap items-center bg-surface-card/40 backdrop-blur-xl border border-white/5 rounded-2xl p-1.5 gap-2 shadow-2xl">
          <div class="flex items-center px-4 py-2 gap-4">
            <div class="flex flex-col relative group">
              <span class="text-[7px] font-black text-blue-500 uppercase tracking-widest mb-0.5">Desde</span>
              <input type="date" [ngModel]="startDate()" (ngModelChange)="startDate.set($event); calcular()"
                     aria-label="Fecha de inicio para cálculo de honorarios"
                     class="absolute inset-0 opacity-0 cursor-pointer z-10">
              <div class="bg-transparent border-none p-0 text-[10px] font-black text-white uppercase cursor-pointer flex items-center gap-2">
                {{ startDate() | date:'dd/MM/yyyy' }}
                <lucide-icon [name]="icons.Calendar" class="w-3 h-3 text-blue-500 opacity-40"></lucide-icon>
              </div>
            </div>
            <div class="w-px h-6 bg-white/10"></div>
            <div class="flex flex-col relative group">
              <span class="text-[7px] font-black text-blue-500 uppercase tracking-widest mb-0.5">Hasta</span>
              <input type="date" [ngModel]="endDate()" (ngModelChange)="endDate.set($event); calcular()"
                     aria-label="Fecha de fin para cálculo de honorarios"
                     class="absolute inset-0 opacity-0 cursor-pointer z-10">
              <div class="bg-transparent border-none p-0 text-[10px] font-black text-white uppercase cursor-pointer flex items-center gap-2">
                {{ endDate() | date:'dd/MM/yyyy' }}
                <lucide-icon [name]="icons.Calendar" class="w-3 h-3 text-blue-500 opacity-40"></lucide-icon>
              </div>
            </div>
            <div class="w-px h-6 bg-white/10"></div>
            <div class="flex items-center gap-2">
              <div class="flex flex-col">
                <span class="text-[7px] font-black text-blue-500 uppercase tracking-widest mb-0.5">Hora Desde</span>
                <input type="time" [ngModel]="startTime()" (ngModelChange)="startTime.set($event); calcular()"
                       aria-label="Hora de inicio para cálculo de honorarios"
                       class="bg-transparent border-none p-0 text-[10px] font-black text-white focus:outline-none">
              </div>
              <div class="flex flex-col">
                <span class="text-[7px] font-black text-blue-500 uppercase tracking-widest mb-0.5">Hora Hasta</span>
                <input type="time" [ngModel]="endTime()" (ngModelChange)="endTime.set($event); calcular()"
                       aria-label="Hora de fin para cálculo de honorarios"
                       class="bg-transparent border-none p-0 text-[10px] font-black text-white focus:outline-none">
              </div>
            </div>
            <div class="w-px h-6 bg-white/10"></div>
            <div class="flex flex-col min-w-[190px]">
              <span class="text-[7px] font-black text-blue-500 uppercase tracking-widest mb-0.5">Médico</span>
              <select [ngModel]="selectedMedicoId()" (ngModelChange)="selectedMedicoId.set($event); calcular()"
                      aria-label="Filtrar cálculo de honorarios por médico"
                      class="bg-transparent border-none p-0 text-[10px] font-black text-white uppercase focus:outline-none cursor-pointer">
                <option value="" class="bg-slate-900 text-white">Todos los médicos (Total)</option>
                @for (m of medicos(); track m.id) {
                  <option [value]="m.id" class="bg-slate-900 text-white">{{ m.nombre }}</option>
                }
              </select>
            </div>
          </div>

          <button type="button" (click)="calcular()" [disabled]="isLoading()"
                  aria-label="Calcular Pagos"
                  class="bg-blue-600 hover:bg-blue-500 text-white px-5 py-3 rounded-xl font-black text-[10px] uppercase tracking-widest transition-all hover:scale-105 active:scale-95 shadow-lg shadow-blue-600/20">
            {{ isLoading() ? 'Procesando...' : 'Calcular Pagos' }}
          </button>

          <button type="button" (click)="exportarExcel()" [disabled]="isLoading() || isExportingExcel() || data().length === 0"
                  title="Exportar Cálculo de Honorarios a Excel"
                  aria-label="Exportar Reporte de Honorarios en Excel"
                  class="bg-slate-800 hover:bg-slate-700 border border-white/10 disabled:opacity-40 disabled:hover:scale-100 text-emerald-400 px-4 py-3 rounded-xl font-black text-[10px] uppercase tracking-widest transition-all hover:scale-105 active:scale-95 flex items-center gap-2">
            <lucide-icon [name]="isExportingExcel() ? icons.Loader2 : icons.FileSpreadsheet" [class.animate-spin]="isExportingExcel()" class="w-4 h-4"></lucide-icon>
            <span>Excel</span>
          </button>

          <button type="button" (click)="imprimirReporte()" [disabled]="isLoading() || isGeneratingPdf() || data().length === 0"
                  [title]="selectedMedicoId() ? 'Imprimir Liquidación Individual en PDF' : 'Emitir e Imprimir Reporte Total en PDF'"
                  [attr.aria-label]="selectedMedicoId() ? 'Imprimir Liquidación Individual de Honorarios' : 'Emitir e Imprimir Reporte Total de Honorarios'"
                  class="bg-emerald-600 hover:bg-emerald-500 disabled:opacity-40 disabled:hover:scale-100 text-white px-5 py-3 rounded-xl font-black text-[10px] uppercase tracking-widest transition-all hover:scale-105 active:scale-95 shadow-lg shadow-emerald-600/20 flex items-center gap-2">
            <lucide-icon [name]="isGeneratingPdf() ? icons.Loader2 : icons.Printer" [class.animate-spin]="isGeneratingPdf()" class="w-4 h-4"></lucide-icon>
            <span>{{ isGeneratingPdf() ? 'Generando...' : (selectedMedicoId() ? 'Imprimir Médico' : 'Imprimir Total') }}</span>
          </button>
        </div>
      </div>

      @if (errorMessage()) {
        <div class="p-4 bg-rose-500/10 border border-rose-500/30 rounded-2xl flex items-center gap-3 text-rose-400 text-xs font-bold">
          <lucide-icon [name]="icons.AlertCircle" class="w-5 h-5 shrink-0"></lucide-icon>
          <span>{{ errorMessage() }}</span>
        </div>
      }

      <!-- Dashboard Cards (Resúmenes) -->
      <div class="grid grid-cols-1 md:grid-cols-3 gap-6">
        <div class="bg-surface-card/40 backdrop-blur-xl border border-white/5 rounded-[2rem] p-8 group overflow-hidden relative shadow-2xl">
          <div class="absolute top-0 right-0 w-24 h-24 bg-blue-500/5 rounded-bl-full blur-2xl"></div>
          <div class="relative z-10">
            <p class="text-[9px] font-black text-slate-500 uppercase tracking-widest mb-2">Total Médicos con Actividad</p>
            <div class="text-4xl font-black text-white tracking-tighter">{{ data().length }}</div>
          </div>
        </div>
        <div class="bg-surface-card/40 backdrop-blur-xl border border-white/5 rounded-[2rem] p-8 group overflow-hidden relative shadow-2xl">
          <div class="absolute top-0 right-0 w-24 h-24 bg-emerald-500/5 rounded-bl-full blur-2xl"></div>
          <div class="relative z-10">
            <p class="text-[9px] font-black text-slate-500 uppercase tracking-widest mb-2">Total Honorarios Acumulados</p>
            <div class="text-4xl font-black text-emerald-400 tracking-tighter font-mono">$ {{ totalAcumulado() | number:'1.2-2' }}</div>
          </div>
        </div>
        <div class="bg-surface-card/40 backdrop-blur-xl border border-white/5 rounded-[2rem] p-8 group overflow-hidden relative shadow-2xl">
          <div class="absolute top-0 right-0 w-24 h-24 bg-rose-500/5 rounded-bl-full blur-2xl"></div>
          <div class="relative z-10">
            <p class="text-[9px] font-black text-slate-500 uppercase tracking-widest mb-2">Promedio por Servicio</p>
            <div class="text-4xl font-black text-white tracking-tighter font-mono">$ {{ promedioPorServicio() | number:'1.2-2' }}</div>
          </div>
        </div>
      </div>

      <!-- Tabla de Resultados -->
      <div class="bg-surface-card/40 backdrop-blur-xl border border-white/5 rounded-[2rem] overflow-hidden relative shadow-2xl">
        <div class="overflow-x-auto">
          <table class="w-full text-left border-collapse">
            <thead>
              <tr class="bg-white/5 border-b border-white/5">
                <th class="px-8 py-5 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em]">Médico Profesional</th>
                <th class="px-8 py-5 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-center">Servicios Realizados</th>
                <th class="px-8 py-5 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-right">Monto a Pagar (USD)</th>
                <th class="px-8 py-5 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-right">Acciones</th>
              </tr>
            </thead>
            <tbody class="divide-y divide-white/5">
              @for (row of data(); track row.medicoId) {
                <tr (click)="toggleExpand(row.medicoId)"
                    (keydown.enter)="toggleExpand(row.medicoId)"
                    tabindex="0"
                    role="button"
                    [attr.aria-label]="'Ver detalle de honorarios de ' + row.medicoNombre"
                    class="hover:bg-white/10 transition-all cursor-pointer"
                    [ngClass]="{'bg-white/10': expandedRow() === row.medicoId}">
                  <td class="px-8 py-4">
                    <div class="flex items-center gap-4">
                      <div class="h-10 w-10 bg-slate-800 rounded-xl border border-white/5 flex items-center justify-center text-slate-500 transition-all">
                        <lucide-icon [name]="expandedRow() === row.medicoId ? icons.ChevronDown : icons.Stethoscope" class="w-5 h-5"></lucide-icon>
                      </div>
                      <div>
                        <div class="text-[11px] font-black text-white uppercase tracking-tight transition-colors leading-none mb-1">{{ row.medicoNombre }}</div>
                        <div class="text-[8px] font-mono text-slate-500 tracking-wider">
                          @if (row.especialidad) {
                            <span class="text-blue-400 font-semibold">{{ row.especialidad }}</span>
                          }
                        </div>
                      </div>
                    </div>
                  </td>
                  <td class="px-8 py-4 text-center">
                    <span class="px-3 py-1 bg-white/5 rounded-full text-[10px] font-black text-white tracking-widest border border-white/5">{{ row.cantidadServicios }}</span>
                  </td>
                  <td class="px-8 py-4 text-right">
                    <span class="text-sm font-black text-emerald-400 font-mono tracking-tighter">$ {{ row.totalHonorarios | number:'1.2-2' }}</span>
                  </td>
                  <td class="px-8 py-4 text-right">
                    <button type="button"
                            (click)="imprimirReporteIndividual(row.medicoId, $event)"
                            [disabled]="isGeneratingPdf()"
                            [attr.aria-label]="'Imprimir reporte individual de ' + row.medicoNombre"
                            class="px-3 py-1.5 bg-emerald-500/10 hover:bg-emerald-600 text-emerald-400 hover:text-white border border-emerald-500/20 rounded-xl text-[9px] font-black uppercase tracking-widest transition-all inline-flex items-center gap-1.5">
                      <lucide-icon [name]="icons.Printer" class="w-3.5 h-3.5"></lucide-icon>
                      <span>Individual PDF</span>
                    </button>
                  </td>
                </tr>

                @if (expandedRow() === row.medicoId) {
                  <tr class="bg-white/[0.02] animate-in fade-in slide-in-from-top-2 duration-200">
                    <td colspan="4" class="px-8 py-6 space-y-6">
                      <!-- Resumen por Categoría -->
                      <div class="grid grid-cols-2 md:grid-cols-5 gap-4">
                        @for (cat of row.desglose; track cat.categoria) {
                          <div class="bg-surface-card/40 backdrop-blur-xl border border-glass-border p-4 rounded-2xl flex flex-col items-center justify-center text-center">
                            <span class="text-[8px] font-black text-slate-500 uppercase tracking-widest mb-1">{{ cat.categoria }}</span>
                            <span class="text-lg font-black text-white leading-none">{{ cat.cantidad }}</span>
                            <span class="text-[10px] font-mono text-emerald-400 mt-1 font-bold">$ {{ cat.total | number:'1.2-2' }}</span>
                          </div>
                        }
                      </div>

                      <!-- Detalle de Servicios y Pacientes Atendidos -->
                      @if (row.detalles && row.detalles.length > 0) {
                        <div class="border border-white/10 rounded-2xl overflow-hidden bg-black/20">
                          <table class="w-full text-left border-collapse">
                            <thead>
                              <tr class="bg-white/5 border-b border-white/10 text-[8px] font-black text-slate-400 uppercase tracking-widest">
                                <th class="px-4 py-3">Fecha</th>
                                <th class="px-4 py-3">Paciente</th>
                                <th class="px-4 py-3">Cédula</th>
                                <th class="px-4 py-3">Servicio / Procedimiento</th>
                                <th class="px-4 py-3 text-center">Categoría</th>
                                <th class="px-4 py-3 text-right">Honorario (USD)</th>
                              </tr>
                            </thead>
                            <tbody class="divide-y divide-white/5 text-[11px]">
                              @for (det of row.detalles; track det.detalleId) {
                                <tr class="hover:bg-white/[0.03]">
                                  <td class="px-4 py-2.5 font-mono text-slate-400">{{ det.fecha | date:'dd/MM/yyyy HH:mm' }}</td>
                                  <td class="px-4 py-2.5 font-bold text-white uppercase">{{ det.pacienteNombre }}</td>
                                  <td class="px-4 py-2.5 font-mono text-slate-400">{{ det.pacienteCedula }}</td>
                                  <td class="px-4 py-2.5 text-slate-200">{{ det.descripcion }}</td>
                                  <td class="px-4 py-2.5 text-center">
                                    <span class="px-2 py-0.5 rounded-md bg-blue-500/10 border border-blue-500/20 text-blue-400 text-[9px] font-black uppercase">{{ det.categoria }}</span>
                                  </td>
                                  <td class="px-4 py-2.5 text-right font-mono font-bold text-emerald-400">$ {{ det.montoHonorario | number:'1.2-2' }}</td>
                                </tr>
                              }
                            </tbody>
                          </table>
                        </div>
                      }
                    </td>
                  </tr>
                }
              }

              @if (data().length === 0 && !isLoading()) {
                <tr>
                  <td colspan="4" class="px-8 py-20 text-center">
                    <div class="opacity-20 flex flex-col items-center">
                      <lucide-icon [name]="icons.Activity" class="w-12 h-12 mb-4"></lucide-icon>
                      <p class="text-[10px] font-black uppercase tracking-[0.3em]">No hay actividad en este rango</p>
                    </div>
                  </td>
                </tr>
              }

              @if (isLoading()) {
                <tr>
                  <td colspan="4" class="px-8 py-20 text-center">
                    <div class="animate-pulse space-y-4 max-w-sm mx-auto">
                      <div class="h-4 bg-white/5 rounded w-3/4 mx-auto"></div>
                      <div class="h-4 bg-white/5 rounded w-1/2 mx-auto"></div>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>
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
export class AdminHonorariumsComponent implements OnInit {
  private readonly medicoService = inject(MedicoService);

  readonly icons = {
    Stethoscope,
    Calendar,
    Printer,
    FileSpreadsheet,
    Loader2,
    ChevronDown,
    Activity,
    AlertCircle
  };

  public startDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public endDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public startTime = signal<string>('00:00');
  public endTime = signal<string>('23:59');
  public selectedMedicoId = signal<string>('');
  public medicos = signal<Medico[]>([]);
  public data = signal<DoctorHonorariumSummaryDto[]>([]);
  public isLoading = signal<boolean>(false);
  public isGeneratingPdf = signal<boolean>(false);
  public isExportingExcel = signal<boolean>(false);
  public expandedRow = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);

  public totalAcumulado = computed(() =>
    this.data().reduce((acc, curr) => acc + curr.totalHonorarios, 0)
  );

  public totalServicios = computed(() =>
    this.data().reduce((acc, curr) => acc + curr.cantidadServicios, 0)
  );

  public promedioPorServicio = computed(() => {
    const totalSvc = this.totalServicios();
    return totalSvc > 0 ? this.totalAcumulado() / totalSvc : 0;
  });

  ngOnInit() {
    this.cargarMedicos();
    this.calcular();
  }

  cargarMedicos() {
    this.medicoService.getAll().subscribe({
      next: (res) => {
        this.medicos.set((res || []).filter(m => m.activo !== false));
      },
      error: (err) => {
        console.error('Error al cargar lista de médicos:', err);
      }
    });
  }

  calcular() {
    this.isLoading.set(true);
    this.errorMessage.set(null);
    const medicoFiltro = this.selectedMedicoId() || null;

    this.medicoService.getHonorariumSummary(
      this.startDate(),
      this.endDate(),
      medicoFiltro,
      this.startTime(),
      this.endTime()
    ).subscribe({
      next: (res) => {
        this.data.set(res);
        if (medicoFiltro && res.length === 1) {
          this.expandedRow.set(res[0].medicoId);
        }
        this.isLoading.set(false);
      },
      error: (err) => {
        console.error('Error al calcular honorarios:', err);
        this.errorMessage.set('No se pudo calcular el reporte de honorarios.');
        this.isLoading.set(false);
      }
    });
  }

  imprimirReporte() {
    if (this.isLoading() || this.isGeneratingPdf() || this.data().length === 0) return;
    this.ejecutarDescargaPdf(this.selectedMedicoId() || null);
  }

  imprimirReporteIndividual(medicoId: string, event: Event) {
    event.stopPropagation();
    if (this.isGeneratingPdf()) return;
    this.ejecutarDescargaPdf(medicoId);
  }

  private ejecutarDescargaPdf(medicoId: string | null) {
    this.isGeneratingPdf.set(true);
    this.errorMessage.set(null);
    this.medicoService.descargarReporteHonorariosPdf(
      this.startDate(),
      this.endDate(),
      medicoId,
      this.startTime(),
      this.endTime()
    ).subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGeneratingPdf.set(false);
      },
      error: (err) => {
        console.error('Error al emitir reporte de honorarios en PDF:', err);
        this.errorMessage.set('No se pudo generar el documento PDF de honorarios.');
        this.isGeneratingPdf.set(false);
      }
    });
  }

  exportarExcel() {
    if (this.isLoading() || this.isExportingExcel() || this.data().length === 0) return;
    this.isExportingExcel.set(true);
    this.errorMessage.set(null);
    const medicoFiltro = this.selectedMedicoId() || null;

    this.medicoService.descargarReporteHonorariosExcel(
      this.startDate(),
      this.endDate(),
      medicoFiltro,
      this.startTime(),
      this.endTime()
    ).subscribe({
      next: (blob) => {
        const suffix = medicoFiltro ? 'Individual' : 'Total';
        triggerFileDownload(blob, `Reporte_Honorarios_${suffix}_${this.startDate()}_${this.endDate()}.xlsx`);
        this.isExportingExcel.set(false);
      },
      error: (err) => {
        console.error('Error al exportar honorarios en Excel:', err);
        this.errorMessage.set('No se pudo exportar el archivo Excel de honorarios.');
        this.isExportingExcel.set(false);
      }
    });
  }

  toggleExpand(medicoId: string) {
    if (this.expandedRow() === medicoId) {
      this.expandedRow.set(null);
    } else {
      this.expandedRow.set(medicoId);
    }
  }
}
