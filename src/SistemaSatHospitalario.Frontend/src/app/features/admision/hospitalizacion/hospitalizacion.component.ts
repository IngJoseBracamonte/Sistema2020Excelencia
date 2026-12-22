import { Component, inject, OnInit, OnDestroy, signal, computed, effect } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';

import { MultiSedeService, SedeDto } from '../../../core/services/multi-sede.service';
import { AuthService } from '../../../core/services/auth.service';
import { SignalrService } from '../../../core/services/signalr.service';
import { HOSPITALIZACION_TABS, HospitalizacionTabType } from '../../../core/constants/module-tabs.constants';
import { SEDE_IDS } from '../../../core/constants/sede.constants';
import { CLASIFICACION_AREA_IDS } from '../../../core/constants/clasificacion-area.constants';
import { 
  LucideAngularModule, 
  Bed, 
  Activity, 
  Clock, 
  DollarSign, 
  FileText, 
  Plus, 
  X, 
  Check, 
  User, 
  UserCheck,
  CreditCard,
  Printer,
  Eye, 
  ArrowRight,
  RefreshCcw,
  Sparkles,
  ClipboardList,
  DoorOpen,
  Trash2,
  Layers,
  Edit3
} from 'lucide-angular';

import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';

@Component({
  selector: 'app-hospitalizacion',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, PageHeaderComponent],
  templateUrl: './hospitalizacion.component.html'
})
export class HospitalizacionComponent implements OnInit, OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly sedeService = inject(MultiSedeService);
  private readonly signalRService = inject(SignalrService);
  public readonly auth = inject(AuthService);

  // Constantes de Pestañas Principales expuestas al template
  public readonly TABS = HOSPITALIZACION_TABS;
  public activeTab = signal<HospitalizacionTabType>(HOSPITALIZACION_TABS.CAMAS);

  // State version control for network cut reconciliation
  public currentStateVersion = signal<number>(0);

  constructor() {
    // Escuchar cambios reactivos de SignalR y manejar reconciliación de versión
    effect(() => {
      const update = this.signalRService.incomingCamaUpdates();
      if (update) {
        const localVer = this.currentStateVersion();
        const remoteVer = update.versionEstado;
        
        console.log(`[HOSPITALIZACION] Actualización SignalR recibida. Local: ${localVer}, Remote: ${remoteVer}`);
        
        if (remoteVer === localVer + 1) {
          // Incremento secuencial feliz, refrescamos silenciosamente
          this.currentStateVersion.set(remoteVer);
          this.refrescarCamasSilenciosamente();
        } else if (remoteVer !== localVer) {
          // Salto de versión detectado (micro-corte de red), reconciliamos todo con pull directo
          console.warn(`[HOSPITALIZACION] Brecha de versión en SignalR (${localVer} -> ${remoteVer}). Reconciliando...`);
          this.reconciliarEstadoCompleto();
        }
      }
    }, { allowSignalWrites: true });
  }

  readonly icons = {
    Bed,
    Activity,
    Clock,
    DollarSign,
    FileText,
    Plus,
    X,
    Check,
    User,
    UserCheck,
    CreditCard,
    Printer,
    Eye,
    ArrowRight,
    RefreshCcw,
    Sparkles,
    ClipboardList,
    DoorOpen,
    Trash2,
    Layers,
    Edit3
  };

  // State Signals
  public camas = signal<any[]>([]);
  public habitacionesDeshabilitadas = signal<any[]>([]);
  public mostrarDeshabilitadas = signal<boolean>(false);
  public confirmarDeshabilitarHabitacionId = signal<string | null>(null);
  public quirofanos = signal<any[]>([]);
  public sedes = signal<any[]>([]);
  public isLoading = signal<boolean>(false);
  public isSaving = signal<boolean>(false);
  public isSavingQuirofano = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);

  // Modal de Historial Triage
  public showHistoryModal = signal<boolean>(false);
  public selectedCamaForHistory = signal<any>(null);

  // Formulario de Nueva / Editar Cama
  public showCreateForm = signal<boolean>(false);
  public editingCamaId = signal<string | null>(null);
  public nuevaCama = {
    codigo: '',
    nombre: '',
    sedeId: '',
    esAreaAdmision: false
  };

  // Formulario de Anexar / Editar Quirófano
  public showCreateQuirofanoModal = signal<boolean>(false);
  public editingQuirofanoId = signal<string | null>(null);
  public nuevoQuirofano = {
    codigo: '',
    nombre: ''
  };

  // Filtros de Sede
  public selectedSedeFilter = signal<string>('');

  public isAdmin(): boolean {
    return this.auth.isAdmin();
  }

  public canShowDisabledBedsToggle(): boolean {
    return this.activeTab() === this.TABS.CAMAS && this.isAdmin();
  }

  ngOnInit() {
    const token = this.auth.getToken() || '';
    const role = this.auth.currentUser()?.role || '';
    this.signalRService.startConnection(token, role);
    this.cargarDatos();
  }

  ngOnDestroy() {
    this.signalRService.stopConnection();
  }

  public cargarDatos() {
    this.isLoading.set(true);
    this.errorMessage.set(null);

    // 1. Cargar Camas de Monitoreo
    this.sedeService.getCamasMonitoreo().subscribe({
      next: (res) => {
        this.camas.set(res);
        if (res && res.length > 0) {
          this.currentStateVersion.set(res[0].versionEstado || 0);
        }
        this.isLoading.set(false);
      },
      error: (err) => {
        console.error('[HOSPITALIZACION] Error al cargar camas:', err);
        this.errorMessage.set('No se pudo recuperar el listado de camas de monitoreo.');
        this.isLoading.set(false);
      }
    });

    // 2. Cargar Sedes activas (excluyendo Almacén Principal) con forceRefresh para que Refrescar siempre actualice
    this.sedeService.getSedes(true).subscribe({
      next: (res) => {
        const clinicalSedes = res.filter(s => s.activo && !s.esPrincipal && (s.esAreaAtencion || s.tipoIngresoId != null || (s.codigo !== 'CIRUGIA' && s.codigo !== 'SEDE-CIRUGIA')));
        const noPrincipales = res.filter(s => s.activo && !s.esPrincipal);
        this.sedes.set(clinicalSedes.length > 0 ? clinicalSedes : noPrincipales);
        this.allActiveSedes.set(noPrincipales);
        if (this.sedes().length > 0 && !this.nuevaCama.sedeId) {
          this.nuevaCama.sedeId = this.sedes()[0].id;
        }
      },
      error: (err) => console.error('[HOSPITALIZACION] Error al cargar sedes:', err)
    });

    // 3. Cargar Quirófanos (forceRefresh)
    this.cargarQuirofanos(true);

    // 4. Cargar habitaciones deshabilitadas para permitir su reactivación.
    this.cargarHabitacionesDeshabilitadas(true);
  }

  public allActiveSedes = signal<SedeDto[]>([]);

  public sedesClinicasCombobox = computed(() =>
    this.sedes().filter(s =>
      s.activo &&
      !s.esPrincipal &&
      (s.esAreaAtencion || s.tipoIngresoId != null || (s.codigo !== 'CIRUGIA' && s.codigo !== 'SEDE-CIRUGIA'))
    )
  );

  public cargarQuirofanos(forceRefresh = false) {
    this.sedeService.getAreasClinicas(undefined, forceRefresh).subscribe({
      next: (areas: any[]) => {
        const sedeCirugia = this.allActiveSedes().find(s => !s.esPrincipal && !s.esAreaAtencion && (s.codigo === 'CIRUGIA' || s.codigo === 'SEDE-CIRUGIA'));
        const cirugiaSedeId = sedeCirugia?.id || SEDE_IDS.CIRUGIA;
        const listaQuirofanos = (areas || []).filter(a =>
          a.activo !== false && (a.sedeId === cirugiaSedeId)
        );
        this.quirofanos.set(listaQuirofanos);
      },
      error: (err) => console.error('[HOSPITALIZACION] Error al cargar quirófanos:', err)
    });
  }

  public refrescarCamasSilenciosamente() {
    this.sedeService.getCamasMonitoreo().subscribe({
      next: (res) => {
        this.camas.set(res);
      },
      error: (err) => console.error('[HOSPITALIZACION] Error en refresco silencioso de camas:', err)
    });
  }

  public reconciliarEstadoCompleto() {
    this.sedeService.getCamasMonitoreo().subscribe({
      next: (res) => {
        this.camas.set(res);
        if (res && res.length > 0) {
          this.currentStateVersion.set(res[0].versionEstado || 0);
        }
      },
      error: (err) => console.error('[HOSPITALIZACION] Error al reconciliar estado de camas:', err)
    });
  }

  // Camas filtradas por sede seleccionada (excluyendo Almacén Principal, Quirófanos y Sedes desactivadas)
  public camasFiltradas = computed(() => {
    const activeClinicalIds = new Set(this.sedes().filter(s => s.activo !== false).map(s => (s.id || '').toLowerCase()));
    const list = this.camas().filter(c =>
      !c.esPrincipal &&
      c.sedeId !== SEDE_IDS.PRINCIPAL &&
      !CLASIFICACION_AREA_IDS.AREAS_QUIRURGICAS.includes(c.clasificacionId as any) &&
      (activeClinicalIds.size === 0 || !c.sedeId || activeClinicalIds.has((c.sedeId || '').toLowerCase()))
    );
    const filter = this.selectedSedeFilter().toLowerCase().trim();
    if (!filter) return list;
    return list.filter(c =>
      (c.sedeId || '').toLowerCase() === filter ||
      (c.nombre || '').toLowerCase().includes(filter) ||
      (c.codigo || '').toLowerCase().includes(filter) ||
      (c.sedeNombre || '').toLowerCase().includes(filter)
    );
  });

  // Habitaciones deshabilitadas. El filtro por clasificación evita mezclar áreas comunes o quirófanos.
  public habitacionesDeshabilitadasFiltradas = computed(() => {
    const camaId = CLASIFICACION_AREA_IDS.CAMA.toLowerCase();
    const list = this.habitacionesDeshabilitadas().filter(h =>
      h.activo === false &&
      String(h.clasificacionId || CLASIFICACION_AREA_IDS.CAMA).toLowerCase() === camaId &&
      !h.esSubAreaAlmacenPrincipal &&
      h.sedeId !== SEDE_IDS.PRINCIPAL
    );
    const filter = this.selectedSedeFilter().toLowerCase().trim();
    if (!filter) return list;
    return list.filter(h =>
      (h.sedeId || '').toLowerCase() === filter ||
      (h.nombre || '').toLowerCase().includes(filter) ||
      (h.codigo || '').toLowerCase().includes(filter) ||
      (h.sedeNombre || '').toLowerCase().includes(filter)
    );
  });

  public cargarHabitacionesDeshabilitadas(forceRefresh = false) {
    this.sedeService.getAreasClinicas(undefined, forceRefresh, true).subscribe({
      next: (areas: any[]) => {
        this.habitacionesDeshabilitadas.set((areas || []).filter(a =>
          a.activo === false &&
          String(a.clasificacionId || CLASIFICACION_AREA_IDS.CAMA).toLowerCase() === CLASIFICACION_AREA_IDS.CAMA.toLowerCase()
        ));
      },
      error: (err) => console.error('[HOSPITALIZACION] Error al cargar habitaciones deshabilitadas:', err)
    });
  }

  public toggleMostrarDeshabilitadas() {
    const mostrar = !this.mostrarDeshabilitadas();
    this.mostrarDeshabilitadas.set(mostrar);
    if (mostrar) this.cargarHabitacionesDeshabilitadas(true);
  }

  // Métricas rápidas
  public totalCamas = computed(() => this.camasFiltradas().length);
  public camasDisponiblesCount = computed(() => this.camasFiltradas().filter(c => c.estado === 'Disponible').length);
  public camasOcupadasCount = computed(() => this.camasFiltradas().filter(c => c.estado === 'Ocupada').length);
  
  public porcentajeOcupacion = computed(() => {
    const total = this.totalCamas();
    if (total === 0) return 0;
    return Math.round((this.camasOcupadasCount() / total) * 100);
  });

  // Abrir Modal de Historial Triage
  public verHistorialClinico(cama: any) {
    this.selectedCamaForHistory.set(cama);
    this.showHistoryModal.set(true);
  }

  // Redirección en caliente a la facturación
  public irAFacturacion(cama: any) {
    if (cama.pacienteCedula) {
      // Redirigir al Cierre de Cuenta con el queryParam de cedula
      this.router.navigate(['/admision/cierre-cuenta/Hospitalizacion'], {
        queryParams: { cedula: cama.pacienteCedula }
      });
    }
  }

  public abrirModalCrearCama() {
    this.editingCamaId.set(null);
    this.errorMessage.set(null);
    this.nuevaCama = {
      codigo: '',
      nombre: '',
      sedeId: this.sedes().length > 0 ? this.sedes()[0].id : '',
      esAreaAdmision: false
    };
    this.showCreateForm.set(true);
  }

  public abrirModalEditarCama(cama: any) {
    const id = cama.camaId || cama.id;
    if (!id) return;
    this.editingCamaId.set(id);
    this.errorMessage.set(null);
    this.nuevaCama = {
      codigo: cama.codigo || '',
      nombre: cama.nombre || '',
      sedeId: cama.sedeId || (this.sedes().length > 0 ? this.sedes()[0].id : ''),
      esAreaAdmision: !!cama.esAreaAdmision
    };
    this.showCreateForm.set(true);
  }

  public cerrarModalCama() {
    this.showCreateForm.set(false);
    this.editingCamaId.set(null);
  }

  // Alta / Actualización de Camas
  public crearNuevaCama() {
    this.errorMessage.set(null);
    if (!this.nuevaCama.codigo.trim() || !this.nuevaCama.nombre.trim() || !this.nuevaCama.sedeId) {
      this.errorMessage.set('Todos los campos son obligatorios.');
      return;
    }

    this.isSaving.set(true);
    const editId = this.editingCamaId();

    if (editId) {
      this.sedeService.updateAreaClinica(editId, {
        id: editId,
        sedeId: this.nuevaCama.sedeId,
        codigo: this.nuevaCama.codigo.trim().toUpperCase(),
        nombre: this.nuevaCama.nombre.trim(),
        activo: true,
        esAreaAdmision: this.nuevaCama.esAreaAdmision
      }).subscribe({
        next: () => {
          this.isSaving.set(false);
          this.cerrarModalCama();
          this.showSuccess('Cama / habitación actualizada exitosamente.');
          this.cargarDatos();
        },
        error: (err) => {
          console.error('[HOSPITALIZACION] Error al actualizar cama:', err);
          this.errorMessage.set(err.error?.Error || err.error?.error || err.error?.message || 'Error al actualizar la cama.');
          this.isSaving.set(false);
        }
      });
      return;
    }

    const payload = {
      sedeId: this.nuevaCama.sedeId,
      codigo: this.nuevaCama.codigo.trim().toUpperCase(),
      nombre: this.nuevaCama.nombre.trim(),
      esAreaAdmision: this.nuevaCama.esAreaAdmision,
      clasificacionId: '60000000-0000-0000-0000-000000000001'
    };

    this.sedeService.crearCama(payload).subscribe({
      next: () => {
        this.isSaving.set(false);
        this.cerrarModalCama();
        this.nuevaCama.codigo = '';
        this.nuevaCama.nombre = '';
        this.showSuccess('Cama registrada exitosamente en el sistema.');
        this.cargarDatos(); // Recargar listado
      },
      error: (err) => {
        console.error('[HOSPITALIZACION] Error al crear cama:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || err.error?.message || 'Error al guardar la nueva cama.');
        this.isSaving.set(false);
      }
    });
  }

  public solicitarDeshabilitarHabitacion(cama: any) {
    const id = cama?.camaId || cama?.id;
    if (!id) return;
    if (cama.estado !== 'Disponible') {
      this.errorMessage.set('No se puede deshabilitar una habitación ocupada o retenida por un paciente.');
      return;
    }
    this.errorMessage.set(null);
    this.confirmarDeshabilitarHabitacionId.set(id);
  }

  public cancelarDeshabilitarHabitacion() {
    this.confirmarDeshabilitarHabitacionId.set(null);
  }

  public deshabilitarHabitacion(cama: any) {
    const id = cama?.camaId || cama?.id;
    if (!id || this.confirmarDeshabilitarHabitacionId() !== id) return;
    if (cama.estado !== 'Disponible') {
      this.confirmarDeshabilitarHabitacionId.set(null);
      this.errorMessage.set('No se puede deshabilitar una habitación ocupada o retenida por un paciente.');
      return;
    }

    this.sedeService.deleteAreaClinica(id).subscribe({
      next: () => {
        this.confirmarDeshabilitarHabitacionId.set(null);
        this.showSuccess(`Habitación "${cama.nombre || cama.codigo}" deshabilitada. El registro y su historial se conservaron.`);
        this.cargarDatos();
      },
      error: (err) => {
        this.confirmarDeshabilitarHabitacionId.set(null);
        console.error('[HOSPITALIZACION] Error al deshabilitar habitación:', err);
        this.errorMessage.set(err.error?.message || err.error?.Message || 'No se pudo deshabilitar la habitación.');
      }
    });
  }

  public habilitarHabitacion(habitacion: any) {
    const id = habitacion?.id || habitacion?.camaId;
    if (!id) return;

    this.sedeService.activarAreaClinica(id).subscribe({
      next: () => {
        this.showSuccess(`Habitación "${habitacion.nombre || habitacion.codigo}" habilitada correctamente.`);
        this.cargarDatos();
      },
      error: (err) => {
        console.error('[HOSPITALIZACION] Error al habilitar habitación:', err);
        this.errorMessage.set(err.error?.message || err.error?.Message || 'No se pudo habilitar la habitación.');
      }
    });
  }

  // Métodos para Quirófanos
  public abrirModalCrearQuirofano() {
    this.editingQuirofanoId.set(null);
    this.nuevoQuirofano = { codigo: '', nombre: '' };
    this.showCreateQuirofanoModal.set(true);
  }

  public abrirModalEditarQuirofano(q: any) {
    if (!q?.id) return;
    this.editingQuirofanoId.set(q.id);
    this.nuevoQuirofano = {
      codigo: q.codigo || '',
      nombre: q.nombre || ''
    };
    this.showCreateQuirofanoModal.set(true);
  }

  public cerrarModalCrearQuirofano() {
    this.showCreateQuirofanoModal.set(false);
    this.editingQuirofanoId.set(null);
    this.nuevoQuirofano = { codigo: '', nombre: '' };
  }

  public anexarQuirofano() {
    this.errorMessage.set(null);
    const cod = this.nuevoQuirofano.codigo.trim().toUpperCase();
    const nom = this.nuevoQuirofano.nombre.trim();

    if (!cod || !nom) {
      this.errorMessage.set('El código y el nombre del quirófano son obligatorios.');
      return;
    }

    this.isSavingQuirofano.set(true);
    const editId = this.editingQuirofanoId();
    if (editId) {
      this.sedeService.updateAreaClinica(editId, {
        id: editId,
        codigo: cod,
        nombre: nom,
        activo: true
      }).subscribe({
        next: () => {
          this.isSavingQuirofano.set(false);
          this.cerrarModalCrearQuirofano();
          this.showSuccess(`Quirófano "${nom}" actualizado exitosamente.`);
          this.cargarQuirofanos(true);
        },
        error: (err) => {
          console.error('[HOSPITALIZACION] Error al actualizar quirófano:', err);
          this.errorMessage.set(err.error?.Error || err.error?.error || err.error?.message || 'Error al actualizar el quirófano.');
          this.isSavingQuirofano.set(false);
        }
      });
      return;
    }

    // Resolver ID de la Sede Cirugía
    const cirugiaSede = this.sedes().find(s => s.codigo === 'CIRUGIA' || (s.nombre || '').toLowerCase().includes('cirug'));
    const sedeId = cirugiaSede?.id || '10000000-0000-0000-0000-000000000005';

    this.sedeService.createAreaClinica({
      sedeId,
      codigo: cod,
      nombre: nom,
      clasificacionId: '60000000-0000-0000-0000-000000000002'
    }).subscribe({
      next: () => {
        this.isSavingQuirofano.set(false);
        this.cerrarModalCrearQuirofano();
        this.showSuccess(`Quirófano "${nom}" anexado exitosamente.`);
        this.cargarQuirofanos(true);
      },
      error: (err) => {
        console.error('[HOSPITALIZACION] Error al anexar quirófano:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || err.error?.message || 'Error al anexar el quirófano.');
        this.isSavingQuirofano.set(false);
      }
    });
  }

  public eliminarQuirofano(id: string, nombre: string) {
    if (confirm(`¿Está seguro de eliminar o desactivar el quirófano "${nombre}"?`)) {
      this.sedeService.deleteAreaClinica(id).subscribe({
        next: () => {
          this.showSuccess(`Quirófano "${nombre}" eliminado/desactivado.`);
          this.cargarQuirofanos();
        },
        error: (err) => {
          console.error('[HOSPITALIZACION] Error al eliminar quirófano:', err);
          this.errorMessage.set(err.error?.message || 'Error al eliminar el quirófano.');
        }
      });
    }
  }

  private showSuccess(msg: string) {
    this.actionMessage.set(msg);
    setTimeout(() => this.actionMessage.set(null), 5000);
  }

  public abrirModalAbono(cama: any) {
    if (cama.pacienteCedula) {
      this.router.navigate(['/admision/cierre-cuenta/Hospitalizacion'], {
        queryParams: { cedula: cama.pacienteCedula, tab: 'abonos' }
      });
    } else {
      this.errorMessage.set('La cama no tiene un paciente o cédula asociada.');
      setTimeout(() => this.errorMessage.set(null), 4000);
    }
  }

  public imprimirConstanciaAltaVoluntaria() {
    this.actionMessage.set('En desarrollo: Formato de constancia de Alta Voluntaria pendiente por definir');
    setTimeout(() => this.actionMessage.set(null), 5000);
  }
}
