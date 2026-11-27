import { Component, inject, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { MultiSedeService, Sede, AreaClinica } from '../../../core/services/multi-sede.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { environment } from '../../../../environments/environment';

interface SedeConAreas extends Sede {
  todasLasAreas?: AreaClinica[];
}

@Component({
  selector: 'app-sede-management',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="p-6 space-y-6 animate-fade-in text-main">

      <!-- Encabezado -->
      <div class="flex flex-col md:flex-row md:items-center md:justify-between space-y-4 md:space-y-0">
        <div class="flex items-center space-x-3">
          <div class="w-12 h-12 bg-primary/10 border border-primary/20 rounded-2xl flex items-center justify-center shadow-lg shadow-primary/5">
            <svg class="w-6 h-6 text-primary" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2"
                d="M19 21V5a2 2 0 00-2-2H7a2 2 0 00-2 2v16m14 0h2m-2 0h-5m-9 0H3m2 0h5M9 7h1m-1 4h1m4-4h1m-1 4h1m-5 10v-5a1 1 0 011-1h2a1 1 0 011 1v5m-4 0h4" />
            </svg>
          </div>
          <div>
            <h1 class="text-2xl font-black tracking-tight uppercase">Gestión de Sedes y Áreas Clínicas</h1>
            <p class="text-xs text-muted font-bold uppercase tracking-wider">Configuración del mapeo de sucursales físicas y departamentos del hospital</p>
          </div>
        </div>
        <div class="flex items-center gap-3">
          <!-- Toggle: Mostrar inactivas -->
          <label for="chkMostrarInactivas" class="flex items-center gap-2 cursor-pointer bg-surface-card border border-glass-border px-4 py-2.5 rounded-xl hover:border-white/10 transition-all select-none">
            <input type="checkbox"
              id="chkMostrarInactivas"
              aria-label="Ver sedes y áreas desactivadas"
              [(ngModel)]="mostrarInactivas"
              class="w-4 h-4 rounded border-glass-border bg-surface text-primary focus:ring-primary cursor-pointer" />
            <span class="text-[10px] font-black uppercase tracking-wider"
              [class.text-primary]="mostrarInactivas"
              [class.text-muted]="!mostrarInactivas">
              Ver Desactivadas
            </span>
          </label>
          <button
            (click)="openCreateSedeModal()"
            class="h-11 px-6 rounded-xl bg-primary hover:bg-primary/90 font-black text-white transition-all shadow-lg shadow-primary/25 active:scale-[0.98] text-xs uppercase tracking-widest flex items-center justify-center gap-2"
          >
            <svg class="w-4 h-4" fill="none" stroke="currentColor" viewBox="0 0 24 24">
              <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M12 4v16m8-8H4" />
            </svg>
            Nueva Sede
          </button>
        </div>
      </div>

      @if (alertBanner) {
        <div role="alert"
          class="flex items-center justify-between gap-3 p-4 rounded-2xl border text-xs font-bold"
          [ngClass]="alertBanner.tipo === 'error'
            ? 'bg-rose-500/15 border-rose-500/40 text-rose-300'
            : 'bg-emerald-500/15 border-emerald-500/40 text-emerald-300'">
          <span>{{ alertBanner.texto }}</span>
          <button type="button" (click)="alertBanner = null" class="px-2 py-0.5 rounded bg-white/10 hover:bg-white/20 text-[10px] uppercase">Cerrar</button>
        </div>
      }

      <!-- Lista de Sedes -->
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-6">
        <div
          *ngFor="let sede of sedesVisibles"
          [ngClass]="sede.activo === false ? 'opacity-65 border-dashed border-white/15' : 'border-glass-border hover:border-white/10'"
          class="glass-card border rounded-2xl p-6 flex flex-col justify-between gap-4 shadow-md transition-all"
        >
          <div>
            <div class="flex items-center justify-between gap-2 flex-wrap">
              <div class="flex items-center gap-2 flex-wrap">
                <span class="text-[10px] font-black tracking-widest uppercase bg-surface-card border border-glass-border text-muted px-2 py-1 rounded-lg">
                  {{ sede.codigo }}
                </span>
                <span
                  *ngIf="sede.esPrincipal"
                  class="text-[10px] font-black uppercase bg-primary/10 text-primary border border-primary/20 px-2 py-0.5 rounded-full"
                >
                  Principal
                </span>
                @if (sede.tipoIngresoNombre) {
                  <span class="text-[10px] font-black uppercase bg-cyan-500/15 text-cyan-300 border border-cyan-500/30 px-2 py-0.5 rounded-full">
                    Área Clínica: {{ sede.tipoIngresoNombre }}
                  </span>
                }
                @if (sede.activo === false) {
                  <span class="text-[10px] font-black uppercase bg-rose-500/15 text-rose-300 border border-rose-500/30 px-2 py-0.5 rounded-full">
                    Desactivada
                  </span>
                }
              </div>
              <div class="flex items-center gap-3">
                <button (click)="editSede(sede)"
                  class="text-[10px] font-black uppercase tracking-wider text-muted hover:text-main transition-colors">
                  Editar
                </button>
                @if (sede.activo !== false) {
                  @if (!sede.esPrincipal) {
                    @if (confirmarDesactivarSedeId === sede.id) {
                      <button type="button" (click)="confirmarDesactivarSede(sede.id)"
                        class="px-2 py-0.5 rounded bg-rose-600 text-white text-[10px] font-black uppercase">Confirmar</button>
                      <button type="button" (click)="cancelarDesactivarSede()"
                        class="px-2 py-0.5 rounded bg-white/10 text-slate-300 text-[10px] font-black uppercase">Cancelar</button>
                    } @else {
                      <button (click)="solicitarDesactivarSede(sede.id)"
                        class="text-[10px] font-black uppercase tracking-wider text-rose-400/70 hover:text-rose-400 transition-colors">
                        Desactivar
                      </button>
                    }
                  }
                } @else {
                  <button type="button" (click)="activarSede(sede.id)"
                    class="text-[10px] font-black uppercase tracking-wider text-emerald-400 hover:text-emerald-300 transition-colors">
                    Reactivar Sede
                  </button>
                }
              </div>
            </div>

            <h3 class="text-lg font-black text-main mt-3 uppercase tracking-tight">{{ sede.nombre }}</h3>

            <!-- Áreas Clínicas por Sede -->
            <div class="mt-4 border-t border-glass-border pt-4">
              <div class="flex justify-between items-center mb-3">
                <h4 class="text-[10px] font-black uppercase tracking-widest text-muted">
                  {{ sede.codigo === 'CIRUGIA' || sede.nombre.toLowerCase().includes('cirug') ? 'Quirófanos' : 'Áreas Clínicas' }}
                </h4>
                <button (click)="openCreateAreaModal(sede.id)"
                  class="text-[10px] font-black uppercase tracking-wider text-primary hover:text-primary/70 transition-colors">
                  {{ sede.codigo === 'CIRUGIA' || sede.nombre.toLowerCase().includes('cirug') ? '+ Anexar Quirófano' : '+ Agregar Área' }}
                </button>
              </div>

              <ng-container *ngIf="getAreasParaSede(sede.id) as areas">
                <!-- Áreas ACTIVAS -->
                <ul class="space-y-1" *ngIf="getAreasActivas(areas).length > 0">
                  <li
                    *ngFor="let area of getAreasActivas(areas)"
                    class="text-xs flex items-center justify-between py-1.5 px-3 rounded-lg bg-surface-card border border-glass-border hover:border-white/10 transition-all"
                  >
                    <span class="text-main/80 font-bold">[{{ area.codigo }}] {{ area.nombre }}</span>
                    @if (confirmarDesactivarAreaId === area.id) {
                      <div class="flex items-center gap-1.5">
                        <button type="button" (click)="confirmarDeleteArea(area.id)"
                          class="px-2 py-0.5 rounded bg-rose-600 text-white text-[9px] font-black uppercase">Confirmar</button>
                        <button type="button" (click)="cancelarDeleteArea()"
                          class="px-2 py-0.5 rounded bg-white/10 text-slate-300 text-[9px] font-black uppercase">No</button>
                      </div>
                    } @else {
                      <button type="button" (click)="deleteArea(area.id)"
                        class="text-[10px] font-black uppercase tracking-wider text-rose-400/60 hover:text-rose-400 transition-colors">
                        Desactivar
                      </button>
                    }
                  </li>
                </ul>

                <!-- Áreas INACTIVAS (solo si toggle activo) -->
                <ng-container *ngIf="mostrarInactivas && getAreasInactivas(areas).length > 0">
                  <div class="mt-2 pt-2 border-t border-dashed border-glass-border/50">
                    <p class="text-[9px] font-black uppercase tracking-widest text-muted/50 mb-1.5">Desactivadas</p>
                    <ul class="space-y-1">
                      <li
                        *ngFor="let area of getAreasInactivas(areas)"
                        class="text-xs flex items-center justify-between py-1.5 px-3 rounded-lg bg-surface border border-dashed border-glass-border/30 opacity-60 hover:opacity-90 transition-all"
                      >
                        <span class="text-muted font-bold line-through">[{{ area.codigo }}] {{ area.nombre }}</span>
                        <button (click)="activarArea(area.id)"
                          class="text-[10px] font-black uppercase tracking-wider text-emerald-400/70 hover:text-emerald-400 transition-colors no-underline">
                          Activar
                        </button>
                      </li>
                    </ul>
                  </div>
                </ng-container>

                <p *ngIf="getAreasActivas(areas).length === 0 && (!mostrarInactivas || getAreasInactivas(areas).length === 0)"
                  class="text-[11px] text-muted font-bold italic">
                  {{ sede.codigo === 'CIRUGIA' || sede.nombre.toLowerCase().includes('cirug') ? 'Sin quirófanos configurados.' : 'Sin áreas configuradas.' }}
                </p>
              </ng-container>
            </div>
          </div>
        </div>
      </div>

      <!-- Modal Crear/Editar Sede -->
      <div *ngIf="showSedeModal" class="fixed inset-0 z-[1000] flex items-center justify-center bg-black/70 backdrop-blur-sm p-4">
        <div class="w-full max-w-md rounded-2xl border border-primary/20 bg-surface-card shadow-2xl shadow-black/50 space-y-4 p-6 animate-scale-in">
          <div class="flex items-center gap-3 pb-2 border-b border-glass-border">
            <div class="w-9 h-9 bg-primary/10 border border-primary/20 rounded-xl flex items-center justify-center">
              <svg class="w-5 h-5 text-primary" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2"
                  d="M19 21V5a2 2 0 00-2-2H7a2 2 0 00-2 2v16m14 0h2m-2 0h-5m-9 0H3m2 0h5M9 7h1m-1 4h1m4-4h1m-1 4h1m-5 10v-5a1 1 0 011-1h2a1 1 0 011 1v5m-4 0h4" />
              </svg>
            </div>
            <h3 class="text-sm font-black text-main uppercase tracking-widest">{{ isEditing ? 'Editar Sede' : 'Nueva Sede' }}</h3>
          </div>
          <div class="space-y-3">
            @if (sedeModalError) {
              <div role="alert" class="p-3 rounded-xl bg-rose-500/15 border border-rose-500/40 text-rose-300 text-xs font-bold">
                {{ sedeModalError }}
              </div>
            }
            <div>
              <label for="sedeCodigo" class="text-[10px] text-muted font-black uppercase tracking-wider">Código</label>
              <input id="sedeCodigo" aria-label="Código de la sede" [(ngModel)]="sedeForm.codigo"
                class="w-full mt-1 bg-surface border border-glass-border rounded-xl px-3 py-2 text-sm text-main focus:outline-none focus:border-primary/50 transition-all" />
            </div>
            <div>
              <label for="sedeNombre" class="text-[10px] text-muted font-black uppercase tracking-wider">Nombre</label>
              <input id="sedeNombre" aria-label="Nombre de la sede" [(ngModel)]="sedeForm.nombre"
                class="w-full mt-1 bg-surface border border-glass-border rounded-xl px-3 py-2 text-sm text-main focus:outline-none focus:border-primary/50 transition-all" />
            </div>
            <div class="flex items-center gap-3 pt-2 bg-surface-card/50 border border-glass-border rounded-xl px-3 py-2.5">
              <input type="checkbox" id="esPrincipal" [(ngModel)]="sedeForm.esPrincipal" (ngModelChange)="onEsPrincipalChange($event)"
                class="rounded border-glass-border bg-surface text-primary focus:ring-primary w-4 h-4 cursor-pointer" />
              <label for="esPrincipal" class="text-xs text-main font-bold cursor-pointer">¿Establecer como Sede Principal?</label>
            </div>
            <div>
              <label for="sedeTipoIngreso" class="text-[10px] text-muted font-black uppercase tracking-wider">
                Tipo de Área Clínica (Combobox Hospitalización / Emergencia / UCI)
              </label>
              <select
                id="sedeTipoIngreso"
                aria-label="Tipo de área clínica de la sede"
                [(ngModel)]="sedeForm.tipoIngresoId"
                [disabled]="sedeForm.esPrincipal"
                class="w-full mt-1 bg-surface border border-glass-border rounded-xl px-3 py-2 text-sm text-main focus:outline-none focus:border-primary/50 transition-all disabled:opacity-50">
                <option [ngValue]="null">Solo Depósito / No Asistencial (ej. Quirófano o Almacén)</option>
                @for (tipo of tiposIngresoClinicos(); track tipo.id) {
                  <option [ngValue]="tipo.id">{{ tipo.nombre }}</option>
                }
              </select>
            </div>
          </div>
          <div class="flex justify-end gap-3 pt-2">
            <button (click)="closeSedeModal()"
              class="px-4 py-2 rounded-xl bg-surface border border-glass-border hover:bg-white/5 text-xs text-main font-black uppercase tracking-widest transition-all">
              Cancelar
            </button>
            <button (click)="saveSede()"
              class="px-4 py-2 rounded-xl bg-primary hover:bg-primary/90 text-xs text-white font-black uppercase tracking-widest transition-all shadow-lg shadow-primary/25 active:scale-[0.98]">
              Guardar
            </button>
          </div>
        </div>
      </div>

      <!-- Modal Crear Área Clínica -->
      <div *ngIf="showAreaModal" class="fixed inset-0 z-[1000] flex items-center justify-center bg-black/70 backdrop-blur-sm p-4">
        <div class="w-full max-w-md rounded-2xl border border-primary/20 bg-surface-card shadow-2xl shadow-black/50 space-y-4 p-6 animate-scale-in">
          <div class="flex items-center gap-3 pb-2 border-b border-glass-border">
            <div class="w-9 h-9 bg-primary/10 border border-primary/20 rounded-xl flex items-center justify-center">
              <svg class="w-5 h-5 text-primary" fill="none" stroke="currentColor" viewBox="0 0 24 24">
                <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M12 4v16m8-8H4" />
              </svg>
            </div>
            <h3 class="text-sm font-black text-main uppercase tracking-widest">Agregar Área Clínica</h3>
          </div>
          <div class="space-y-3">
            @if (areaModalError) {
              <div role="alert" class="p-3 rounded-xl bg-rose-500/15 border border-rose-500/40 text-rose-300 text-xs font-bold">
                {{ areaModalError }}
              </div>
            }
            <div>
              <label for="areaCodigo" class="text-[10px] text-muted font-black uppercase tracking-wider">Código</label>
              <input id="areaCodigo" aria-label="Código del área clínica" [(ngModel)]="areaForm.codigo"
                class="w-full mt-1 bg-surface border border-glass-border rounded-xl px-3 py-2 text-sm text-main focus:outline-none focus:border-primary/50 transition-all" />
            </div>
            <div>
              <label for="areaNombre" class="text-[10px] text-muted font-black uppercase tracking-wider">Nombre del Área</label>
              <input id="areaNombre" aria-label="Nombre del área clínica" [(ngModel)]="areaForm.nombre"
                class="w-full mt-1 bg-surface border border-glass-border rounded-xl px-3 py-2 text-sm text-main focus:outline-none focus:border-primary/50 transition-all" />
            </div>
          </div>
          <div class="flex justify-end gap-3 pt-2">
            <button (click)="closeAreaModal()"
              class="px-4 py-2 rounded-xl bg-surface border border-glass-border hover:bg-white/5 text-xs text-main font-black uppercase tracking-widest transition-all">
              Cancelar
            </button>
            <button (click)="saveAreaClinica()"
              class="px-4 py-2 rounded-xl bg-primary hover:bg-primary/90 text-xs text-white font-black uppercase tracking-widest transition-all shadow-lg shadow-primary/25 active:scale-[0.98]">
              Agregar
            </button>
          </div>
        </div>
      </div>
    </div>
  `
})
export class SedeManagementComponent implements OnInit {
  private readonly multiSedeService = inject(MultiSedeService);
  private readonly catalogLookup = inject(CatalogLookupService);
  private readonly http = inject(HttpClient);

  public sedes: Sede[] = [];
  // Mapa sedeId -> todas las áreas (activas + inactivas)
  public areasMap: Map<string, AreaClinica[]> = new Map();

  public mostrarInactivas = false;

  // Alertas y confirmaciones inline (Sin window.alert / window.confirm)
  public alertBanner: { tipo: 'error' | 'success'; texto: string } | null = null;
  public sedeModalError: string | null = null;
  public areaModalError: string | null = null;
  public confirmarDesactivarSedeId: string | null = null;
  public confirmarDesactivarAreaId: string | null = null;

  // Form states
  public showSedeModal = false;
  public showAreaModal = false;
  public isEditing = false;

  public sedeForm: { id: string; codigo: string; nombre: string; esPrincipal: boolean; tipoIngresoId: number | null } = {
    id: '',
    codigo: '',
    nombre: '',
    esPrincipal: false,
    tipoIngresoId: null
  };
  public areaForm = { sedeId: '', codigo: '', nombre: '' };

  tiposIngresoClinicos() {
    return this.catalogLookup.tiposIngreso().filter(
      (t) => t.codigo !== 'PARTICULAR' && t.codigo !== 'SEGURO'
    );
  }

  get sedesVisibles(): Sede[] {
    return this.mostrarInactivas ? this.sedes : this.sedes.filter((s) => s.activo !== false);
  }

  ngOnInit() {
    this.catalogLookup.loadTiposIngreso().subscribe({ error: () => {} });
    this.loadData();
  }

  loadData() {
    this.multiSedeService.getSedes(true).subscribe({
      next: (res) => {
        this.sedes = res || [];
        this.loadAllAreas();
      },
      error: () => this.showBanner('error', 'Error al cargar las sedes hospitalarias.')
    });
  }

  loadAllAreas() {
    // Carga todas las áreas (activas + inactivas) para todas las sedes
    this.http.get<AreaClinica[]>(`${environment.apiUrl}/api/AreaClinica`, {
      params: { includeInactive: 'true' }
    }).subscribe({
      next: (areas) => {
        this.areasMap.clear();
        for (const area of areas) {
          const sedeId = area.sedeId ?? '';
          if (!this.areasMap.has(sedeId)) this.areasMap.set(sedeId, []);
          this.areasMap.get(sedeId)!.push(area);
        }
      },
      error: (err) => console.error('[AREAS] Error cargando áreas:', err)
    });
  }

  getAreasParaSede(sedeId: string): AreaClinica[] {
    return this.areasMap.get(sedeId) ?? [];
  }

  getAreasActivas(areas: AreaClinica[]): AreaClinica[] {
    return areas.filter(a => a.activo !== false);
  }

  getAreasInactivas(areas: AreaClinica[]): AreaClinica[] {
    return areas.filter(a => a.activo === false);
  }

  onToggleInactivas(value: boolean) {
    this.mostrarInactivas = value;
  }

  // --- SEDE METHODS ---
  onEsPrincipalChange(esPrincipal: boolean) {
    if (esPrincipal) {
      this.sedeForm.tipoIngresoId = null;
    }
  }

  openCreateSedeModal() {
    this.isEditing = false;
    this.sedeModalError = null;
    const defaultTipo = this.tiposIngresoClinicos()[0]?.id ?? null;
    this.sedeForm = { id: '', codigo: '', nombre: '', esPrincipal: false, tipoIngresoId: defaultTipo };
    this.showSedeModal = true;
  }

  editSede(sede: Sede) {
    this.isEditing = true;
    this.sedeModalError = null;
    this.sedeForm = {
      id: sede.id,
      codigo: sede.codigo,
      nombre: sede.nombre,
      esPrincipal: sede.esPrincipal,
      tipoIngresoId: sede.tipoIngresoId ?? null
    };
    this.showSedeModal = true;
  }

  closeSedeModal() {
    this.sedeModalError = null;
    this.showSedeModal = false;
  }

  saveSede() {
    this.sedeModalError = null;
    if (!this.sedeForm.codigo.trim() || !this.sedeForm.nombre.trim()) {
      this.sedeModalError = 'El código y el nombre de la sede son obligatorios.';
      return;
    }
    const payload = {
      ...this.sedeForm,
      codigo: this.sedeForm.codigo.trim(),
      nombre: this.sedeForm.nombre.trim(),
      tipoIngresoId: this.sedeForm.esPrincipal ? null : (this.sedeForm.tipoIngresoId ?? null)
    };
    const action = this.isEditing
      ? this.multiSedeService.updateSede(this.sedeForm.id, payload)
      : this.multiSedeService.createSede(payload);

    action.subscribe({
      next: () => {
        this.loadData();
        this.closeSedeModal();
        this.showBanner('success', this.isEditing ? 'Sede actualizada correctamente.' : 'Sede creada correctamente.');
      },
      error: (err) => {
        this.sedeModalError = err.error?.message || err.error?.Error || 'Error al procesar la sede.';
      }
    });
  }

  solicitarDesactivarSede(id: string) {
    this.confirmarDesactivarSedeId = id;
    this.alertBanner = null;
  }

  cancelarDesactivarSede() {
    this.confirmarDesactivarSedeId = null;
  }

  confirmarDesactivarSede(id: string) {
    this.confirmarDesactivarSedeId = null;
    this.multiSedeService.deleteSede(id).subscribe({
      next: () => {
        this.loadData();
        this.showBanner('success', 'Sede desactivada correctamente.');
      },
      error: (err) => {
        this.showBanner('error', err.error?.message || 'No se pudo desactivar la sede.');
      }
    });
  }

  activarSede(id: string) {
    this.multiSedeService.activarSede(id).subscribe({
      next: () => {
        this.loadData();
        this.showBanner('success', 'Sede reactivada correctamente.');
      },
      error: (err) => {
        this.showBanner('error', err.error?.message || 'Error al reactivar la sede.');
      }
    });
  }

  // --- AREA METHODS ---
  openCreateAreaModal(sedeId: string) {
    this.areaModalError = null;
    this.areaForm = { sedeId, codigo: '', nombre: '' };
    this.showAreaModal = true;
  }

  closeAreaModal() {
    this.areaModalError = null;
    this.showAreaModal = false;
  }

  saveAreaClinica() {
    this.areaModalError = null;
    this.multiSedeService.createAreaClinica(this.areaForm).subscribe({
      next: () => {
        this.multiSedeService.clearCache();
        this.loadData();
        this.closeAreaModal();
        this.showBanner('success', 'Área clínica agregada correctamente.');
      },
      error: (err) => {
        this.areaModalError = err.error?.message || 'Error al agregar el área.';
      }
    });
  }

  deleteArea(id: string) {
    this.confirmarDesactivarAreaId = id;
  }

  cancelarDeleteArea() {
    this.confirmarDesactivarAreaId = null;
  }

  confirmarDeleteArea(id: string) {
    this.confirmarDesactivarAreaId = null;
    this.multiSedeService.deleteAreaClinica(id).subscribe({
      next: () => {
        this.multiSedeService.clearCache();
        this.loadData();
        this.showBanner('success', 'Área clínica desactivada.');
      },
      error: (err) => this.showBanner('error', err.error?.message || 'Error al desactivar el área.')
    });
  }

  activarArea(id: string) {
    this.multiSedeService.activarAreaClinica(id).subscribe({
      next: () => {
        this.multiSedeService.clearCache();
        this.loadData();
        this.showBanner('success', 'Área clínica reactivada.');
      },
      error: (err) => this.showBanner('error', err.error?.message || 'Error al activar el área.')
    });
  }

  private showBanner(tipo: 'error' | 'success', texto: string) {
    this.alertBanner = { tipo, texto };
  }
}
