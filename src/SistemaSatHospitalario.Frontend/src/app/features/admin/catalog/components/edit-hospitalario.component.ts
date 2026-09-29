import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule, X, Save, Loader2, Search, Trash2, Check, Package,
  Building2, FileText, UserCog, Plus, Layers
} from 'lucide-angular';
import { BaseCatalogEditComponent } from './base-catalog-edit.component';
import { CATALOG_EDITOR_TYPES } from '../models/catalog-edit.models';

@Component({
  selector: 'app-edit-hospitalario',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './edit-hospitalario.component.html'
})
export class EditHospitalarioComponent extends BaseCatalogEditComponent implements OnInit {
  protected readonly icons = {
    X, Save, Loader2, Search, Trash2, Check, Package, Building2, FileText,
    UserCog, Plus, Layers
  } as const;

  protected readonly catalogType = CATALOG_EDITOR_TYPES.HOSPITALARIO;

  ngOnInit(): void {
    this.loadInsumos();
    this.loadMedicos();
    this.loadCatalogForSugerencias('HOSPITALARIO');
  }
}
