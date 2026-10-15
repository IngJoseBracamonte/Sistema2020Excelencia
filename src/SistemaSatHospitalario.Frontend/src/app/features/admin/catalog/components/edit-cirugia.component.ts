import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule, X, Save, Loader2, Search, Trash2, Check, Package,
  Scissors, FileText, UserCog, Plus, Layers
} from 'lucide-angular';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';
import { CATALOG_SHARED_SECTIONS } from './shared';

@Component({
  selector: 'app-edit-cirugia',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, ...CATALOG_SHARED_SECTIONS],
  templateUrl: './edit-cirugia.component.html'
})
export class EditCirugiaComponent extends BaseCatalogEditComponent implements OnInit {
  protected readonly icons = {
    X, Save, Loader2, Search, Trash2, Check, Package, Scissors, FileText,
    UserCog, Plus, Layers
  } as const;

  protected readonly catalogType = CATALOG_EDITOR_TYPES.CIRUGIA;

  ngOnInit(): void {
    this.loadInsumos();
    this.loadMedicos();
    this.loadCatalogForSugerencias('CIRUGIA');
  }
}