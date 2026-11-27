import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import {
  LucideAngularModule,
  Check,
  DollarSign,
  Plus,
  RefreshCw,
  Save,
  Search,
  ShieldCheck,
  Trash2,
  X,
  AlertCircle
} from 'lucide-angular';
import { ConveniosService } from '../../../../../core/services/convenios.service';
import { ConvenioTasaFijaBatchItem, ConvenioTasaFijaConfig } from '../../../../../core/models/convenio.model';
import { extractErrorMessage } from '../../../../../core/utils/error-handler.util';

@Component({
  selector: 'app-cxc-tasa-fija-config-panel',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  templateUrl: './cxc-tasa-fija-config-panel.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class CxcTasaFijaConfigPanelComponent implements OnInit {
  private readonly conveniosService = inject(ConveniosService);

  public readonly icons = {
    Check,
    DollarSign,
    Plus,
    RefreshCw,
    Save,
    Search,
    ShieldCheck,
    Trash2,
    X,
    AlertCircle
  };

  public readonly convenios = signal<ConvenioTasaFijaConfig[]>([]);
  public readonly searchQuery = signal<string>('');
  public readonly selectedIds = signal<number[]>([]);
  public readonly tasasDraft = signal<Record<number, string>>({});
  public readonly tasaLote = signal<string>('');
  public readonly isLoading = signal<boolean>(false);
  public readonly isSaving = signal<boolean>(false);
  public readonly confirmingRemoveId = signal<number | null>(null);
  public readonly feedback = signal<{ type: 'success' | 'error'; text: string } | null>(null);

  public readonly filteredConvenios = computed(() => {
    const term = this.searchQuery().trim().toLowerCase();
    const list = this.convenios();
    if (!term) return list;
    return list.filter(
      c => c.convenioNombre.toLowerCase().includes(term) || (c.rtn || '').toLowerCase().includes(term)
    );
  });

  public readonly selectedConvenios = computed(() => {
    const selectedSet = new Set(this.selectedIds());
    return this.convenios().filter(c => selectedSet.has(c.convenioId));
  });

  public readonly configuredConvenios = computed(() => {
    return this.convenios().filter(c => c.usaTasaFija && (c.tasaFijaBs ?? 0) > 0);
  });

  ngOnInit(): void {
    this.cargarConvenios();
  }

  public cargarConvenios(): void {
    this.isLoading.set(true);
    this.conveniosService.getTasasFijas().subscribe({
      next: list => {
        this.convenios.set(list);
        const draft: Record<number, string> = { ...this.tasasDraft() };
        for (const item of list) {
          if (item.tasaFijaBs && item.tasaFijaBs > 0 && !draft[item.convenioId]) {
            draft[item.convenioId] = item.tasaFijaBs.toString();
          }
        }
        this.tasasDraft.set(draft);
        this.isLoading.set(false);
      },
      error: err => {
        this.isLoading.set(false);
        this.feedback.set({
          type: 'error',
          text: extractErrorMessage(err, 'No se pudo cargar la configuración de convenios.')
        });
      }
    });
  }

  public isSelected(convenioId: number): boolean {
    return this.selectedIds().includes(convenioId);
  }

  public toggleSelection(convenioId: number): void {
    this.feedback.set(null);
    const current = this.selectedIds();
    if (current.includes(convenioId)) {
      this.selectedIds.set(current.filter(id => id !== convenioId));
      return;
    }
    this.selectedIds.set([...current, convenioId]);
  }

  public seleccionarTodosFiltrados(): void {
    this.feedback.set(null);
    const ids = new Set(this.selectedIds());
    for (const c of this.filteredConvenios()) {
      ids.add(c.convenioId);
    }
    this.selectedIds.set(Array.from(ids));
  }

  public limpiarSeleccion(): void {
    this.selectedIds.set([]);
    this.feedback.set(null);
  }

  public updateTasaDraft(convenioId: number, value: string): void {
    this.tasasDraft.update(curr => ({ ...curr, [convenioId]: value }));
  }

  public aplicarTasaEnLote(): void {
    const parsed = this.parseNumeric(this.tasaLote());
    if (Number.isNaN(parsed) || parsed <= 0) {
      this.feedback.set({
        type: 'error',
        text: 'Ingresa una tasa fija válida mayor a 0 Bs./$ antes de aplicarla en lote.'
      });
      return;
    }

    const updated = { ...this.tasasDraft() };
    for (const id of this.selectedIds()) {
      updated[id] = parsed.toString();
    }
    this.tasasDraft.set(updated);
    this.feedback.set({
      type: 'success',
      text: `Tasa ${parsed.toFixed(2)} Bs./$ aplicada a ${this.selectedIds().length} convenio(s) seleccionado(s). Pulsa Guardar para confirmar.`
    });
  }

  public guardarSeleccionados(): void {
    const selected = this.selectedConvenios();
    if (selected.length === 0) {
      this.feedback.set({
        type: 'error',
        text: 'Selecciona al menos un convenio en el panel izquierdo.'
      });
      return;
    }

    const items: ConvenioTasaFijaBatchItem[] = [];
    const draft = this.tasasDraft();
    for (const conv of selected) {
      const val = this.parseNumeric(draft[conv.convenioId] ?? conv.tasaFijaBs ?? '');
      if (Number.isNaN(val) || val <= 0) {
        this.feedback.set({
          type: 'error',
          text: `El convenio "${conv.convenioNombre}" requiere una tasa fija válida mayor a 0.`
        });
        return;
      }
      items.push({ convenioId: conv.convenioId, tasaFijaBs: val });
    }

    this.isSaving.set(true);
    this.feedback.set(null);

    this.conveniosService.saveTasasFijasBatch(items).subscribe({
      next: () => {
        this.isSaving.set(false);
        this.selectedIds.set([]);
        this.tasaLote.set('');
        this.feedback.set({
          type: 'success',
          text: `Se guardó la tasa fija para ${items.length} convenio(s) seleccionado(s).`
        });
        this.cargarConvenios();
      },
      error: err => {
        this.isSaving.set(false);
        this.feedback.set({
          type: 'error',
          text: extractErrorMessage(err, 'Error al guardar la configuración de tasa fija.')
        });
      }
    });
  }

  public cargarEnEdicion(conv: ConvenioTasaFijaConfig): void {
    this.feedback.set(null);
    if (!this.isSelected(conv.convenioId)) {
      this.selectedIds.update(ids => [...ids, conv.convenioId]);
    }
    if (conv.tasaFijaBs && conv.tasaFijaBs > 0) {
      this.updateTasaDraft(conv.convenioId, conv.tasaFijaBs.toString());
    }
  }

  public retirarTasaFija(convenioId: number): void {
    if (this.confirmingRemoveId() !== convenioId) {
      this.confirmingRemoveId.set(convenioId);
      return;
    }

    this.confirmingRemoveId.set(null);
    this.isSaving.set(true);
    this.conveniosService.removeTasaFija(convenioId).subscribe({
      next: () => {
        this.isSaving.set(false);
        this.feedback.set({
          type: 'success',
          text: 'Convenio retirado de Tasa Fija. Las cuentas históricas conservan su tasa pactada.'
        });
        this.cargarConvenios();
      },
      error: err => {
        this.isSaving.set(false);
        this.feedback.set({
          type: 'error',
          text: extractErrorMessage(err, 'No se pudo retirar el convenio.')
        });
      }
    });
  }

  public cancelarRetiro(): void {
    this.confirmingRemoveId.set(null);
  }

  private parseNumeric(raw: string | number): number {
    const normalized = String(raw ?? '').trim().replaceAll(',', '.');
    if (!normalized) return Number.NaN;
    return Number.parseFloat(normalized);
  }
}
