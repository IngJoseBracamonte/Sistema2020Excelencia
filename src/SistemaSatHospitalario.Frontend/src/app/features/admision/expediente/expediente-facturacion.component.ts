import { Component, inject, signal, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';

import { 
  LucideAngularModule, 
  FileText, 
  Search, 
  RefreshCcw, 
  Check, 
  X, 
  ChevronRight, 
  Info,
  DollarSign,
  User,
  ShieldCheck,
  Calendar
} from 'lucide-angular';
import { ExpedienteService, ExpedienteFacturacionRow } from '../../../core/services/expediente.service';
import { FacturacionService } from '../../../core/services/facturacion.service';
import { TIPO_INGRESO } from '../../../core/constants/tipo-ingreso.constants';
import { openBlobInNewTab } from '../../../core/utils/file-download.util';
import { formatTelefonoVenezolano } from '../../../core/utils/compromiso-pdf.util';

@Component({
  selector: 'app-expediente-facturacion',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './expediente-facturacion.component.html'
})
export class ExpedienteFacturacionComponent implements OnInit {
  readonly icons = {
    FileText,
    Search,
    RefreshCcw,
    Check,
    X,
    ChevronRight,
    Info,
    DollarSign,
    User,
    ShieldCheck,
    Calendar
  };

  private readonly expedienteService = inject(ExpedienteService);
  private readonly facturacionService = inject(FacturacionService);

  // Signals
  public records = signal<ExpedienteFacturacionRow[]>([]);
  public searchTerm = signal<string>('');
  public startDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public endDate = signal<string>(new Date().toLocaleDateString('sv-SE'));
  public filterType = signal<string>('convenio');
  public soloCompromiso = signal<boolean>(false);
  public isLoading = signal<boolean>(false);
  public isGeneratingPdf = signal<boolean>(false);

  ngOnInit() {
    this.refresh();
  }

  refresh() {
    this.isLoading.set(true);
    this.expedienteService.getBillingReport(this.startDate(), this.endDate(), this.searchTerm(), this.filterType(), this.soloCompromiso()).subscribe({
      next: (res) => {
        this.records.set(res);
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
      }
    });
  }

  private calcularEdad(fechaNacimiento?: string): number {
    if (!fechaNacimiento) return 0;
    const today = new Date();
    const birth = new Date(fechaNacimiento);
    let age = today.getFullYear() - birth.getFullYear();
    const m = today.getMonth() - birth.getMonth();
    if (m < 0 || (m === 0 && today.getDate() < birth.getDate())) {
      age--;
    }
    return age;
  }

  private buildBaseDto(row: ExpedienteFacturacionRow) {
    return {
      cuentaPorCobrarId: row.cuentaPorCobrarId,
      nombreResponsable: row.pacienteNombre,
      relacionResponsable: 'Titular',
      cedulaResponsable: row.pacienteCedula,
      direccionResponsable: 'No especificada',
      telefonoResponsable: formatTelefonoVenezolano(undefined, row.pacienteTelefono),
      conceptos: row.estudio,
      nombrePaciente: row.pacienteNombre,
      edadPaciente: this.calcularEdad(row.fechaNacimiento),
      cedulaPaciente: row.pacienteCedula,
      direccionPaciente: 'No especificada',
      telefonoPaciente: formatTelefonoVenezolano(undefined, row.pacienteTelefono),
      montoTotal: row.montoUSD,
      diasLiquidar: 21,
      cuotas: 1,
      quienAutorizo: row.quienAutorizo || 'No especificado',
      doctorProcedimiento: row.doctorProcedimiento || 'No especificado',
      informacionAdicional: row.informacionAdicional || '',
      esPagoCompletado: row.metodoPago !== 'CRÉDITO' && row.metodoPago !== 'CREDITO',
      fechaCompromiso: row.fecha,
      fechaVencimiento: new Date(new Date(row.fecha).getTime() + (21 * 24 * 60 * 60 * 1000)).toISOString()
    };
  }

  private handlePdfResponse(pdf$: Observable<Blob>, errorMsg: string) {
    pdf$.subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGeneratingPdf.set(false);
      },
      error: (err) => {
        console.error(err);
        alert(errorMsg);
        this.isGeneratingPdf.set(false);
      }
    });
  }

  private withGarantias(cuentaPorCobrarId: string, action: (filteredItems: any[], totalItemsVal: number, descItemsVal: string) => void) {
    this.facturacionService.getGarantiasItems(cuentaPorCobrarId).subscribe({
      next: (items: any[]) => {
        const filteredItems = (items || []).filter((i: any) => i.descripcion && i.descripcion.trim() !== '');
        const totalItemsVal = filteredItems.reduce((acc: number, curr: any) => acc + (curr.valorEstimado || 0), 0) || 0;
        const descItemsVal = filteredItems.map((i: any) => i.descripcion).join(', ') || '';
        action(filteredItems, totalItemsVal, descItemsVal);
      },
      error: (err) => {
        console.error(err);
        this.isGeneratingPdf.set(false);
        alert('Error al cargar ítems de garantía');
      }
    });
  }

  reimprimirCompromiso(row: ExpedienteFacturacionRow) {
    const esSeguro = row.tipoIngreso === TIPO_INGRESO.SEGURO || 
      (row.seguroNombre && row.seguroNombre.toUpperCase() !== TIPO_INGRESO.PARTICULAR.toUpperCase());
    const esPdvsa = row.seguroNombre?.toUpperCase().includes('PDVSA');
    if (esSeguro || esPdvsa || !row.cuentaPorCobrarId) {
      this.reimprimirConformidad(row);
      return;
    }

    this.isGeneratingPdf.set(true);
    this.withGarantias(row.cuentaPorCobrarId, (filteredItems, totalItemsVal, descItemsVal) => {
      const dto = {
        ...this.buildBaseDto(row),
        anexarGarantia: filteredItems.length > 0,
        garantiasItems: filteredItems,
        montoGarantia: totalItemsVal,
        descripcionGarantia: descItemsVal,
        nombreFiador: '',
        cedulaFiador: '',
        telefonoFiador: '',
        direccionFiador: ''
      };
      this.handlePdfResponse(this.facturacionService.generarCompromisoPdf(dto), 'Error al generar compromiso de pago');
    });
  }

  reimprimirConformidad(row: ExpedienteFacturacionRow) {
    if (!row.cuentaPorCobrarId) return;
    this.isGeneratingPdf.set(true);
    const dto = this.buildBaseDto(row);
    this.handlePdfResponse(this.facturacionService.generarConformidadPdf(dto), 'Error al generar conformidad de servicios');
  }

  reimprimirGarantia(row: ExpedienteFacturacionRow) {
    if (!row.cuentaPorCobrarId) return;
    this.isGeneratingPdf.set(true);
    this.withGarantias(row.cuentaPorCobrarId, (filteredItems, totalItemsVal, descItemsVal) => {
      const dto = {
        ...this.buildBaseDto(row),
        garantiasItems: filteredItems,
        montoGarantia: totalItemsVal,
        descripcionGarantia: descItemsVal,
        nombreFiador: '',
        cedulaFiador: '',
        telefonoFiador: '',
        direccionFiador: ''
      };
      this.handlePdfResponse(this.facturacionService.generarGarantiaPdf(dto), 'Error al generar garantía de pago');
    });
  }
}
