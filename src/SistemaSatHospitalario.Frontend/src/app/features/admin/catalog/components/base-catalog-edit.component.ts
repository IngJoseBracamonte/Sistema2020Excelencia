import { Directive, input, model, output, signal, inject, effect } from '@angular/core';
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { CatalogBOMHandler } from '../handlers/catalog-bom.handler';
import { CatalogHonorariosHandler } from '../handlers/catalog-honorarios.handler';
import { CatalogSugerenciasHandler } from '../handlers/catalog-sugerencias.handler';
import { getTipoColor, formatAndSanitizeCatalogItem, MedicoOption, CatalogEditorType } from '../models/catalog-edit.models';
import { Insumo } from '../../../../core/models/inventory.model';
import { AlertCircle, Check, X, Save, Loader2 } from 'lucide-angular';

@Directive()
export abstract class BaseCatalogEditComponent {
  public readonly baseIcons = { AlertCircle, Check, X, Save, Loader2 } as const;
  // ── Inputs & Models ────────────────────────────────────────────────────────
  public readonly itemId = input<string | null>(null);
  public readonly isEditing = model<boolean>(false);

  // ── Outputs ─────────────────────────────────────────────────────────────
  public readonly saved = output<void>();
  public readonly closed = output<void>();

  // ── Core Services ───────────────────────────────────────────────────────
  protected readonly catalogService = inject(CatalogService);
  protected readonly inventoryService = inject(InventoryService);
  protected readonly medicoService = inject(MedicoService);
  protected readonly billingFacade = inject(BillingFacadeService);

  // ── Common Handlers ─────────────────────────────────────────────────────
  public readonly bomHandler = new CatalogBOMHandler();
  public readonly honorariosHandler = new CatalogHonorariosHandler();
  public readonly sugerenciasHandler = new CatalogSugerenciasHandler();

  // ── Handlers & Compatibility Signals ────────────────────────────────────
  public readonly availableInsumos = this.bomHandler.availableInsumos;
  public readonly insumoSearchQuery = this.bomHandler.insumoSearchQuery;
  public readonly showInsumoDropdown = this.bomHandler.showInsumoDropdown;
  public readonly bomLines = this.bomHandler.bomLines;
  public readonly filteredInsumos = this.bomHandler.filteredInsumos;

  public readonly availableMedicos = this.honorariosHandler.availableMedicos;
  public readonly medicoSearchQuery = this.honorariosHandler.medicoSearchQuery;
  public readonly showMedicoDropdown = this.honorariosHandler.showMedicoDropdown;
  public readonly honorariosMedicos = this.honorariosHandler.honorarios;
  public readonly filteredMedicos = this.honorariosHandler.filteredMedicos;

  public readonly allSugerencias = this.sugerenciasHandler.allCatalogItems;
  public readonly sugerenciasSearchQuery = this.sugerenciasHandler.sugerenciasSearchQuery;
  public readonly selectedSugerenciasIds = this.sugerenciasHandler.sugerenciasIds;
  public readonly filteredSugerencias = this.sugerenciasHandler.filteredSugerencias;
  public readonly selectedSugerenciasCards = this.sugerenciasHandler.selectedSugerenciasCards;

  // ── Base Form Signals ───────────────────────────────────────────────────
  public readonly isSaving = signal<boolean>(false);
  public readonly errorMessage = signal<string | null>(null);
  public readonly successMessage = signal<string | null>(null);
  public readonly currentItem = signal<CatalogItem | null>(null);

  public readonly nombre = signal<string>('');
  public readonly codigo = signal<string>('');
  public readonly precioBaseUsd = signal<number>(0);
  public readonly honorarioBase = signal<number>(0);
  public readonly activo = signal<boolean>(true);

  protected abstract readonly catalogType: CatalogEditorType;

  constructor() {
    effect(() => {
      const id = this.itemId();
      if (id) {
        this.loadItem(id);
      } else {
        this.resetBaseForm();
      }
    });
  }

  protected loadItem(id: string): void {
    this.catalogService.getItemById(id).subscribe({
      next: (item) => this.populateForm(item),
      error: () => console.error(`Error loading ${this.catalogType} item`)
    });
  }

  protected resetForm(): void {
    this.resetBaseForm();
  }

  protected resetBaseForm(): void {
    this.nombre.set('');
    this.codigo.set('');
    this.precioBaseUsd.set(0);
    this.honorarioBase.set(0);
    this.activo.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.currentItem.set(null);
    this.bomHandler.reset();
    this.honorariosHandler.reset();
    this.sugerenciasHandler.reset();
  }

  protected populateForm(item: CatalogItem): void {
    this.nombre.set(item.descripcion || '');
    this.codigo.set(item.codigo || '');
    this.precioBaseUsd.set(item.precioBaseUsd ?? item.precioUsd ?? 0);
    this.honorarioBase.set(item.honorarioBase || 0);
    this.activo.set(item.activo ?? true);

    if (item.honorariosMedicos?.length) {
      this.honorariosMedicos.set(item.honorariosMedicos.map((h: any) => ({
        medicoId: h.medicoId,
        medicoNombre: h.medicoNombre || 'Médico',
        honorarioUsd: h.honorario
      })));
    }

    this.inventoryService.getRecetas().subscribe({
      next: (recetas: any[]) => {
        const safeRecetas = Array.isArray(recetas) ? recetas : [];
        const itemRecetas = safeRecetas.filter(r => r.servicioClinicoId === item.id);
        this.bomLines.set(itemRecetas.map((r: any) => ({
          insumoId: r.insumoId,
          insumoNombre: r.insumoNombre || (r.insumo ? r.insumo.nombre : ''),
          insumoCodigo: r.insumoCodigo || (r.insumo ? r.insumo.codigo : ''),
          cantidad: r.cantidad,
          unidadMedida: r.unidadMedidaConsumo
        })));
      },
      error: () => this.bomLines.set([])
    });

    if (item.sugerenciasIds?.length) {
      this.selectedSugerenciasIds.set(item.sugerenciasIds);
    }
  }

  protected loadInsumos(): void {
    this.inventoryService.getInsumos().subscribe({
      next: (insumos) => this.bomHandler.availableInsumos.set(insumos || []),
      error: (err) => console.error('Error loading insumos:', err)
    });
  }

  protected loadMedicos(): void {
    this.medicoService.getAll().subscribe({
      next: (medicos: any[]) => {
        const formatted = (medicos || []).map((m: any) => ({
          id: m.id,
          nombre: `${m.apellido || ''}, ${m.nombre || ''}`.trim(),
          especialidad: m.especialidad || ''
        }));
        this.honorariosHandler.availableMedicos.set(formatted);
      },
      error: (err) => console.error('Error loading medicos:', err)
    });
  }

  protected loadCatalogForSugerencias(tipoExcluido?: string): void {
    this.catalogService.getItems().subscribe({
      next: (items) => {
        const filtered = tipoExcluido ? items.filter(i => i.tipo !== tipoExcluido) : items;
        this.sugerenciasHandler.allCatalogItems.set(filtered || []);
      },
      error: (err) => console.error('Error loading catalog suggestions:', err)
    });
  }

  // ── BOM Actions ──────────────────────────────────────────────────────────
  public addInsumoToBOM(insumo: Insumo): void {
    this.bomHandler.addInsumo(insumo, 1);
  }

  public updateBOMCantidad(index: number, value: number): void {
    const line = this.bomLines()[index];
    if (line) {
      this.bomHandler.updateCantidad(line.insumoId, value);
    }
  }

  public removeBOMLine(index: number): void {
    const line = this.bomLines()[index];
    if (line) {
      this.bomHandler.removeLine(line.insumoId);
    }
  }

  public onInsumoBlur(): void {
    this.bomHandler.onInsumoBlur();
  }

  // ── Honorarios Médicos Actions ───────────────────────────────────────────
  public addMedicoToHonorarios(medico: MedicoOption, defaultFee: number): void {
    this.honorariosHandler.addHonorario(medico, defaultFee);
  }

  public updateHonorarioUsd(medicoId: string, fee: number): void {
    this.honorariosHandler.updateHonorarioUsd(medicoId, fee);
  }

  public removeHonorarioMedico(medicoId: string): void {
    this.honorariosHandler.removeHonorario(medicoId);
  }

  public onMedicoBlur(): void {
    this.honorariosHandler.onMedicoBlur();
  }

  // ── Sugerencias Actions ──────────────────────────────────────────────────
  public toggleSugerencia(id: string): void {
    this.sugerenciasHandler.toggleSugerencia(id);
  }

  public isSugerenciaSelected(id: string): boolean {
    return this.selectedSugerenciasIds().includes(id);
  }

  public removeSugerencia(id: string): void {
    this.sugerenciasHandler.removeSugerencia(id);
  }

  public close(): void {
    this.onClose();
  }

  public onClose(): void {
    this.closed.emit();
  }

  public getTipoColor(tipo?: string | null): string {
    return getTipoColor(tipo);
  }

  protected getItemPayload(): any {
    return {
      nombre: this.nombre(),
      codigo: this.codigo(),
      precioBaseUsd: this.precioBaseUsd(),
      honorarioBase: this.honorarioBase(),
      tipo: this.catalogType,
      activo: this.activo(),
      honorariosMedicos: this.honorariosMedicos().map(h => ({
        medicoId: h.medicoId,
        honorario: h.honorarioUsd
      })),
      sugerenciasIds: this.selectedSugerenciasIds(),
      bomLines: this.bomLines()
    };
  }

  public parseNumeric(val: any, defaultValue: number = 0): number {
    if (val === null || val === undefined) return defaultValue;
    if (typeof val === 'number') return Number.isNaN(val) ? defaultValue : val;
    const str = String(val).trim().replace(',', '.');
    const parsed = Number.parseFloat(str);
    return Number.isNaN(parsed) ? defaultValue : parsed;
  }

  public generateCodeCandidate(): string {
    const prefix = this.catalogType === 'CIRUGIA' ? 'CIR' :
                   this.catalogType === 'CONSULTA' ? 'CONS' :
                   this.catalogType === 'LABORATORIO' ? 'LAB' :
                   this.catalogType === 'TOMOGRAFIA' ? 'TOMO' :
                   this.catalogType === 'RX' ? 'RX' :
                   this.catalogType === 'MEDICAMENTO' ? 'MED' :
                   this.catalogType === 'PROCEDIMIENTO' ? 'PROC' :
                   this.catalogType === 'HOSPITALARIO' ? 'HOSP' : 'SRV';
    const randomSuffix = Math.floor(1000 + Math.random() * 9000);
    return `${prefix}-${randomSuffix}`;
  }

  public autoGenerateCode(): void {
    this.codigo.set(this.generateCodeCandidate());
  }

  public save(): void {
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const nom = (this.nombre() || '').trim();
    let cod = (this.codigo() || '').trim().toUpperCase();
    const precio = this.parseNumeric(this.precioBaseUsd());

    if (!nom) {
      this.errorMessage.set('El nombre o descripción es obligatorio.');
      return;
    }
    if (precio <= 0) {
      this.errorMessage.set('El precio base en USD debe ser mayor a 0.00.');
      return;
    }
    if (!cod) {
      cod = this.generateCodeCandidate();
      this.codigo.set(cod);
    }

    this.isSaving.set(true);

    const payload = this.getItemPayload();
    payload.codigo = cod;
    payload.precioBaseUsd = precio;
    const itemData = formatAndSanitizeCatalogItem(payload, this.catalogType);

    if (this.isEditing() && this.itemId()) {
      this.catalogService.updateItem(this.itemId()!, itemData as unknown as CatalogItem).subscribe({
        next: () => this.saveRecipeAndFinish(this.itemId()!),
        error: (err: any) => {
          this.isSaving.set(false);
          const msg = this.extractErrorMessage(err, `Error al actualizar el ${this.catalogType.toLowerCase()}`);
          this.errorMessage.set(msg);
          console.error(`Error updating ${this.catalogType} item:`, err);
        }
      });
    } else {
      this.catalogService.createItem(itemData).subscribe({
        next: (newId: string) => this.saveRecipeAndFinish(newId),
        error: (err: any) => {
          this.isSaving.set(false);
          const msg = this.extractErrorMessage(err, `Error al crear el ${this.catalogType.toLowerCase()}`);
          this.errorMessage.set(msg);
          console.error(`Error creating ${this.catalogType} item:`, err);
        }
      });
    }
  }

  protected extractErrorMessage(err: any, fallback: string): string {
    if (!err) return fallback;
    if (typeof err === 'string') return err;
    if (err.error?.message) return err.error.message;
    if (err.error?.Message) return err.error.Message;
    if (err.error?.detail) return err.error.detail;
    if (err.error?.title) return err.error.title;
    if (err.error?.errors && typeof err.error.errors === 'object') {
      const firstKey = Object.keys(err.error.errors)[0];
      if (firstKey && Array.isArray(err.error.errors[firstKey]) && err.error.errors[firstKey].length > 0) {
        return err.error.errors[firstKey][0];
      }
    }
    if (err.error?.error && typeof err.error.error === 'string') {
      return `${err.error.message ? err.error.message + ': ' : ''}${err.error.error}`;
    }
    if (typeof err.error === 'string') return err.error;
    if (err.message) return err.message;
    return fallback;
  }

  protected saveRecipeAndFinish(id: string): void {
    const lines = this.bomLines();
    if (lines.length === 0) {
      this.isSaving.set(false);
      this.saved.emit();
      this.onClose();
      return;
    }

    let completed = 0;
    lines.forEach(line => {
      this.inventoryService.createOrUpdateRecipe({
        servicioClinicoId: id,
        insumoId: line.insumoId,
        cantidad: line.cantidad,
        unidadMedidaConsumo: line.unidadMedida
      }).subscribe({
        next: () => {
          completed++;
          if (completed >= lines.length) {
            this.isSaving.set(false);
            this.saved.emit();
            this.onClose();
          }
        },
        error: () => {
          completed++;
          if (completed >= lines.length) {
            this.isSaving.set(false);
            this.saved.emit();
            this.onClose();
          }
        }
      });
    });
  }
}
