import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule, X, Save, Loader2, Search, Trash2, Check, Package,
  Pill, FileText, UserCog, Plus, Layers, AlertCircle
} from 'lucide-angular';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';
import { CATALOG_SHARED_SECTIONS } from './shared';

@Component({
  selector: 'app-edit-medicamento',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, ...CATALOG_SHARED_SECTIONS],
  templateUrl: './edit-medicamento.component.html'
})
export class EditMedicamentoComponent extends BaseCatalogEditComponent implements OnInit {
  protected readonly icons = {
    X, Save, Loader2, Search, Trash2, Check, Package, Pill, FileText,
    UserCog, Plus, Layers, AlertCircle
  } as const;

  protected readonly catalogType = CATALOG_EDITOR_TYPES.MEDICAMENTO;

  ngOnInit(): void {
    this.loadInsumos();
    this.loadMedicos();
    this.loadCatalogForSugerencias('MEDICAMENTO');
  }
}