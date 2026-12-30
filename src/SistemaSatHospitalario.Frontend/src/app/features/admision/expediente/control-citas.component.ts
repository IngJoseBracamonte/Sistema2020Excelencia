import { Component, ChangeDetectionStrategy, inject, signal, computed, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { 
  LucideAngularModule, 
  Calendar, 
  Search, 
  RefreshCcw, 
  Check, 
  X, 
  ChevronRight, 
  Info,
  DollarSign,
  User,
  ShieldCheck,
  LayoutGrid,
  List,
  Eye,
  MessageSquare,
  FileSpreadsheet,
  AlertCircle
} from 'lucide-angular';
import { ExpedienteService, ControlCitaRow } from '../../../core/services/expediente.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { triggerFileDownload } from '../../../core/utils/file-download.util';
import { ServerTimeService, toLocalDateInputValue } from '../../../core/services/server-time.service';

@Component({
  selector: 'app-control-citas',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './control-citas.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ControlCitasComponent implements OnInit {
  readonly icons = {
    Calendar,
    Search,
    RefreshCcw,
    Check,
    X,
    ChevronRight,
    Info,
    DollarSign,
    User,
    ShieldCheck,
    LayoutGrid,
    List,
    Eye,
    MessageSquare,
    FileSpreadsheet,
    AlertCircle
  };

  private readonly expedienteService = inject(ExpedienteService);
  private readonly catalogLookup = inject(CatalogLookupService);
  private readonly router = inject(Router);
  private readonly serverTimeService = inject(ServerTimeService);

  // Signals
  public records = signal<ControlCitaRow[]>([]);
  public dateFilter = signal<string>(toLocalDateInputValue());
  public searchTerm = signal<string>('');
  public isLoading = signal<boolean>(false);
  public isExporting = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);
  public pendingAction = signal<{ type: 'atender' | 'cancelar'; id: string; paciente: string; honorario?: number } | null>(null);
  public whatsappModal = signal<{ doc: { name: string; citas: ControlCitaRow[] }; telefono: string } | null>(null);
  public whatsappModalError = signal<string | null>(null);
  
  // View mode: 'grouped' (Specialty -> Doctor) or 'flat' (Single list / By Doctor)
  public viewMode = signal<'grouped' | 'flat'>('grouped');

  public filteredRecords = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    if (!term) return this.records();
    return this.records().filter(r =>
      r.pacienteNombre.toLowerCase().includes(term) ||
      r.pacienteCedula.toLowerCase().includes(term) ||
      r.medico.toLowerCase().includes(term) ||
      r.especialidad.toLowerCase().includes(term) ||
      (r.servicioDescripcion || '').toLowerCase().includes(term)
    );
  });

  // Computed data for grouping
  public groupedRecords = computed(() => {
    const data = this.filteredRecords();
    if (this.viewMode() === 'flat') return [];

    const groups: { specialty: string, doctors: { name: string, citas: ControlCitaRow[] }[] }[] = [];

    data.forEach(item => {
      let specGroup = groups.find(g => g.specialty === item.especialidad);
      if (!specGroup) {
        specGroup = { specialty: item.especialidad, doctors: [] };
        groups.push(specGroup);
      }

      let docGroup = specGroup.doctors.find(d => d.name === item.medico);
      if (!docGroup) {
        docGroup = { name: item.medico, citas: [] };
        specGroup.doctors.push(docGroup);
      }

      docGroup.citas.push(item);
    });

    return groups;
  });

  ngOnInit() {
    this.serverTimeService.getServerDate().subscribe(serverDate => {
      this.dateFilter.set(serverDate);
      this.refresh();
    });
    // 3FN: cargar catálogo de estados de cita para filtros
    this.catalogLookup.loadEstadosCita().subscribe();
  }

  refresh() {
    this.errorMessage.set(null);
    this.isLoading.set(true);
    this.expedienteService.getControlCitas(this.dateFilter()).subscribe({
      next: (res) => {
        this.records.set(res);
        this.isLoading.set(false);
      },
      error: () => {
        this.errorMessage.set('Error al cargar el control de citas.');
        this.isLoading.set(false);
      }
    });
  }

  getDisplayDateFilter(): string {
    const parts = this.dateFilter().split('-');
    return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : this.dateFilter();
  }

  /**
   * CitaMedica.HoraPautada es una hora de pared del servidor y viaja sin conversión.
   * Leer HH:mm desde el texto evita que DatePipe aplique la zona horaria del navegador.
   */
  formatServerWallClockTime(value: string | Date | null | undefined): string {
    if (!value) return '--:--';

    if (typeof value === 'string') {
      const match = value.match(/(?:T|\s)(\d{2}):(\d{2})/) ?? value.match(/^(\d{2}):(\d{2})$/);
      return match ? `${match[1]}:${match[2]}` : '--:--';
    }

    const hours = String(value.getHours()).padStart(2, '0');
    const minutes = String(value.getMinutes()).padStart(2, '0');
    return `${hours}:${minutes}`;
  }



  exportarExcel() {
    this.errorMessage.set(null);
    this.isExporting.set(true);
    const date = this.dateFilter();
    this.expedienteService.exportControlCitasExcel(date).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Control_Citas_${date || 'hoy'}.xlsx`);
        this.isExporting.set(false);
      },
      error: () => {
        this.errorMessage.set('Error al exportar el reporte de citas en Excel.');
        this.isExporting.set(false);
      }
    });
  }

  public getHonorario(row: ControlCitaRow): number {
    return row.montoHonorario !== undefined && row.montoHonorario !== null
      ? row.montoHonorario
      : row.montoUSD;
  }

  markAtendida(id: string, paciente: string, honorario?: number) {
    this.errorMessage.set(null);
    this.pendingAction.set({ type: 'atender', id, paciente, honorario });
  }

  cancelCita(id: string, paciente: string, honorario?: number) {
    this.errorMessage.set(null);
    this.pendingAction.set({ type: 'cancelar', id, paciente, honorario });
  }

  confirmarAccionCita() {
    const action = this.pendingAction();
    if (!action) return;
    this.errorMessage.set(null);
    const obs = action.type === 'atender'
      ? this.expedienteService.markAtendida(action.id)
      : this.expedienteService.cancelCita(action.id);
    obs.subscribe({
      next: () => {
        this.pendingAction.set(null);
        this.actionMessage.set(
          action.type === 'atender'
            ? `Cita de ${action.paciente} marcada como ATENDIDA.`
            : `Cita de ${action.paciente} cancelada correctamente.`
        );
        this.refresh();
      },
      error: (err) => {
        this.pendingAction.set(null);
        this.errorMessage.set(err?.error?.message || 'No se pudo actualizar el estado de la cita.');
      }
    });
  }

  verFacturacion(cedula: string) {
    this.router.navigate(['/expediente-facturacion'], { queryParams: { searchTerm: cedula } });
  }

  enviarWhatsapp(doc: { name: string, citas: ControlCitaRow[] }) {
    if (!doc.citas || doc.citas.length === 0) return;
    this.errorMessage.set(null);
    const estados = this.catalogLookup.estadosCita();
    const codigoCancelada = estados.find(e => e.codigo === 'CANCELADA')?.nombre ?? 'Cancelada';
    const citasActivas = doc.citas.filter(c => c.estado !== codigoCancelada && c.estado !== 'Cancelado');
    if (citasActivas.length === 0) {
      this.errorMessage.set('No hay pacientes activos hoy para enviar en la lista.');
      return;
    }

    const medicoTel = doc.citas.find(c => c.medicoTelefono)?.medicoTelefono || '';
    this.whatsappModalError.set(null);
    this.whatsappModal.set({ doc, telefono: medicoTel });
  }

  actualizarWhatsappTelefono(telefono: string) {
    const current = this.whatsappModal();
    if (current) {
      this.whatsappModal.set({ ...current, telefono });
    }
  }

  confirmarWhatsapp() {
    const modal = this.whatsappModal();
    if (!modal) return;
    const telefonoFormateado = modal.telefono.replace(/\D/g, '');
    if (!telefonoFormateado) {
      this.whatsappModalError.set('Debe ingresar un número de teléfono válido (ej: 584121234567).');
      return;
    }

    // 3FN: usar código del catálogo (fallback a texto legacy si el catálogo no cargó)
    const estados = this.catalogLookup.estadosCita();
    const codigoCancelada = estados.find(e => e.codigo === 'CANCELADA')?.nombre ?? 'Cancelada';
    const citasActivas = modal.doc.citas.filter(c => c.estado !== codigoCancelada && c.estado !== 'Cancelado');
    if (citasActivas.length === 0) {
      this.whatsappModal.set(null);
      this.errorMessage.set('No hay pacientes activos hoy para enviar en la lista.');
      return;
    }

    const dateStr = this.dateFilter();
    let formattedDate = dateStr;
    const parts = dateStr ? dateStr.split('-') : [];
    if (parts.length === 3) {
      formattedDate = `${parts[2]}/${parts[1]}/${parts[0]}`;
    }

    let mensaje = `Saludos Cordiales. Constancia de pacientes para el Dr(a). ${modal.doc.name} el día ${formattedDate}:\n\n`;
    
    let globalIdx = 1;
    const serviciosAsignados: string[] = [];
    const consultas: string[] = [];
    const hospitalizacion: string[] = [];
    const observacion: string[] = [];
    const procedimientosQuirurgicos: string[] = [];

    citasActivas.forEach((c) => {
      const tipo = (c.tipoIngreso || 'Particular')
        .normalize('NFD')
        .replace(/[\u0300-\u036f]/g, '')
        .trim()
        .toLowerCase();
      const valHonorario = this.getHonorario(c);
      const honorario = `$${valHonorario.toFixed(2)}`;

      if (c.esServicioAsignado) {
        serviciosAsignados.push(`{IDX}. ${c.pacienteNombre} • ${c.servicioDescripcion || 'Servicio asignado'} (${honorario})`);
        return;
      }

      // Determinamos habitación/box de forma consistente y determinista
      const seed = c.pacienteCedula.split('').reduce((sum, char) => sum + (char.codePointAt(0) ?? 0), 0) || 0;
      const roomNum = 100 + (seed % 15);
      const roomLet = String.fromCodePoint(65 + (seed % 3));
      
      if (c.esProcedimientoQuirurgico || tipo.includes('cirugia') || tipo.includes('quirurg')) {
        procedimientosQuirurgicos.push(`{IDX}. ${c.pacienteNombre} (${honorario})`);
      } else if (tipo.includes('hospitalizacion') || tipo.includes('hospitalizado')) {
        hospitalizacion.push(`{IDX}. ${c.pacienteNombre} (${honorario}) • Hab. ${roomNum}${roomLet}`);
      } else if (tipo.includes('emergencia') || tipo.includes('observacion')) {
        observacion.push(`{IDX}. ${c.pacienteNombre} (${honorario}) • Box ${roomNum}${roomLet}`);
      } else {
        consultas.push(`{IDX}. ${c.pacienteNombre} (${honorario})`);
      }
    });

    if (serviciosAsignados.length > 0) {
      mensaje += `*Servicios / Procedimientos Asignados*\n`;
      serviciosAsignados.forEach(line => {
        mensaje += `${line.replace('{IDX}', globalIdx.toString())}\n`;
        globalIdx++;
      });
      mensaje += `\n`;
    }

    if (consultas.length > 0) {
      mensaje += `*Área de Consultas Privadas*\n`;
      consultas.forEach(line => {
        mensaje += `${line.replace('{IDX}', globalIdx.toString())}\n`;
        globalIdx++;
      });
      mensaje += `\n`;
    }

    if (hospitalizacion.length > 0) {
      mensaje += `*Área de Hospitalización*\n`;
      hospitalizacion.forEach(line => {
        mensaje += `${line.replace('{IDX}', globalIdx.toString())}\n`;
        globalIdx++;
      });
      mensaje += `\n`;
    }

    if (procedimientosQuirurgicos.length > 0) {
      mensaje += `*Procedimientos Quirúrgicos*\n`;
      procedimientosQuirurgicos.forEach(line => {
        mensaje += `${line.replace('{IDX}', globalIdx.toString())}\n`;
        globalIdx++;
      });
      mensaje += `\n`;
    }

    if (observacion.length > 0) {
      mensaje += `*Área de Observación*\n`;
      observacion.forEach(line => {
        mensaje += `${line.replace('{IDX}', globalIdx.toString())}\n`;
        globalIdx++;
      });
      mensaje += `\n`;
    }

    const url = `https://web.whatsapp.com/send/?phone=${telefonoFormateado}&text=${encodeURIComponent(mensaje)}`;
    window.open(url, '_blank');
    this.whatsappModal.set(null);
  }
}
