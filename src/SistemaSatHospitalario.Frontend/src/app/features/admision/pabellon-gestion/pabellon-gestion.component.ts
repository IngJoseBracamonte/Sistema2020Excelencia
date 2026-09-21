import { Component, inject, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { Router, NavigationEnd } from '@angular/router';
import { filter } from 'rxjs';
import { LucideAngularModule } from 'lucide-angular';
import {
  PabellonService,
  PacienteQuirurgicoItem,
  CirugiaCalendarioItem,
  CrearOrdenCirugiaRequest
} from '../../../core/services/pabellon.service';
import { MedicoService } from '../../../core/services/medico.service';
import { PatientService, PatientRecord, RegisterSurgicalPatientRequest } from '../../../core/services/patient.service';
import { MultiSedeService, AreaClinica } from '../../../core/services/multi-sede.service';
import { environment } from '../../../../environments/environment';

import { PabellonCalendarioComponent } from './pabellon-calendario.component';
import { PabellonPacientesListaComponent } from './pabellon-pacientes-lista.component';
import { PanelDetalleCirugiaComponent } from './panel-detalle-cirugia.component';

@Component({
  selector: 'app-pabellon-gestion',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    LucideAngularModule,
    PabellonCalendarioComponent,
    PabellonPacientesListaComponent,
    PanelDetalleCirugiaComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="p-6 space-y-6 bg-gray-950 min-h-screen text-gray-100 font-sans">
      
      <!-- Top Action & Title Bar -->
      <div class="flex flex-col lg:flex-row justify-between items-start lg:items-center gap-4 bg-gray-900/60 p-4 rounded-2xl border border-gray-800/80 backdrop-blur-md shadow-xl">
        <div class="flex items-center gap-3">
          <div class="p-3 bg-sky-500/10 border border-sky-500/20 rounded-2xl text-sky-400">
            <lucide-icon name="stethoscope" class="w-7 h-7"></lucide-icon>
          </div>
          <div>
            <h1 class="text-xl font-bold text-white tracking-tight flex items-center gap-2">
              Pabellón Quirúrgico & Gestión de Cirugías
            </h1>
            <p class="text-xs text-gray-400">Programación operativa, checklist preoperatorio y honorarios médicos</p>
          </div>
        </div>

        <div class="flex flex-wrap items-center gap-3 w-full lg:w-auto">
          <!-- Switcher de Modos de Vista Principal -->
          <div class="bg-gray-950 p-1 rounded-xl border border-gray-800 flex items-center gap-1">
            <button
              (click)="cambiarModoVista('tablero')"
              [class.bg-sky-600]="vistaModo() === 'tablero'"
              [class.text-white]="vistaModo() === 'tablero'"
              [class.text-gray-400]="vistaModo() !== 'tablero'"
              class="px-3 py-1.5 rounded-lg text-xs font-semibold transition flex items-center gap-1.5"
            >
              <lucide-icon name="layout-list" class="w-3.5 h-3.5"></lucide-icon>
              Tablero de Pacientes
            </button>

            <button
              (click)="cambiarModoVista('calendario')"
              [class.bg-sky-600]="vistaModo() === 'calendario'"
              [class.text-white]="vistaModo() === 'calendario'"
              [class.text-gray-400]="vistaModo() !== 'calendario'"
              class="px-3 py-1.5 rounded-lg text-xs font-semibold transition flex items-center gap-1.5"
            >
              <lucide-icon name="calendar-days" class="w-3.5 h-3.5"></lucide-icon>
              Calendario Total
            </button>
          </div>
        </div>
      </div>

      <!-- VISTA 1: TABLERO Y LISTA MAESTRA DE PACIENTES -->
      @if (vistaModo() === 'tablero') {
        <app-pabellon-pacientes-lista
          [pacientes]="pacientesQuirurgicos()"
          (seleccionarPaciente)="onSeleccionarPaciente($event)"
          (nuevaCirugia)="abrirModalNuevaCirugia()"
          (filtrar)="onFiltrarPacientes($event)"
        ></app-pabellon-pacientes-lista>
      }

      <!-- VISTA 2: CALENDARIO QUIRÚRGICO TOTAL -->
      @if (vistaModo() === 'calendario') {
        <app-pabellon-calendario
          [cirugias]="calendarioItems()"
          [quirofanos]="quirofanos()"
          (seleccionarCirugia)="onSeleccionarDeCalendario($event)"
        ></app-pabellon-calendario>
      }

      <!-- PANEL LATERAL CONTEXTUAL POR ROL (DRAWER) -->
      @if (pacienteSeleccionadoDetalle()) {
        <app-panel-detalle-cirugia
          [paciente]="pacienteSeleccionadoDetalle()"
          (cerrar)="pacienteSeleccionadoDetalle.set(null)"
          (recargar)="recargarDatos()"
        ></app-panel-detalle-cirugia>
      }

      <!-- MODAL: PROGRAMAR NUEVA CIRUGÍA -->
      @if (modalNuevaCirugiaVisible()) {
        <div class="fixed inset-0 bg-black/80 backdrop-blur-sm z-50 flex items-center justify-center p-4">
          <div class="bg-gray-900 border border-gray-800 rounded-2xl shadow-2xl w-full max-w-xl p-6 space-y-4 text-white animate-fade-in">
            <div class="flex justify-between items-center border-b border-gray-800 pb-3">
              <h3 class="text-base font-bold text-sky-400 flex items-center gap-2">
                <lucide-icon name="plus" class="w-5 h-5"></lucide-icon>
                Programar Intervención Quirúrgica
              </h3>
              <button (click)="modalNuevaCirugiaVisible.set(false)" class="text-gray-400 hover:text-white transition">
                <lucide-icon name="x" class="w-5 h-5"></lucide-icon>
              </button>
            </div>

            <div class="space-y-3 text-xs">
              <!-- Descripción de la Cirugía -->
              <div>
                <label class="text-gray-400 mb-1 block font-semibold">Descripción del Procedimiento Quirúrgico *</label>
                <input
                  type="text"
                  [(ngModel)]="nuevaCirugiaForm.descripcionCirugia"
                  placeholder="Ej: Apendicectomía Laparoscópica"
                  class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500"
                />
              </div>

              <!-- Sala / Quirófano y Modalidad de Anestesia -->
              <div class="grid grid-cols-2 gap-3">
                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Quirófano / Sala Quirúrgica *</label>
                  <select
                    [ngModel]="nuevaCirugiaForm.areaClinicaId"
                    (ngModelChange)="onQuirofanoSeleccionado($event)"
                    class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500"
                  >
                    @for (q of quirofanos(); track q.id) {
                      <option [value]="q.id">{{ q.nombre }} ({{ q.codigo }})</option>
                    }
                    @if (quirofanos().length === 0) {
                      <option value="">Sin quirófanos configurados</option>
                    }
                  </select>
                </div>

                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Modalidad de Anestesia</label>
                  <select [(ngModel)]="nuevaCirugiaForm.modalidadAnestesia" class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500">
                    <option value="General">General</option>
                    <option value="Epidural / Raquídea">Epidural / Raquídea</option>
                    <option value="Sedación Local">Sedación Local</option>
                    <option value="Bloqueo Regional">Bloqueo Regional</option>
                  </select>
                </div>
              </div>

              <!-- Tarifas Administrativas Iniciales -->
              <div class="grid grid-cols-2 gap-3">
                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Derecho de Sala (USD $)</label>
                  <input
                    type="number"
                    step="0.01"
                    [(ngModel)]="nuevaCirugiaForm.precioDerechoSalaUsd"
                    class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white font-mono focus:outline-none focus:border-sky-500"
                  />
                </div>
                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Precio Base Cirugía (USD $)</label>
                  <input
                    type="number"
                    step="0.01"
                    [(ngModel)]="nuevaCirugiaForm.precioBaseUsd"
                    class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white font-mono focus:outline-none focus:border-sky-500"
                  />
                </div>
              </div>

              <!-- Flag Alquilado -->
              <div class="flex items-center gap-2 pt-1">
                <input
                  type="checkbox"
                  id="nuevoAlquiladoCheck"
                  [(ngModel)]="nuevaCirugiaForm.esAlquilado"
                  class="w-4 h-4 rounded text-sky-600 bg-gray-950 border-gray-700 cursor-pointer"
                />
                <label for="nuevoAlquiladoCheck" class="text-gray-300 font-medium cursor-pointer">
                  Pabellón Alquilado (Médico Externo / Tarifa Solo Sala)
                </label>
              </div>

              <!-- Fecha Programada y Cirujano Principal -->
              <div class="grid grid-cols-2 gap-3">
                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Fecha y Hora Programada *</label>
                  <input
                    type="datetime-local"
                    [(ngModel)]="nuevaCirugiaForm.fechaHoraProgramada"
                    class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500"
                  />
                </div>
                <div>
                  <label class="text-gray-400 mb-1 block font-semibold">Cirujano Principal *</label>
                  <select [(ngModel)]="nuevaCirugiaForm.medicoId" class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500">
                    <option value="">Seleccione Cirujano</option>
                    @for (med of medicos(); track med.id) {
                      <option [value]="med.id">{{ med.nombre }}</option>
                    }
                  </select>
                </div>
              </div>

              <!-- Buscador de Pacientes DB-Driven -->
              <div>
                <div class="mb-1 flex items-center justify-between gap-3">
                  <label class="text-gray-400 block font-semibold">Paciente (Búsqueda por Cédula o Nombre) *</label>
                  <button
                    type="button"
                    (click)="abrirRegistroPaciente()"
                    data-testid="abrir-registro-paciente"
                    class="text-sky-400 hover:text-sky-300 font-semibold transition"
                  >
                    Registrar paciente
                  </button>
                </div>
                <div class="relative">
                  <input
                    type="text"
                    [ngModel]="pacienteSearchQuery()"
                    (ngModelChange)="buscarPacientes($event)"
                    placeholder="Escriba cédula o nombre del paciente..."
                    class="w-full bg-gray-950 border border-gray-700 rounded-xl px-3 py-2 text-white focus:outline-none focus:border-sky-500"
                  />
                  @if (pacientesEncontrados().length > 0) {
                    <div class="absolute left-0 right-0 top-full mt-1 bg-gray-900 border border-gray-700 rounded-xl shadow-2xl z-50 max-h-48 overflow-y-auto divide-y divide-gray-800">
                      @for (p of pacientesEncontrados(); track p.id) {
                        <div (click)="seleccionarPaciente(p)" class="p-3 hover:bg-sky-600/20 cursor-pointer flex justify-between items-center transition">
                          <div>
                            <span class="text-xs font-bold text-white block">{{ p.nombre }} {{ p.apellidos || '' }}</span>
                            <span class="text-[10px] text-gray-400">CI: {{ p.cedula }}</span>
                          </div>
                          <span class="text-[10px] bg-sky-500/20 text-sky-400 px-2 py-0.5 rounded-md font-semibold">Seleccionar</span>
                        </div>
                      }
                    </div>
                  }
                </div>

                @if (pacienteSearchQuery().trim().length >= 2 && pacientesEncontrados().length === 0) {
                  <button
                    type="button"
                    (click)="abrirRegistroPaciente()"
                    data-testid="registrar-paciente-sin-resultados"
                    class="mt-2 text-xs text-sky-400 hover:text-sky-300 font-semibold transition"
                  >
                    No se encontró el paciente. Registrarlo ahora
                  </button>
                }

                @if (pacienteSeleccionado()) {
                  <div class="mt-2 p-2.5 bg-sky-500/10 border border-sky-500/20 rounded-xl flex items-center justify-between text-xs text-sky-300">
                    <span>👤 {{ pacienteSeleccionado()?.nombre }} (CI: {{ pacienteSeleccionado()?.cedula }})</span>
                    <span class="text-[10px] text-emerald-400 font-semibold">✓ Paciente Seleccionado</span>
                  </div>
                }
              </div>
            </div>

            @if (errorNuevaCirugia()) {
              <div class="p-2.5 bg-red-500/10 border border-red-500/20 rounded-xl text-xs text-red-400">
                {{ errorNuevaCirugia() }}
              </div>
            }

            <div class="flex justify-end gap-2 pt-3 border-t border-gray-800">
              <button (click)="modalNuevaCirugiaVisible.set(false)" class="bg-gray-800 hover:bg-gray-700 text-gray-300 text-xs px-4 py-2 rounded-xl">
                Cancelar
              </button>
              <button
                (click)="guardarNuevaCirugia()"
                [disabled]="!esFormularioValido() || guardandoCirugia()"
                class="bg-sky-600 hover:bg-sky-500 text-white text-xs font-semibold px-4 py-2 rounded-xl disabled:opacity-50 transition shadow-lg shadow-sky-600/20"
              >
                {{ guardandoCirugia() ? 'Guardando...' : 'Guardar y Programar' }}
              </button>
            </div>
          </div>
        </div>
      }

      @if (modalRegistroPacienteVisible()) {
        <div class="fixed inset-0 z-[60] flex items-center justify-center bg-black/80 p-4 backdrop-blur-sm">
          <div class="w-full max-w-lg space-y-4 rounded-2xl border border-gray-800 bg-gray-900 p-6 text-white shadow-2xl">
            <div class="flex items-center justify-between border-b border-gray-800 pb-3">
              <h3 class="flex items-center gap-2 text-base font-bold text-sky-400">
                <lucide-icon name="user-plus" class="h-5 w-5"></lucide-icon>
                Registrar paciente
              </h3>
              <button type="button" (click)="modalRegistroPacienteVisible.set(false)" class="text-gray-400 hover:text-white" aria-label="Cerrar registro de paciente">
                <lucide-icon name="x" class="h-5 w-5"></lucide-icon>
              </button>
            </div>

            <div class="grid grid-cols-1 gap-3 text-xs sm:grid-cols-2">
              <div>
                <label class="mb-1 block font-semibold text-gray-400">Cédula o Pasaporte *</label>
                <input [(ngModel)]="nuevoPacienteForm.cedula" (ngModelChange)="verificarPacienteExistente($event)" data-testid="registro-paciente-cedula" type="text" class="w-full rounded-xl border border-gray-700 bg-gray-950 px-3 py-2 text-white focus:border-sky-500 focus:outline-none" />
                @if (verificandoPacienteExistente()) {
                  <p class="mt-1 text-[11px] text-gray-400">Verificando paciente...</p>
                } @else if (pacienteExistente()) {
                  <div class="mt-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-2 text-[11px] text-amber-100">
                    <p class="font-semibold">Este paciente ya está registrado.</p>
                    <p class="mt-0.5 text-amber-200/80">{{ pacienteExistente()!.nombre }} {{ pacienteExistente()!.apellidos || '' }}</p>
                    <button type="button" (click)="usarPacienteExistente()" class="mt-1.5 font-semibold text-sky-300 hover:text-sky-200">Usar paciente existente</button>
                  </div>
                }
              </div>
              <div>
                <label class="mb-1 block font-semibold text-gray-400">Teléfono</label>
                <input [(ngModel)]="nuevoPacienteForm.celular" data-testid="registro-paciente-telefono" type="tel" class="w-full rounded-xl border border-gray-700 bg-gray-950 px-3 py-2 text-white focus:border-sky-500 focus:outline-none" />
              </div>
              <div>
                <label class="mb-1 block font-semibold text-gray-400">Nombre *</label>
                <input [(ngModel)]="nuevoPacienteForm.nombre" data-testid="registro-paciente-nombre" type="text" class="w-full rounded-xl border border-gray-700 bg-gray-950 px-3 py-2 text-white focus:border-sky-500 focus:outline-none" />
              </div>
              <div>
                <label class="mb-1 block font-semibold text-gray-400">Apellidos</label>
                <input [(ngModel)]="nuevoPacienteForm.apellidos" data-testid="registro-paciente-apellidos" type="text" class="w-full rounded-xl border border-gray-700 bg-gray-950 px-3 py-2 text-white focus:border-sky-500 focus:outline-none" />
              </div>
              <div class="sm:col-span-2">
                <label class="mb-1 block font-semibold text-gray-400">Dirección</label>
                <input [(ngModel)]="nuevoPacienteForm.direccion" data-testid="registro-paciente-direccion" type="text" class="w-full rounded-xl border border-gray-700 bg-gray-950 px-3 py-2 text-white focus:border-sky-500 focus:outline-none" />
              </div>
            </div>

            @if (errorRegistroPaciente()) {
              <p class="text-xs text-red-400">{{ errorRegistroPaciente() }}</p>
            }

            <div class="flex justify-end gap-2 border-t border-gray-800 pt-3">
              <button type="button" (click)="modalRegistroPacienteVisible.set(false)" class="rounded-xl bg-gray-800 px-4 py-2 text-xs text-gray-300 hover:bg-gray-700">Cancelar</button>
              <button type="button" (click)="registrarPacienteQuirurgico()" [disabled]="!esRegistroPacienteValido() || registrandoPaciente() || verificandoPacienteExistente() || pacienteExistente()" data-testid="guardar-registro-paciente" class="rounded-xl bg-sky-600 px-4 py-2 text-xs font-semibold text-white hover:bg-sky-500 disabled:opacity-50">
                {{ registrandoPaciente() ? 'Guardando...' : 'Guardar paciente' }}
              </button>
            </div>
          </div>
        </div>
      }

    </div>
  `
})
export class PabellonGestionComponent implements OnInit {
  private pabellonService = inject(PabellonService);
  private medicoService = inject(MedicoService);
  private patientService = inject(PatientService);
  private multiSedeService = inject(MultiSedeService);
  private http = inject(HttpClient);
  private router = inject(Router);

  // Estados Reactivos con Signals
  public vistaModo = signal<'tablero' | 'calendario'>('tablero');
  public pacientesQuirurgicos = signal<PacienteQuirurgicoItem[]>([]);
  public calendarioItems = signal<CirugiaCalendarioItem[]>([]);
  public pacienteSeleccionadoDetalle = signal<PacienteQuirurgicoItem | null>(null);

  public medicos = signal<{ id: string; nombre: string; especialidad?: string; activo?: boolean }[]>([]);
  public quirofanos = signal<AreaClinica[]>([]);

  // Búsqueda de Pacientes
  public pacienteSearchQuery = signal<string>('');
  public pacientesEncontrados = signal<PatientRecord[]>([]);
  public pacienteSeleccionado = signal<PatientRecord | null>(null);
  public modalNuevaCirugiaVisible = signal<boolean>(false);
  public guardandoCirugia = signal<boolean>(false);
  public errorNuevaCirugia = signal<string>('');
  public modalRegistroPacienteVisible = signal<boolean>(false);
  public registrandoPaciente = signal<boolean>(false);
  public errorRegistroPaciente = signal<string>('');
  public verificandoPacienteExistente = signal<boolean>(false);
  public pacienteExistente = signal<PatientRecord | null>(null);
  public nuevoPacienteForm: RegisterSurgicalPatientRequest = this.crearFormularioPaciente();

  public nuevaCirugiaForm: CrearOrdenCirugiaRequest = {
    cuentaServicioId: '',
    pacienteId: '',
    descripcionCirugia: '',
    precioBaseUsd: 0,
    medicoId: '',
    fechaHoraProgramada: new Date().toISOString().slice(0, 16),
    salaQuirofano: 'Quirófano 1',
    modalidadAnestesia: 'General',
    esAlquilado: false,
    precioDerechoSalaUsd: 0
  };

  ngOnInit(): void {
    this.sincronizarVistaConRuta();
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd)
    ).subscribe(() => {
      this.sincronizarVistaConRuta();
    });

    this.recargarDatos();
    this.cargarMedicos();
    this.cargarQuirofanos();
  }

  private sincronizarVistaConRuta(): void {
    const url = this.router.url;
    if (url.includes('/calendario')) {
      this.vistaModo.set('calendario');
    } else {
      this.vistaModo.set('tablero');
    }
  }

  public cambiarModoVista(modo: 'tablero' | 'calendario'): void {
    this.vistaModo.set(modo);
    this.router.navigate(['/pabellon', modo]);
  }

  recargarDatos(): void {
    this.pabellonService.getPacientesQuirurgicos().subscribe(items => {
      this.pacientesQuirurgicos.set(items || []);
      // Actualizar detalle si está abierto
      const abierto = this.pacienteSeleccionadoDetalle();
      if (abierto) {
        const actualizado = (items || []).find(i => i.id === abierto.id);
        if (actualizado) {
          this.pacienteSeleccionadoDetalle.set(actualizado);
        }
      }
    });

    this.pabellonService.getCalendario().subscribe(items => {
      this.calendarioItems.set(items || []);
    });
  }

  cargarMedicos(): void {
    this.medicoService.getAll().subscribe({
      next: (res: any[]) => this.medicos.set(res || [])
    });
  }

  cargarQuirofanos(): void {
    this.multiSedeService.getAreasClinicas().subscribe({
      next: (areas: AreaClinica[]) => {
        const cirugiaSedeId = '10000000-0000-0000-0000-000000000005';
        // Filtrar exclusivamente los quirófanos (por Sede Cirugía o por nombre/código de quirófano)
        const soloQuirofanos = (areas || []).filter(a => 
          a.activo !== false && (
            a.sedeId === cirugiaSedeId ||
            (a.sedeNombre || '').toLowerCase().includes('cirug') ||
            (a.nombre || '').toLowerCase().includes('quiróf') ||
            (a.nombre || '').toLowerCase().includes('quirof') ||
            (a.nombre || '').toLowerCase().includes('parto') ||
            (a.codigo || '').toLowerCase().startsWith('qx') ||
            (a.codigo || '').toLowerCase().startsWith('q')
          )
        );

        if (soloQuirofanos.length > 0) {
          this.quirofanos.set(soloQuirofanos);
          if (!this.nuevaCirugiaForm.areaClinicaId) {
            this.nuevaCirugiaForm.areaClinicaId = soloQuirofanos[0].id;
            this.nuevaCirugiaForm.salaQuirofano = soloQuirofanos[0].nombre;
            this.nuevaCirugiaForm.sedeQuirofanoId = soloQuirofanos[0].sedeId;
          }
        } else {
          // Fallback por defecto si aún no se han anexado quirófanos en BD
          const defaultQuirofanos: AreaClinica[] = [
            { id: '10000000-0000-0000-0000-000000000051', codigo: 'QX-1', nombre: 'Quirófano 1', activo: true },
            { id: '10000000-0000-0000-0000-000000000052', codigo: 'QX-2', nombre: 'Quirófano 2', activo: true },
            { id: '10000000-0000-0000-0000-000000000053', codigo: 'SALA-PARTOS', nombre: 'Sala de Partos', activo: true }
          ];
          this.quirofanos.set(defaultQuirofanos);
          this.nuevaCirugiaForm.areaClinicaId = defaultQuirofanos[0].id;
          this.nuevaCirugiaForm.salaQuirofano = defaultQuirofanos[0].nombre;
        }
      },
      error: (err) => {
        console.error('[PABELLON] Error al cargar quirófanos:', err);
        this.quirofanos.set([
          { id: '10000000-0000-0000-0000-000000000051', codigo: 'QX-1', nombre: 'Quirófano 1', activo: true },
          { id: '10000000-0000-0000-0000-000000000052', codigo: 'QX-2', nombre: 'Quirófano 2', activo: true },
          { id: '10000000-0000-0000-0000-000000000053', codigo: 'SALA-PARTOS', nombre: 'Sala de Partos', activo: true }
        ]);
      }
    });
  }

  onQuirofanoSeleccionado(areaId: string): void {
    const q = this.quirofanos().find(item => item.id === areaId);
    if (q) {
      this.nuevaCirugiaForm.areaClinicaId = q.id;
      this.nuevaCirugiaForm.salaQuirofano = q.nombre;
      this.nuevaCirugiaForm.sedeQuirofanoId = q.sedeId;
    }
  }

  onFiltrarPacientes(filtros: { busqueda: string; estado: string }): void {
    this.pabellonService.getPacientesQuirurgicos(filtros.busqueda, filtros.estado).subscribe(items => {
      this.pacientesQuirurgicos.set(items || []);
    });
  }

  onSeleccionarPaciente(p: PacienteQuirurgicoItem): void {
    this.pacienteSeleccionadoDetalle.set(p);
  }

  onSeleccionarDeCalendario(cal: CirugiaCalendarioItem): void {
    const p = this.pacientesQuirurgicos().find(item => item.id === cal.id);
    if (p) {
      this.pacienteSeleccionadoDetalle.set(p);
    } else {
      this.pabellonService.getPacientesQuirurgicos().subscribe(items => {
        this.pacientesQuirurgicos.set(items || []);
        const found = items.find(i => i.id === cal.id);
        if (found) this.pacienteSeleccionadoDetalle.set(found);
      });
    }
  }

  buscarPacientes(term: string): void {
    this.pacienteSearchQuery.set(term);
    if (!term || term.trim().length < 2) {
      this.pacientesEncontrados.set([]);
      return;
    }
    this.patientService.searchSurgicalPatients(term.trim()).subscribe({
      next: (res) => this.pacientesEncontrados.set(res || []),
      error: () => this.pacientesEncontrados.set([])
    });
  }

  seleccionarPaciente(p: PatientRecord): void {
    this.pacienteSeleccionado.set(p);
    this.nuevaCirugiaForm.pacienteId = p.id;
    this.nuevaCirugiaForm.cuentaServicioId = undefined;
    this.pacientesEncontrados.set([]);
    this.pacienteSearchQuery.set(`${p.nombre} ${p.apellidos || ''} (${p.cedula})`);
  }

  abrirModalNuevaCirugia(): void {
    this.pacienteSearchQuery.set('');
    this.pacientesEncontrados.set([]);
    this.pacienteSeleccionado.set(null);
    const primerQ = this.quirofanos().length > 0 ? this.quirofanos()[0] : null;
    this.nuevaCirugiaForm = {
      cuentaServicioId: undefined,
      pacienteId: '',
      descripcionCirugia: '',
      precioBaseUsd: 0,
      medicoId: this.medicos().length > 0 ? this.medicos()[0].id : '',
      fechaHoraProgramada: new Date().toISOString().slice(0, 16),
      salaQuirofano: primerQ?.nombre || 'Quirófano 1',
      modalidadAnestesia: 'General',
      esAlquilado: false,
      precioDerechoSalaUsd: 0,
      areaClinicaId: primerQ?.id,
      sedeQuirofanoId: primerQ?.sedeId
    };
    this.errorNuevaCirugia.set('');
    this.guardandoCirugia.set(false);
    this.modalNuevaCirugiaVisible.set(true);
  }

  abrirRegistroPaciente(): void {
    this.errorRegistroPaciente.set('');
    this.verificandoPacienteExistente.set(false);
    this.pacienteExistente.set(null);
    this.nuevoPacienteForm = {
      ...this.crearFormularioPaciente(),
      cedula: this.pacienteSearchQuery().trim()
    };
    if (this.nuevoPacienteForm.cedula) {
      this.verificarPacienteExistente(this.nuevoPacienteForm.cedula);
    }
    this.modalRegistroPacienteVisible.set(true);
  }

  verificarPacienteExistente(cedula: string): void {
    const cedulaNormalizada = cedula.trim().toLowerCase();
    this.pacienteExistente.set(null);

    if (cedulaNormalizada.length < 2) {
      this.verificandoPacienteExistente.set(false);
      return;
    }

    this.verificandoPacienteExistente.set(true);
    this.patientService.searchSurgicalPatients(cedula.trim()).subscribe({
      next: pacientes => {
        if (this.nuevoPacienteForm.cedula.trim().toLowerCase() !== cedulaNormalizada) {
          return;
        }

        const paciente = (pacientes || []).find(item => item.cedula.trim().toLowerCase() === cedulaNormalizada) || null;
        this.pacienteExistente.set(paciente);
        this.verificandoPacienteExistente.set(false);
      },
      error: () => {
        if (this.nuevoPacienteForm.cedula.trim().toLowerCase() === cedulaNormalizada) {
          this.verificandoPacienteExistente.set(false);
        }
      }
    });
  }

  usarPacienteExistente(): void {
    const paciente = this.pacienteExistente();
    if (!paciente) {
      return;
    }

    this.seleccionarPaciente(paciente);
    this.modalRegistroPacienteVisible.set(false);
  }

  esRegistroPacienteValido(): boolean {
    return !!(
      this.nuevoPacienteForm.cedula.trim() &&
      this.nuevoPacienteForm.nombre.trim() &&
      !this.pacienteExistente()
    );
  }

  registrarPacienteQuirurgico(): void {
    if (!this.esRegistroPacienteValido() || this.registrandoPaciente() || this.verificandoPacienteExistente()) {
      return;
    }

    this.registrandoPaciente.set(true);
    this.errorRegistroPaciente.set('');
    this.patientService.registerSurgicalPatient(this.nuevoPacienteForm).subscribe({
      next: patient => {
        this.seleccionarPaciente(patient);
        this.modalRegistroPacienteVisible.set(false);
        this.registrandoPaciente.set(false);
      },
      error: () => {
        this.errorRegistroPaciente.set('No se pudo registrar el paciente. Verifique los datos e intente nuevamente.');
        this.registrandoPaciente.set(false);
      }
    });
  }

  esFormularioValido(): boolean {
    return !!(
      this.nuevaCirugiaForm.descripcionCirugia?.trim() &&
      this.nuevaCirugiaForm.medicoId &&
      this.nuevaCirugiaForm.pacienteId?.trim() &&
      this.nuevaCirugiaForm.fechaHoraProgramada
    );
  }

  guardarNuevaCirugia(): void {
    if (!this.esFormularioValido() || this.guardandoCirugia()) return;

    this.guardandoCirugia.set(true);
    this.errorNuevaCirugia.set('');

    const { cuentaServicioId, ...orden } = this.nuevaCirugiaForm;
    this.pabellonService.crearOrden(orden).subscribe({
      next: () => {
        this.guardandoCirugia.set(false);
        this.modalNuevaCirugiaVisible.set(false);
        this.recargarDatos();
      },
      error: (err) => {
        this.guardandoCirugia.set(false);
        this.errorNuevaCirugia.set(err?.error?.message || 'No se pudo programar la intervención quirúrgica. Verifique los datos.');
      }
    });
  }

  private crearFormularioPaciente(): RegisterSurgicalPatientRequest {
    return {
      cedula: '',
      nombre: '',
      apellidos: '',
      celular: '',
      direccion: ''
    };
  }
}
