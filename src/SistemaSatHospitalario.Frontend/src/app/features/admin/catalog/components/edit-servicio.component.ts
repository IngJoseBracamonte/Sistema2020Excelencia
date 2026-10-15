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

  // Propiedades para Tipo de Servicio, Informes y Validaciones
  public readonly tipoServicioId = signal<number>(1);
  public readonly servicioInformeId = signal<string | null>(null);
  public readonly availableInformes = signal<CatalogItem[]>([]);

  public readonly esServicioInforme = computed(() => this.tipoServicioId() === 6);
  public readonly isImagingService = computed(() => this.tipoServicioId() === 3 || this.tipoServicioId() === 4);
  
  // Validaciones reactivas en tiempo real (Invariante: PrecioBase >= HonorarioBase para Informes)
  public readonly isPriceLessThanHonorarium = computed(() => {
    return this.esServicioInforme() && (this.precioBaseUsd() < this.honorarioBase());
  });

  public readonly mappedTipo = computed(() => {
    switch (this.tipoServicioId()) {
      case 6:
        return CATALOG_EDITOR_TYPES.INFORME;
      case 3:
        return CATALOG_EDITOR_TYPES.RX;
      case 4:
        return CATALOG_EDITOR_TYPES.TOMOGRAFIA;
      case 2:
        return CATALOG_EDITOR_TYPES.LABORATORIO;
      default:
        return CATALOG_EDITOR_TYPES.SERVICIO;
    }
  });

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
    const init = this.initialTipo();
    if (init === 'RX') {
      this.tipoServicioId.set(3);
    } else if (init === 'INFORME') {
      this.tipoServicioId.set(6);
    } else {
      this.tipoServicioId.set(1);
    }
    this.servicioInformeId.set(null);
  }

  protected override populateForm(item: CatalogItem): void {
    super.populateForm(item);
    const tipoTarget = (item.editorType || item.tipo || '').toUpperCase();
    if (tipoTarget === 'RX' || item.tipoServicioId === 3) {
      this.tipoServicioId.set(3);
    } else if (item.esServicioInforme || item.tipoServicioId === 6 || tipoTarget === 'INFORME') {
      this.tipoServicioId.set(6);
    } else if (item.tipoServicioId) {
      this.tipoServicioId.set(item.tipoServicioId);
    } else {
      this.tipoServicioId.set(1);
    }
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
      tipo: this.mappedTipo(),
      tipoServicioId: this.tipoServicioId(),
      esServicioInforme: this.esServicioInforme(),
      servicioInformeId: this.servicioInformeId()
    };
  }

  public override save(): void {
    if (this.isPriceLessThanHonorarium()) {
      this.errorMessage.set(`El precio base del informe ($${this.precioBaseUsd()}) no puede ser inferior al honorario del médico ($${this.honorarioBase()}).`);
      return;
    }
    super.save();
  }
}