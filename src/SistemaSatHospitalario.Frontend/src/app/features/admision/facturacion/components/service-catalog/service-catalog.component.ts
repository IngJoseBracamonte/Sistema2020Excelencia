import { Component, EventEmitter, Input, Output, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule } from 'lucide-angular';
import { BillingFacadeService } from '../../../../../core/services/billing-facade.service';
import { CurrencyBsPipe } from '../../../../../shared/pipes/currency-bs.pipe';
import { CatalogItem } from '../../../../../core/models/priced-item.model';

/**
 * ServiceCatalogComponent (Pachón Pro V7.0 - SOLID SRP)
 * Encapsula la búsqueda de servicios, selección de especialistas y catálogo.
 */
export interface ConsultaSelectionEvent {
  servicioId: string;
  guardarComoDefault: boolean;
}

@Component({
  selector: 'app-service-catalog',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, CurrencyBsPipe],
  templateUrl: './service-catalog.component.html'
})
export class ServiceCatalogComponent {
  public readonly billingFacade = inject(BillingFacadeService);

  // --- Inputs de Control UI ---
  @Input() isRxAssistant = false;
  @Input() suggestedServices: CatalogItem[] = [];
  @Input() isLoading = false;
  @Input() consultaComentario = '';

  // --- Outputs de Orquestación ---
  @Output() next = new EventEmitter<void>();
  @Output() agregarConsulta = new EventEmitter<ConsultaSelectionEvent>();
  @Output() consultaComentarioUpdated = new EventEmitter<string>();
  @Output() cargar = new EventEmitter<string>();

  // Selectores delegados al Facade (Signals con tipos explícitos)
  public especialidades = this.billingFacade.especialidades;
  public medicosFiltrados = this.billingFacade.medicosFiltrados;
  public serviciosFiltrados = this.billingFacade.serviciosFiltrados;
  public serviciosCargados = this.billingFacade.serviciosCargados;
  public tasaCambioDia = this.billingFacade.tasaCambioDia;

  // Getters/Setters para el Template (Binding Two-Way Manual)
  public get searchTerm(): string { return this.billingFacade.searchTermServicio(); }
  public set searchTerm(val: string) { this.billingFacade.searchTermServicio.set(val); }

  private _consultaServicioSeleccionadoId = '';
  public guardarConsultaComoDefault = true;

  public get selectedEsp(): string { return this.billingFacade.selectedEspecialidad() || ''; }
  public set selectedEsp(val: string) {
    this.billingFacade.selectedEspecialidad.set(val || null);
    this.billingFacade.selectedMedicoId.set(null);
    this._consultaServicioSeleccionadoId = '';
    this.guardarConsultaComoDefault = true;
  }

  public get selectedEspecialidadInfo(): any | undefined {
    return this.billingFacade.especialidadesFull()?.find((e: any) => e.nombre === this.selectedEsp);
  }

  public get servicioConsultaDefaultId(): string | null {
    return this.selectedEspecialidadInfo?.servicioConsultaDefaultId ?? this.selectedEspecialidadInfo?.ServicioConsultaDefaultId ?? null;
  }

  public get consultasActivas(): CatalogItem[] {
    return this.billingFacade.servicesCatalog().filter((s: CatalogItem) => s.isConsultation && s.activo !== false);
  }

  public get servicioConsultaDefault(): CatalogItem | undefined {
    const id = this.servicioConsultaDefaultId;
    return id ? this.consultasActivas.find(s => s.id.toLowerCase() === id.toLowerCase()) : undefined;
  }

  public get tieneConsultaDefault(): boolean { return !!this.servicioConsultaDefault; }

  public get consultaServicioSeleccionadoId(): string {
    if (this._consultaServicioSeleccionadoId) return this._consultaServicioSeleccionadoId;
    return this.servicioConsultaDefault?.id || '';
  }

  public set consultaServicioSeleccionadoId(value: string) { this._consultaServicioSeleccionadoId = value || ''; }

  public get consultaSeleccionada(): CatalogItem | undefined {
    return this.consultasActivas.find(s => s.id === this.consultaServicioSeleccionadoId);
  }

  public agregarConsultaSeleccionada(): void {
    if (!this.consultaServicioSeleccionadoId) return;
    this.agregarConsulta.emit({
      servicioId: this.consultaServicioSeleccionadoId,
      guardarComoDefault: !this.tieneConsultaDefault && this.guardarConsultaComoDefault
    });
  }

  public get selectedMedId(): string { return this.billingFacade.selectedMedicoId() || ''; }
  public set selectedMedId(val: string) { this.billingFacade.selectedMedicoId.set(val || null); }

  public get comentarioInput(): string { return this.consultaComentario; }
  public set comentarioInput(val: string) {
    this.consultaComentario = val;
    this.consultaComentarioUpdated.emit(val);
  }

  private normalizeString(str: string): string {
    return (str || '').normalize("NFD").replace(/[\u0300-\u036f]/g, "").toUpperCase().trim();
  }

  public seleccionarTipoConsulta(s: CatalogItem) {
    if (s.especialidadId) {
      const match = this.billingFacade.especialidadesFull()?.find(e => e.id === s.especialidadId);
      if (match) {
        this.selectedEsp = match.nombre;
        return;
      }
    }
    const exactMatch = this.especialidades().find((e: string) => e.toUpperCase() === (s?.descripcion || '').toUpperCase());
    if (exactMatch) {
      this.selectedEsp = exactMatch;
    }
  }

  public isSuggested(serviceId: string): boolean {
    return this.suggestedServices.some(s => s.id === serviceId);
  }

  public calculatePriceBs(item: CatalogItem): number {
    return item.getRawBs(this.tasaCambioDia());
  }
}
