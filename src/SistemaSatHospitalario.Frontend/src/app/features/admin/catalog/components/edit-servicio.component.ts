import { Component, signal, computed, input, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule, Package, Search, Plus, Trash2, X, Check,
  Stethoscope, Save, Loader2, Layers, FileText, UserCog, AlertCircle, FilePlus
} from 'lucide-angular';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CatalogItem } from '../../../../core/services/catalog.service';
import { CATALOG_EDITOR_TYPES, formatAndSanitizeCatalogItem } from '../models/catalog-edit.models';
import { CATALOG_SHARED_SECTIONS } from './shared';

type ServicioNature = 'SERVICIO_GENERAL' | 'CONSULTA' | 'LABORATORIO' | 'RX' | 'TOMOGRAFIA' | 'INSUMO' | 'INFORME' | 'PROCEDIMIENTO' | 'CIRUGIA';

@Component({
  selector: 'app-edit-servicio',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, ...CATALOG_SHARED_SECTIONS],
  templateUrl: './edit-servicio.component.html'
})
export class EditServicioComponent extends BaseCatalogEditComponent implements OnInit {
  protected readonly icons = {
    Package, Search, Plus, Trash2, X, Check,
    Stethoscope, Save, Loader2, Layers, FileText, UserCog, AlertCircle, FilePlus
  } as const;

  protected readonly catalogType = CATALOG_EDITOR_TYPES.SERVICIO;

  public readonly initialTipo = input<string | null>(null);

  // La intención se selecciona explícitamente; Servicio General es el valor predeterminado.
  public readonly naturalezaServicio = signal<ServicioNature>('SERVICIO_GENERAL');
  public readonly tipoServicioId = signal<number>(0);
  public readonly requiereInventario = signal<boolean>(false);
  private readonly naturalezaModificada = signal<boolean>(false);
  public readonly servicioInformeId = signal<string | null>(null);
  public readonly availableInformes = signal<CatalogItem[]>([]);

  public readonly esServicioInforme = computed(() => this.naturalezaServicio() === 'INFORME');
  public readonly isImagingService = computed(() => ['RX', 'TOMOGRAFIA'].includes(this.naturalezaServicio()));

  public readonly mappedTipo = computed(() => {
    if (this.bomLines().length > 0) return CATALOG_EDITOR_TYPES.SERVICIO;
    switch (this.naturalezaServicio()) {
      case 'CONSULTA': return CATALOG_EDITOR_TYPES.CONSULTA;
      case 'LABORATORIO': return CATALOG_EDITOR_TYPES.LABORATORIO;
      case 'RX': return CATALOG_EDITOR_TYPES.RX;
      case 'TOMOGRAFIA': return CATALOG_EDITOR_TYPES.TOMOGRAFIA;
      case 'INSUMO': return CATALOG_EDITOR_TYPES.MEDICAMENTO;
      case 'INFORME': return CATALOG_EDITOR_TYPES.INFORME;
      case 'PROCEDIMIENTO': return CATALOG_EDITOR_TYPES.PROCEDIMIENTO;
      case 'CIRUGIA': return CATALOG_EDITOR_TYPES.CIRUGIA;
      default: return CATALOG_EDITOR_TYPES.SERVICIO;
    }
  });

  public setNaturalezaServicio(naturaleza: ServicioNature, explicitChange = true): void {
    this.naturalezaServicio.set(naturaleza);
    if (explicitChange) {
      this.naturalezaModificada.set(true);
      if (this.bomLines().length === 0) this.requiereInventario.set(naturaleza === 'INSUMO');
    }
    if (naturaleza === 'INSUMO' || this.bomLines().length > 0) {
      this.requiereInventario.set(true);
    }
    const ids: Record<ServicioNature, number> = {
      SERVICIO_GENERAL: 0,
      CONSULTA: 1,
      LABORATORIO: 2,
      RX: 3,
      TOMOGRAFIA: 4,
      INSUMO: 5,
      INFORME: 6,
      PROCEDIMIENTO: 0,
      CIRUGIA: 0
    };
    this.tipoServicioId.set(ids[naturaleza]);
  }

  ngOnInit(): void {
    this.loadInsumos();
    this.loadMedicos();
    this.loadCatalogForSugerencias('SERVICIO');
    this.loadInformesCatalog();
  }

  private loadInformesCatalog(): void {
    this.catalogService.getUnifiedCatalog().subscribe({
      next: (items) => {
        const informes = items.filter(i => i.esServicioInforme || i.tipoServicioId === 6 || (i.tipo?.toUpperCase() === 'INFORME'));
        this.availableInformes.set(informes);
      },
      error: (err) => console.error('Error loading informes catalog:', err)
    });
  }

  protected override resetBaseForm(): void {
    super.resetBaseForm();
    const init = (this.initialTipo() || '').toUpperCase() as ServicioNature;
    const valid = ['CONSULTA', 'LABORATORIO', 'RX', 'TOMOGRAFIA', 'INSUMO', 'INFORME', 'PROCEDIMIENTO', 'CIRUGIA'].includes(init);
    this.setNaturalezaServicio(valid ? init : 'SERVICIO_GENERAL', false);
    this.naturalezaModificada.set(false);
    this.requiereInventario.set(valid && init === 'INSUMO');
    this.servicioInformeId.set(null);
  }

  protected override populateForm(item: CatalogItem): void {
    super.populateForm(item);
    this.naturalezaModificada.set(false);
    this.requiereInventario.set(Boolean(item.requiereInventario ?? item.esInventariable));
    const tipoTarget = (item.editorType || item.tipo || '').toUpperCase();
    const tieneBom = this.bomLines().length > 0 || item.esComboBom === true;

    if (tieneBom) {
      this.setNaturalezaServicio('SERVICIO_GENERAL', false);
      // Mantener el identificador histórico al editar, sin cambiar la naturaleza SERVICIO del combo.
      this.tipoServicioId.set(item.tipoServicioId ?? 5);
      this.requiereInventario.set(true);
    }
    else if (item.esServicioInforme || item.tipoServicioId === 6 || tipoTarget === 'INFORME') this.setNaturalezaServicio('INFORME', false);
    else if (tipoTarget === 'CONSULTA' || tipoTarget === 'CITAS' || item.categoryId === 1) this.setNaturalezaServicio('CONSULTA', false);
    else if (tipoTarget === 'RX' || item.tipoServicioId === 3) this.setNaturalezaServicio('RX', false);
    else if (tipoTarget === 'TOMOGRAFIA' || item.tipoServicioId === 4) this.setNaturalezaServicio('TOMOGRAFIA', false);
    else if (tipoTarget === 'LABORATORIO' || item.tipoServicioId === 2) this.setNaturalezaServicio('LABORATORIO', false);
    else if (tipoTarget === 'PROCEDIMIENTO') this.setNaturalezaServicio('PROCEDIMIENTO', false);
    else if (tipoTarget === 'CIRUGIA') this.setNaturalezaServicio('CIRUGIA', false);
    else if (['MEDICAMENTO', 'MEDICINA', 'INSUMO'].includes(tipoTarget) || item.tipoServicioId === 5) this.setNaturalezaServicio('INSUMO', false);
    else this.setNaturalezaServicio('SERVICIO_GENERAL', false);

    if (!tieneBom) {
      this.tipoServicioId.set(item.tipoServicioId ?? this.tipoServicioId());
    }
    this.naturalezaModificada.set(false);
    this.servicioInformeId.set(item.servicioInformeId || null);
  }

  public crearInformeRapido(): void {
    const baseName = this.nombre().trim();
    if (!baseName) {
      alert('Por favor ingrese primero el Nombre del Estudio Base.');
      return;
    }

    const reportName = `Informe de ${baseName}`;
    const reportCode = `INF-${this.codigo().trim() || 'NEW'}`;
    const reportPrice = Math.round((this.precioBaseUsd() * 0.4) * 100) / 100 || 15.00;
    const reportFee = Math.round((reportPrice * 0.7) * 100) / 100 || 10.00;

    const reportData = formatAndSanitizeCatalogItem({
      nombre: reportName,
      codigo: reportCode,
      precioBaseUsd: reportPrice,
      honorarioBase: reportFee,
      tipo: CATALOG_EDITOR_TYPES.INFORME,
      tipoServicioId: 6,
      esServicioInforme: true,
      activo: true
    }, CATALOG_EDITOR_TYPES.INFORME);

    this.catalogService.createItem(reportData).subscribe({
      next: (newReportId: string) => {
        alert(`Informe '${reportName}' creado y vinculado con éxito.`);
        this.loadInformesCatalog();
        this.servicioInformeId.set(newReportId);
      },
      error: (err) => alert('Error al crear el informe rápido: ' + (err.error?.message || err.message))
    });
  }

  protected override getItemPayload(): any {
    return {
      ...super.getItemPayload(),
      tipo: this.bomLines().length > 0 ? CATALOG_EDITOR_TYPES.SERVICIO : this.mappedTipo(),
      tipoServicioId: this.bomLines().length > 0
        ? (this.isEditing() && !this.naturalezaModificada() ? (this.currentItem()?.tipoServicioId ?? 5) : 5)
        : (this.isEditing() && !this.naturalezaModificada() ? (this.currentItem()?.tipoServicioId ?? this.tipoServicioId()) : this.tipoServicioId()),
      requiereInventario: this.bomLines().length > 0 || this.requiereInventario() || this.naturalezaServicio() === 'INSUMO',
      esServicioInforme: this.bomLines().length > 0 ? false : this.esServicioInforme(),
      servicioInformeId: this.servicioInformeId()
    };
  }

  public override save(): void {
    super.save();
  }
}