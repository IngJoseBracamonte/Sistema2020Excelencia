import { Component, signal, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule, Package, Search, Plus, Trash2, X, Check,
  Save, Loader2, Contrast, FileText, UserCog, Brain, Layers
} from 'lucide-angular';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CatalogItem } from '../../../../core/services/catalog.service';
import { CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';
import { CATALOG_SHARED_SECTIONS } from './shared';

@Component({
  selector: 'app-edit-tomografia',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, ...CATALOG_SHARED_SECTIONS],
  templateUrl: './edit-tomografia.component.html'
})
export class EditTomografiaComponent extends BaseCatalogEditComponent implements OnInit {
  protected readonly icons = {
    Package, Search, Plus, Trash2, X, Check,
    Save, Loader2, Contrast, FileText, UserCog, Brain, Layers
  } as const;

  protected readonly catalogType = CATALOG_EDITOR_TYPES.TOMOGRAFIA;

  public readonly requiereContraste = signal<boolean>(false);

  ngOnInit(): void {
    this.loadInsumos();
    this.loadMedicos();
    this.loadCatalogForSugerencias('TOMOGRAFIA');
  }

  protected override populateForm(item: CatalogItem): void {
    super.populateForm(item);
    this.requiereContraste.set(item.requiereContraste ?? false);
  }

  protected override getItemPayload(): any {
    return {
      ...super.getItemPayload(),
      requiereContraste: this.requiereContraste()
    };
  }

  protected override resetBaseForm(): void {
    super.resetBaseForm();
    this.requiereContraste.set(false);
  }
}