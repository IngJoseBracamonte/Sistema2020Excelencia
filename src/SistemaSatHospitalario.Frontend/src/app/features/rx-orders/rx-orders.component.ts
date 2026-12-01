import { Component, inject, OnInit, computed, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { HttpClient, HttpParams } from '@angular/common/http';
import { AuthService } from '../../core/services/auth.service';
import { SignalrService } from '../../core/services/signalr.service';
import { PatientService } from '../../core/services/patient.service';
import { environment } from '../../../environments/environment';
import { triggerFileDownload } from '../../core/utils/file-download.util';
import { 
  LucideAngularModule, 
  Search, 
  RefreshCcw, 
  Check, 
  X, 
  ChevronRight, 
  ChevronDown, 
  AlertCircle,
  Info,
  Calendar,
  User,
  Plus,
  Stethoscope,
  LogOut,
  Activity,
  FileText,
  FileSpreadsheet
} from 'lucide-angular';

@Component({
  selector: 'app-rx-orders',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, RouterLink],
  templateUrl: './rx-orders.component.html'
})
export class RxOrdersComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly signalRService = inject(SignalrService);
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly patientService = inject(PatientService);

  readonly icons = {
    Search,
    RefreshCcw,
    Check,
    X,
    ChevronRight,
    ChevronDown,
    AlertCircle,
    Info,
    Calendar,
    User,
    Plus,
    Stethoscope,
    LogOut,
    Activity,
    FileText,
    FileSpreadsheet
  };

  // Buffer local para manejar persistencia + live updates
  private localTickets = signal<any[]>([]);

  // Estado de guardado de informes
  public isSavingInforme: { [key: number]: boolean } = {};

  // Filtros
  public searchTerm = signal<string>('');
  public filterAudit = signal<string>('Pendiente'); // Pendiente, Procesada, Anulado
  public filterTipoServicio = signal<string>('TODOS'); // TODOS, RX, TOMO
  public startDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public endDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public isLoading = signal<boolean>(false);
  public isExportingExcel = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);

  // Acordeón de filas
  public expandedRows = signal<Set<number>>(new Set<number>());

  // Modal de Orden Directa
  public showDirectModal = signal<boolean>(false);
  public patientSearchTerm = signal<string>('');
  public patientsFound = signal<any[]>([]);
  public selectedPatient = signal<any>(null);
  public newStudyText = signal<string>('');
  public studiesList = signal<string[]>([]);
  public isSavingDirect = signal<boolean>(false);

  // Catalog and Autocomplete for Direct Orders
  public servicesCatalog = signal<any[]>([]);
  public filteredServices = signal<any[]>([]);

  // Processing modal / Doctor Assignment
  public showProcessModal = signal<boolean>(false);
  public medicosImagenologos = signal<any[]>([]);
  public selectedMedicoIdForProcess = signal<string>('');
  public orderIdBeingProcessed = signal<number | null>(null);

  /**
   * Senior Imaging Strategy (V16.2):
   * Differentiates station identity based on the current URL path.
   */
  public isTomoRoute = computed(() => this.route.snapshot.url[0]?.path === 'tomo-orders');



  // Combinamos los tickets de SignalR (si el filtro es Pendiente) con los de la base de datos
  public incomingTickets = computed(() => {
    const local = this.localTickets();
    const localById = new Map(local.map(item => [item.orderId, item]));
    const live = this.signalRService.incomingTickets().map(t => {
      const base = localById.get(t.orderId ?? (t as any).id);
      return this.normalizeOrder(base ? { ...base, ...t } : t);
    });
    const isTomo = this.isTomoRoute();
    const currentFilter = this.filterAudit();

    let combined: any[] = [];
    if (currentFilter === 'Pendiente') {
      combined = [...live, ...local];
    } else {
      combined = [...local];
    }

    const typeTarget = isTomo ? 'TOMO' : 'RX';
    
    // Mapear filtro a estados de base de datos
    let statusTarget = 'Pendiente';
    if (currentFilter === 'Procesada') statusTarget = 'Procesado';
    else if (currentFilter === 'Anulado') statusTarget = 'Anulado';

    // Filtrar por tipo de servicio y estado respetando la clasificación medica estricta
    const selectedCategory = this.filterTipoServicio();
    let filtered = combined.filter(t => t.status === statusTarget);
    
    if (selectedCategory !== 'TODOS') {
      filtered = filtered.filter(t => t.tipoServicio === selectedCategory);
    } else {
      filtered = filtered.filter(t => t.tipoServicio === typeTarget);
    }

    // Búsqueda en el cliente si es en vivo (para historial se hace en server, pero por seguridad aplicamos aquí también)
    const term = this.searchTerm().toLowerCase().trim();
    if (term) {
      filtered = filtered.filter(t => 
        t.patientName.toLowerCase().includes(term) || 
        (t.patientCedula?.toLowerCase().includes(term)) ||
        t.servicioNombre.toLowerCase().includes(term) || 
        t.orderId.toString().includes(term)
      );
    }

    // Eliminar duplicados por orderId
    return filtered.filter((v, i, a) => a.findIndex(t => t.orderId === v.orderId) === i);
  });

  public stationName = computed(() => {
    return this.isTomoRoute() ? 'Tomografía' : 'RX';
  });

  public stationColor = computed(() => {
    return this.isTomoRoute() ? 'sky' : 'rose';
  });

  ngOnInit(): void {
    const token = this.authService.getToken() || '';
    const role = this.authService.currentUser()?.role || '';
    
    // 1. Iniciar conexión SignalR
    this.signalRService.startConnection(token, role);

    // 2. Cargar datos iniciales
    this.refresh();

    // 3. Cargar médicos especialista de Imagenología
    this.http.get<any[]>(`${environment.apiUrl}/api/Medicos`).subscribe({
      next: (medicos) => {
        const active = (medicos || []).filter(m => m.activo);
        const filtered = active.filter(m => {
          const esp = (m.especialidad || '').toUpperCase();
          return esp.includes('IMAGEN') || esp.includes('RADIO') || esp.includes('RX') || esp.includes('TOMO');
        });
        this.medicosImagenologos.set(filtered.length > 0 ? filtered : active);
      },
      error: (err) => console.error('[IMAGING] Error loading medicos:', err)
    });
  }

  public refresh(): void {
    this.isLoading.set(true);
    const type = this.isTomoRoute() ? 'TOMO' : 'RX';
    
    let statusTarget = 'Pendiente';
    if (this.filterAudit() === 'Procesada') statusTarget = 'Procesado';
    else if (this.filterAudit() === 'Anulado') statusTarget = 'Anulado';

    const params: any = {
      type: type,
      status: statusTarget,
      startDate: this.startDate(),
      endDate: this.endDate()
    };

    if (this.searchTerm().trim()) {
      params.search = this.searchTerm().trim();
    }

    this.http.get<any[]>(`${environment.apiUrl}/api/Imaging/history`, { params })
      .subscribe({
        next: (orders) => {
          const mapped = orders.map(o => this.normalizeOrder(o));
          this.localTickets.set(mapped);
          if (statusTarget === 'Pendiente' && typeof this.signalRService.incomingTickets?.update === 'function') {
            const refreshedIds = new Set(mapped.map(m => m.orderId));
            this.signalRService.incomingTickets.update(tickets => tickets.filter(t => !refreshedIds.has(t.orderId)));
          }
          this.isLoading.set(false);
        },
        error: (err) => {
          console.error('[IMAGING] Error cargando órdenes:', err);
          this.isLoading.set(false);
        }
      });
  }

  private normalizeStatus(rawStatus: any): string {
    if (rawStatus === 0 || rawStatus === '0') return 'Pendiente';
    if (rawStatus === 1 || rawStatus === '1' || rawStatus === 'Procesada') return 'Procesado';
    if (rawStatus === 2 || rawStatus === '2') return 'Anulado';
    return rawStatus ?? 'Pendiente';
  }

  private normalizeOrder(o: any): any {
    const informeText = o.informe ?? o.Informe;
    const linkInforme = o.linkInforme ?? o.LinkInforme;
    const requiereInforme = Boolean(
      o.requiereInforme ?? o.RequiereInforme ?? Boolean(informeText?.trim() || linkInforme?.trim())
    );

    return {
      orderId: o.orderId ?? o.id,
      status: this.normalizeStatus(o.status ?? o.estado),
      patientName: o.patientName ?? o.pacienteNombre,
      patientCedula: o.patientCedula ?? o.pacienteCedula,
      servicioNombre: o.servicioNombre ?? o.estudio,
      tipoServicio: o.tipoServicio ?? o.TipoServicio,
      fechaCreacion: o.fechaCreacion ?? o.FechaCreacion,
      procesadoPor: o.procesadoPor ?? o.ProcesadoPor,
      fechaProcesado: o.fechaProcesado ?? o.FechaProcesado,
      esDirecta: o.esDirecta ?? o.EsDirecta ?? false,
      requiereValidacion: o.requiereValidacion ?? o.RequiereValidacion ?? false,
      validada: o.validada ?? o.Validada ?? false,
      validadorPor: o.validadorPor ?? o.ValidadorPor,
      fechaValidacion: o.fechaValidacion ?? o.FechaValidacion,
      medicoSolicitanteId: o.medicoSolicitanteId ?? o.MedicoSolicitanteId,
      medicoSolicitanteNombre: o.medicoSolicitanteNombre ?? o.MedicoSolicitanteNombre,
      medicoInterpreteId: o.medicoInterpreteId ?? o.MedicoInterpreteId,
      pacienteId: o.pacienteId ?? o.PacienteId,
      requiereInforme,
      linkInforme,
      observacionesMedico: o.observacionesMedico ?? o.ObservacionesMedico,
      informe: informeText,
      tempInforme: informeText || ''
    };
  }

  public toggleRow(id: number): void {
    const next = new Set(this.expandedRows());
    if (next.has(id)) next.delete(id);
    else next.add(id);
    this.expandedRows.set(next);
  }

  public isExpanded(id: number): boolean {
    return this.expandedRows().has(id);
  }

  public onFilterChange(newVal: string): void {
    this.filterAudit.set(newVal);
    this.refresh();
  }

  public onProcesarClick(order: any): void {
    if (!order.requiereInforme && !order.informe?.trim()) {
      this.procesarOrdenDirectamente(order.orderId);
    } else {
      this.openProcessModal(order.orderId, order.medicoInterpreteId);
    }
  }

  public procesarOrdenDirectamente(id: number): void {
    this.isLoading.set(true);
    const url = `${environment.apiUrl}/api/Imaging/${id}/complete`;
    this.http.post(url, {})
      .subscribe({
        next: () => {
          this.actionMessage.set('Estudio procesado correctamente sin Imagenólogo.');
          this.localTickets.update(tickets => tickets.filter(t => t.orderId !== id));
          this.signalRService.incomingTickets.update(tickets => tickets.filter(t => t.orderId !== id));
          this.refresh();
          setTimeout(() => this.actionMessage.set(null), 5000);
        },
        error: (err) => {
          alert('Error al procesar la orden: ' + err.message);
          this.isLoading.set(false);
        }
      });
  }

  public openProcessModal(id: number, preselectedMedicoId?: string): void {
    this.orderIdBeingProcessed.set(id);
    this.selectedMedicoIdForProcess.set(preselectedMedicoId || '');
    this.showProcessModal.set(true);
  }

  public closeProcessModal(): void {
    this.showProcessModal.set(false);
    this.orderIdBeingProcessed.set(null);
  }

  public submitProceso(): void {
    const id = this.orderIdBeingProcessed();
    if (!id) return;

    this.isLoading.set(true);
    const medicoId = this.selectedMedicoIdForProcess();
    const url = `${environment.apiUrl}/api/Imaging/${id}/complete` + (medicoId ? `?medicoId=${medicoId}` : '');

    this.http.post(url, {})
      .subscribe({
        next: () => {
          this.actionMessage.set('Estudio procesado e Imagenólogo asignado correctamente.');
          this.localTickets.update(tickets => tickets.filter(t => t.orderId !== id));
          this.signalRService.incomingTickets.update(tickets => tickets.filter(t => t.orderId !== id));
          this.closeProcessModal();
          this.refresh();
          setTimeout(() => this.actionMessage.set(null), 5000);
        },
        error: (err) => {
          alert('Error al procesar la orden: ' + err.message);
          this.isLoading.set(false);
        }
      });
  }

  anularOrden(id: number): void {
    if (confirm('¿Está seguro de que desea anular esta orden?')) {
      this.isLoading.set(true);
      this.http.post(`${environment.apiUrl}/api/Imaging/${id}/cancel`, {})
        .subscribe({
          next: () => {
            this.actionMessage.set('Orden anulada exitosamente.');
            this.localTickets.update(tickets => tickets.filter(t => t.orderId !== id));
            this.signalRService.incomingTickets.update(tickets => tickets.filter(t => t.orderId !== id));
            this.refresh();
            setTimeout(() => this.actionMessage.set(null), 5000);
          },
          error: (err) => {
            alert('Error al anular la orden: ' + (err.error?.Message || err.message));
            this.isLoading.set(false);
          }
        });
    }
  }

  // Búsqueda de pacientes para modal de orden directa
  public onPatientSearchChange(term: string): void {
    this.patientSearchTerm.set(term);
    if (term.trim().length >= 3) {
      this.patientService.searchPatients(term).subscribe({
        next: (res) => this.patientsFound.set(res),
        error: (err) => console.error('[IMAGING] Error al buscar paciente:', err)
      });
    } else {
      this.patientsFound.set([]);
    }
  }

  public selectPatient(p: any): void {
    this.selectedPatient.set(p);
    this.patientSearchTerm.set(`${p.nombre} ${p.apellidos || ''}`.trim());
    this.patientsFound.set([]);
  }

  public addStudy(): void {
    const text = this.newStudyText().trim().toUpperCase();
    if (text) {
      this.studiesList.update(list => [...list, text]);
      this.newStudyText.set('');
    }
  }

  public removeStudy(index: number): void {
    this.studiesList.update(list => list.filter((_, i) => i !== index));
  }

  public openDirectOrderModal(): void {
    this.resetDirectForm();
    this.showDirectModal.set(true);

    const type = this.isTomoRoute() ? 'TOMO' : 'RX';
    this.http.get<any[]>(`${environment.apiUrl}/api/Imaging/services?type=${type}`).subscribe({
      next: (services) => this.servicesCatalog.set(services),
      error: (err) => console.error('[IMAGING] Error loading services:', err)
    });
  }

  public closeDirectOrderModal(): void {
    this.showDirectModal.set(false);
    this.filteredServices.set([]);
  }

  public onStudyTextChange(val: string): void {
    this.newStudyText.set(val);
    const term = val.trim().toLowerCase();
    if (term.length >= 1) {
      const filtered = this.servicesCatalog().filter(s => 
        (s.descripcion || '').toLowerCase().includes(term) || 
        (s.codigo || '').toLowerCase().includes(term)
      );
      this.filteredServices.set(filtered);
    } else {
      this.filteredServices.set([]);
    }
  }

  public selectCatalogService(service: any): void {
    const text = (service?.descripcion || '').toUpperCase();
    if (text && !this.studiesList().includes(text)) {
      this.studiesList.update(list => [...list, text]);
    }
    this.newStudyText.set('');
    this.filteredServices.set([]);
  }

  public submitDirectOrder(): void {
    if (!this.selectedPatient() || this.studiesList().length === 0) {
      alert('Debe seleccionar un paciente y agregar al menos un estudio.');
      return;
    }

    this.isSavingDirect.set(true);
    const type = this.isTomoRoute() ? 'TOMO' : 'RX';

    const payload = {
      pacienteId: this.selectedPatient().id,
      pacienteNombre: `${this.selectedPatient().nombre} ${this.selectedPatient().apellidos || ''}`.trim(),
      estudios: this.studiesList(),
      tipoServicio: type
    };

    this.http.post(`${environment.apiUrl}/api/Imaging/direct`, payload)
      .subscribe({
        next: () => {
          this.actionMessage.set('Ordenes directas creadas con éxito. Pendientes de validación administrativa.');
          this.showDirectModal.set(false);
          this.resetDirectForm();
          this.refresh();
          setTimeout(() => this.actionMessage.set(null), 6000);
        },
        error: (err) => {
          alert('Error al crear orden directa: ' + (err.error?.Message || err.message));
          this.isSavingDirect.set(false);
        }
      });
  }

  private resetDirectForm(): void {
    this.selectedPatient.set(null);
    this.patientSearchTerm.set('');
    this.patientsFound.set([]);
    this.newStudyText.set('');
    this.studiesList.set([]);
    this.isSavingDirect.set(false);
  }

  public guardarInforme(order: any): void {
    const id = order.orderId;
    this.isSavingInforme[id] = true;
    this.http.post(`${environment.apiUrl}/api/Imaging/${id}/informe`, { informe: order.tempInforme })
      .subscribe({
        next: () => {
          order.informe = order.tempInforme;
          this.actionMessage.set('Informe guardado correctamente.');
          this.isSavingInforme[id] = false;
          this.refresh();
          setTimeout(() => this.actionMessage.set(null), 5000);
        },
        error: (err) => {
          alert('Error al guardar el informe: ' + (err.error?.Message || err.message));
          this.isSavingInforme[id] = false;
        }
      });
  }

  exportarExcel(): void {
    this.errorMessage.set(null);
    this.isExportingExcel.set(true);

    const tipo = this.filterTipoServicio() !== 'TODOS'
      ? this.filterTipoServicio()
      : (this.isTomoRoute() ? 'TOMO' : 'RX');

    let params = new HttpParams().set('tipo', tipo);
    if (this.startDate()) params = params.set('startDate', this.startDate());
    if (this.endDate()) params = params.set('endDate', this.endDate());

    this.http.get(`${environment.apiUrl}/api/Reports/diagnostics`, { params, responseType: 'blob' }).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Reporte_Estudios_${tipo}_${new Date().toLocaleDateString('sv-SE')}.xlsx`);
        this.isExportingExcel.set(false);
      },
      error: () => {
        this.errorMessage.set('Error al exportar el reporte de estudios en Excel.');
        this.isExportingExcel.set(false);
      }
    });
  }

  logout(): void {
    this.authService.logout();
    this.signalRService.stopConnection();
  }
}
