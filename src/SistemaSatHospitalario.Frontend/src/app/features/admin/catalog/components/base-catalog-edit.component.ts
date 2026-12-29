import { Directive, input, model, output, signal, inject, effect } from '@angular/core';
import { CatalogService, CatalogItem } from '../../../../core/services/catalog.service';
import { InventoryService } from '../../../../core/services/inventory.service';
import { MedicoService } from '../../../../core/services/medico.service';
import { BillingFacadeService } from '../../../../core/services/billing-facade.service';
import { CatalogBOMHandler } from '../handlers/catalog-bom.handler';
import { extractBomRecipe, isBomComboItem } from '../../../../core/utils/catalog-item-classifier';
import { CatalogHonorariosHandler } from '../handlers/catalog-honorarios.handler';
import { CatalogSugerenciasHandler } from '../handlers/catalog-sugerencias.handler';
import { getTipoColor, formatAndSanitizeCatalogItem, MedicoOption, CatalogEditorType, CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';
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
  public readonly isLoadingItem = signal<boolean>(false);
  public readonly isLoadingRecipe = signal<boolean>(false);
  public readonly recipeLoadFailed = signal<boolean>(false);
  private recipeLoadSequence = 0;
  public readonly errorMessage = signal<string | null>(null);
  public readonly successMessage = signal<string | null>(null);
  public readonly currentItem = signal<CatalogItem | null>(null);

  public readonly nombre = signal<string>('');
  public readonly codigo = signal<string>('');
  public readonly precioBaseUsd = signal<number>(0);
  public readonly honorarioBase = signal<number>(0);
  public readonly activo = signal<boolean>(true);
  public readonly mostrarEnCompromiso = signal<boolean>(false);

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
    this.isLoadingItem.set(true);
    this.catalogService.getItemById(id).subscribe({
      next: (item) => {
        this.populateForm(item);
        this.isLoadingItem.set(false);
      },
      error: (err) => {
        this.isLoadingItem.set(false);
        this.errorMessage.set(this.extractErrorMessage(err, `No se pudo cargar el ${this.catalogType.toLowerCase()}.`));
        console.error(`Error loading ${this.catalogType} item:`, err);
      }
    });
  }

  protected resetForm(): void {
    this.resetBaseForm();
  }

  protected resetBaseForm(): void {
    this.isLoadingItem.set(false);
    this.recipeLoadSequence++;
    this.isLoadingRecipe.set(false);
    this.recipeLoadFailed.set(false);
    this.nombre.set('');
    this.codigo.set('');
    this.precioBaseUsd.set(0);
    this.honorarioBase.set(0);
    this.activo.set(true);
    this.mostrarEnCompromiso.set(false);
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.currentItem.set(null);
    this.bomHandler.reset();
    this.honorariosHandler.reset();
    this.sugerenciasHandler.reset();
  }

  protected populateForm(item: CatalogItem): void {
    this.currentItem.set(item);
    this.recipeLoadSequence++;
    this.isLoadingRecipe.set(false);
    this.recipeLoadFailed.set(false);
    this.nombre.set(item.descripcion || '');
    this.codigo.set(item.codigo || '');
    this.precioBaseUsd.set(item.precioBaseUsd ?? item.precioUsd ?? 0);
    this.honorarioBase.set(item.honorarioBase || 0);
    this.activo.set(item.activo ?? true);
    this.mostrarEnCompromiso.set(item.mostrarEnCompromiso ?? false);

    if (item.honorariosMedicos?.length) {
      this.honorariosMedicos.set(item.honorariosMedicos.map((h: any) => ({
        medicoId: h.medicoId,
        medicoNombre: h.medicoNombre || 'Médico',
        honorarioUsd: h.honorario
      })));
    }

    // El catálogo unificado incluye la receta; el endpoint legacy queda como fallback defensivo.
    const embeddedRecipe = isBomComboItem(item) ? extractBomRecipe(item) : [];
    this.bomHandler.loadRecetaInsumos(embeddedRecipe);

    if (
      embeddedRecipe.length === 0
      && (item.requiereInventario === true || item.esComboBom === true)
      && item.id
    ) {
      const requestId = this.recipeLoadSequence;
      this.isLoadingRecipe.set(true);
      this.inventoryService.getRecetas().subscribe({
        next: (recipes: any[]) => {
          if (requestId !== this.recipeLoadSequence) return;
          const itemId = String(item.id).toLowerCase();
          const matchingRecipes = (recipes || []).filter(recipe => {
            const recipeServiceId = recipe.servicioClinicoId
              ?? recipe.ServicioClinicoId
              ?? recipe.servicioId
              ?? recipe.ServicioId;
            return String(recipeServiceId ?? '').toLowerCase() === itemId;
          });
          this.bomHandler.loadRecetaInsumos(matchingRecipes);
          this.isLoadingRecipe.set(false);
        },
        error: (err: any) => {
          if (requestId !== this.recipeLoadSequence) return;
          this.isLoadingRecipe.set(false);
          this.recipeLoadFailed.set(true);
          this.errorMessage.set(this.extractErrorMessage(
            err,
            'No se pudo recuperar la receta del servicio. No se guardará para evitar borrar componentes existentes.'
          ));
        }
      });
    }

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
      mostrarEnCompromiso: this.mostrarEnCompromiso(),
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

  private static readonly PREFIX_MAP: Record<string, string> = {
    [CATALOG_EDITOR_TYPES.CIRUGIA]: 'CIR',
    [CATALOG_EDITOR_TYPES.CONSULTA]: 'CONS',
    [CATALOG_EDITOR_TYPES.LABORATORIO]: 'LAB',
    [CATALOG_EDITOR_TYPES.TOMOGRAFIA]: 'TOMO',
    [CATALOG_EDITOR_TYPES.RX]: 'RX',
    [CATALOG_EDITOR_TYPES.MEDICAMENTO]: 'MED',
    [CATALOG_EDITOR_TYPES.PROCEDIMIENTO]: 'PROC',
    [CATALOG_EDITOR_TYPES.HOSPITALARIO]: 'HOSP'
  };

  public generateCodeCandidate(): string {
    const prefix = BaseCatalogEditComponent.PREFIX_MAP[this.catalogType] ?? 'SRV';
    const buffer = new Uint32Array(1);
    if (typeof crypto !== 'undefined' && typeof crypto.getRandomValues === 'function') {
      crypto.getRandomValues(buffer);
    } else {
      buffer[0] = Date.now() & 0xffffffff;
    }
    const randomSuffix = 1000 + (buffer[0] % 9000);
    return `${prefix}-${randomSuffix}`;
  }

  public autoGenerateCode(): void {
    this.codigo.set(this.generateCodeCandidate());
  }

  public save(): void {
    if (
      this.isSaving()
      || this.isLoadingItem()
      || this.isLoadingRecipe()
      || (this.recipeLoadFailed() && this.bomLines().length === 0)
    ) return;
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
        next: () => this.finishSave(),
        error: (err: any) => {
          this.isSaving.set(false);
          const msg = this.extractErrorMessage(err, `Error al actualizar el ${this.catalogType.toLowerCase()}`);
          this.errorMessage.set(msg);
          console.error(`Error updating ${this.catalogType} item:`, err);
        }
      });
    } else {
      this.catalogService.createItem(itemData).subscribe({
        next: () => this.finishSave(),
        error: (err: any) => {
          this.isSaving.set(false);
          const msg = this.extractErrorMessage(err, `Error al crear el ${this.catalogType.toLowerCase()}`);
          this.errorMessage.set(msg);
          console.error(`Error creating ${this.catalogType} item:`, err);
        }
      });
    }
  }

  private extractFromValidationErrors(errors: unknown): string | null {
    if (!errors || typeof errors !== 'object') {
      return null;
    }
    const entries = Object.entries(errors as Record<string, unknown>);
    if (entries.length === 0) {
      return null;
    }
    const firstList = entries[0][1];
    if (Array.isArray(firstList) && firstList.length > 0 && typeof firstList[0] === 'string') {
      return firstList[0];
    }
    return null;
  }

  private extractFromErrorBody(errBody: Record<string, unknown>): string | null {
    const direct = errBody['message'] ?? errBody['Message'] ?? errBody['detail'] ?? errBody['title'];
    if (typeof direct === 'string' && direct.trim().length > 0) {
      return direct.trim();
    }
    const validation = this.extractFromValidationErrors(errBody['errors']);
    if (validation) {
      return validation;
    }
    if (typeof errBody['error'] === 'string' && errBody['error'].trim().length > 0) {
      return errBody['error'].trim();
    }
    return null;
  }

  protected extractErrorMessage(err: any, fallback: string): string {
    if (!err) return fallback;
    if (typeof err === 'string') return err;
    if (typeof err.error === 'string') return err.error;

    if (err.error && typeof err.error === 'object') {
      const extracted = this.extractFromErrorBody(err.error as Record<string, unknown>);
      if (extracted) return extracted;
    }

    if (typeof err.message === 'string' && err.message.trim().length > 0) {
      return err.message.trim();
    }

    return fallback;
  }

  private finishSave(): void {
    this.isSaving.set(false);
    this.saved.emit();
    this.onClose();
  }
}
