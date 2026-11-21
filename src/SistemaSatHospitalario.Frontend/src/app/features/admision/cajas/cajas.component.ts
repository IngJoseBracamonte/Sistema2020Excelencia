import { Component, inject, signal, OnInit, computed, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { 
  LucideAngularModule, 
  DollarSign, 
  CreditCard, 
  RefreshCcw, 
  AlertCircle, 
  Check, 
  LayoutDashboard, 
  Users, 
  Lock,
  TrendingUp,
  TrendingDown,
  MoreVertical,
  Eye,
  Settings,
  HelpCircle,
  FileSpreadsheet
} from 'lucide-angular';
import { CajaService, ResumenCajaGlobalDto, CajaSummaryDto, DailyClosingReport } from '../../../core/services/caja.service';
import { AuthService } from '../../../core/services/auth.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { SettingsService } from '../../../core/services/settings.service';
import { triggerFileDownload } from '../../../core/utils/file-download.util';
import { Subscription } from 'rxjs';

@Component({
  selector: 'app-cajas',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, RouterLink, LucideAngularModule],
  templateUrl: './cajas.component.html',
  styleUrl: './cajas.component.css'
})
export class CajasComponent implements OnInit, OnDestroy {
  readonly icons = {
    DollarSign,
    CreditCard,
    RefreshCcw,
    AlertCircle,
    Check,
    LayoutDashboard,
    Users,
    Lock,
    TrendingUp,
    TrendingDown,
    MoreVertical,
    Eye,
    Settings,
    HelpCircle,
    FileSpreadsheet
  };

  private readonly cajaService = inject(CajaService);
  public readonly authService = inject(AuthService);
  private readonly catalogService = inject(CatalogService);
  private readonly catalogLookup = inject(CatalogLookupService);
  private readonly settingsService = inject(SettingsService);
  private tasaSubscription?: Subscription;

  // Estados Reactivos
  public isLoading = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);
  
  // Data para el Admin
  public resumenCaja = signal<ResumenCajaGlobalDto | null>(null);
  public historialAdmin = signal<CajaSummaryDto | null>(null);
  
  // Data para el Asistente/Cajero
  public personalReport = signal<DailyClosingReport | null>(null);
  public isMiCajaAbierta = signal<boolean>(false);
  
  public isAdministrador = this.authService.isAdmin;
  public tasaCambio = signal<number>(1);

  // Estados de Declaración (Fase 1)
  public paymentMethods = signal<any[]>([]);
  public vueltoMethods = signal<any[]>([]);
  public filterState = signal<string>('TODAS');
  public selectedCajaId = signal<string | null>(null);

  // Confirmación inline de acciones administrativas (sin confirm/alert nativos)
  public pendingCajaConfirm = signal<{ tipo: 'consolidar' | 'forzar'; caja?: any } | null>(null);

  // Cierre de caja en progreso (modal/auditoría)
  public selectedCajaParaAuditar = signal<any>(null);

  private extraerTokensMetodo(item: any): Set<string> {
    const raw = `${item?.value || ''} ${item?.name || ''}`;
    const ignore = new Set(['VUELTO', 'USD', 'BS', 'DE', 'EN', 'BOLIVARES', 'BOLIVAR', 'DOLAR', 'DOLARES']);
    return new Set(
      raw
        .toUpperCase()
        .split(/[\s\-_()/.,$]+/)
        .map(t => t.trim())
        .filter(t => t.length >= 2 && !ignore.has(t))
    );
  }

  private coincidenciaMonedaCatalogo(metodo: any, vuelto: any): boolean {
    if (metodo.grupoMoneda !== undefined && vuelto.grupoMoneda !== undefined) {
      return metodo.grupoMoneda === vuelto.grupoMoneda;
    }
    return Boolean(metodo.isUSD) === Boolean(vuelto.isUSD);
  }

  // Cómputo de la tabla de cierre (En caliente)
  public tableRows = computed(() => {
    const methods = this.paymentMethods();
    const vueltosCatalogo = this.vueltoMethods();
    const report = this.personalReport();
    const vueltosUsados = new Set<string>();

    return methods.map((m, idx) => {
      const esperadoIngreso = report?.desgloseMetodos?.find(
        d => d.metodo === m.value || d.metodo === m.name
      )?.montoMonedaOriginal || 0;

      const disponiblesMismaMoneda = vueltosCatalogo.filter(
        v => !vueltosUsados.has(v.value || v.name) && this.coincidenciaMonedaCatalogo(m, v)
      );
      const tokensMetodo = this.extraerTokensMetodo(m);
      let vueltosAsociados = disponiblesMismaMoneda.filter(v => {
        const tokensV = this.extraerTokensMetodo(v);
        return Array.from(tokensV).some(t => tokensMetodo.has(t));
      });

      const restantesMismaMoneda = methods.slice(idx).filter(x => this.coincidenciaMonedaCatalogo(m, x)).length;
      if (vueltosAsociados.length === 0 && restantesMismaMoneda === 1 && disponiblesMismaMoneda.length === 1) {
        vueltosAsociados = disponiblesMismaMoneda;
      }

      vueltosAsociados.forEach(v => vueltosUsados.add(v.value || v.name));

      const esperadoVueltoAbs = vueltosAsociados.reduce((acc, v) => {
        const match = report?.desgloseMetodos?.find(d => d.metodo === v.value || d.metodo === v.name);
        return acc + Math.abs(match?.montoMonedaOriginal || 0);
      }, 0);

      const totalEsperado = esperadoIngreso - esperadoVueltoAbs;

      return {
        value: m.value,
        name: m.name,
        isUSD: m.isUSD,
        montoIngreso: esperadoIngreso,
        montoVueltos: esperadoVueltoAbs,
        totalDeclarado: totalEsperado,
        esperadoIngreso,
        esperadoVuelto: esperadoVueltoAbs,
        totalEsperado,
        diferencia: 0
      };
    });
  });

  // Filtro de cierres reactivo (3FN: usa códigos del catálogo EstadosCaja)
  public cierresFiltrados = computed(() => {
    const list = this.historialAdmin()?.cierres || [];
    const filter = this.filterState();
    if (filter === 'TODAS') return list;

    // Mapear filtro a código de catálogo (fallback a texto legacy si el catálogo no cargó)
    const estados = this.catalogLookup.estadosCaja();
    const codigoAbierta = estados.find(e => e.codigo === 'ABIERTA')?.nombre ?? 'Abierta';
    const codigoCerradaPorAsistente = estados.find(e => e.codigo === 'CERRADA_POR_ASISTENTE')?.nombre ?? 'CerradaPorAsistente';
    const codigoCerrada = estados.find(e => e.codigo === 'CERRADA')?.nombre ?? 'Cerrada';

    if (filter === 'ABIERTAS') return list.filter(c => c.estado === codigoAbierta);
    if (filter === 'PENDIENTES') return list.filter(c => c.estado === codigoCerradaPorAsistente);
    if (filter === 'CONSOLIDADAS') return list.filter(c => c.estado === codigoCerrada);
    return list;
  });

  public totalIngresadoUSD = computed(() => {
    const rows = this.tableRows();
    const tasa = this.tasaCambio();
    return rows.reduce((acc, row) => {
      if (row.isUSD) {
        return acc + row.totalDeclarado;
      }
      return acc + (tasa > 0 ? row.totalDeclarado / tasa : 0);
    }, 0);
  });

  public totalCobradoUSD = computed(() => {
    const rows = this.tableRows();
    const tasa = this.tasaCambio();
    return rows.reduce((acc, row) => {
      if (row.isUSD) {
        return acc + row.totalEsperado;
      }
      return acc + (tasa > 0 ? row.totalEsperado / tasa : 0);
    }, 0);
  });

  public diferenciaUSD = computed(() => {
    return this.totalIngresadoUSD() - this.totalCobradoUSD();
  });

  ngOnInit() {
    this.checkStatus();
    this.loadCatalogMethods();
    // 3FN: cargar catálogo de estados de caja para filtros
    this.catalogLookup.loadEstadosCaja().subscribe();
    
    // Escuchar la tasa de cambio en vivo
    this.settingsService.refreshTasa();
    this.tasaSubscription = this.settingsService.tasa$.subscribe(tasa => {
      if (tasa > 0) this.tasaCambio.set(tasa);
    });

    if (this.isAdministrador()) {
      this.refrescarAdmin();
    }
  }

  ngOnDestroy() {
    this.tasaSubscription?.unsubscribe();
  }

  loadCatalogMethods() {
    this.catalogService.getPaymentMethods().subscribe({
      next: (res) => {
        const methods = res.filter(x => !x.isVuelto);
        const vueltos = res.filter(x => x.isVuelto);
        this.paymentMethods.set(methods);
        this.vueltoMethods.set(vueltos);
      }
    });
  }

  checkStatus() {
    this.cajaService.getPersonalReport().subscribe({
      next: (res) => {
        this.personalReport.set(res);
        this.isMiCajaAbierta.set(res.isCajaAbierta);
      },
      error: (err) => console.log("Usuario sin actividad hoy todavía.")
    });
  }

  cerrarMiCaja() {
    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.actionMessage.set(null);

    // Mapear los inputs al DTO esperado por el backend
    const payload = this.tableRows().map(row => ({
      metodoPago: row.value,
      montoIngreso: row.montoIngreso,
      montoVueltos: row.montoVueltos
    }));

    this.cajaService.cerrarCaja(payload).subscribe({
      next: (res: any) => {
        const summary = `Cierre Exitoso. Total Recaudado: $${res.totalIngresosUSD.toFixed(2)}. Usuario: ${res.usuario}`;
        this.actionMessage.set(summary);
        
        this.isMiCajaAbierta.set(false);
        this.isLoading.set(false);
        this.checkStatus();
      },
      error: (err: any) => {
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al cerrar su caja.');
        this.isLoading.set(false);
      }
    });
  }

  refrescarAdmin() {
    if (!this.isAdministrador()) return;
    this.cajaService.obtenerResumenDiario().subscribe(res => this.resumenCaja.set(res));
    this.cajaService.obtenerHistorial().subscribe(res => {
      this.historialAdmin.set(res);
    });
  }

  consolidarCajas() {
    this.errorMessage.set(null);
    this.pendingCajaConfirm.set({ tipo: 'consolidar' });
  }

  forzarCierre(caja: any) {
    this.errorMessage.set(null);
    this.pendingCajaConfirm.set({ tipo: 'forzar', caja });
  }

  cancelarAccionCaja() {
    this.pendingCajaConfirm.set(null);
  }

  confirmarAccionCaja() {
    const pending = this.pendingCajaConfirm();
    if (!pending) return;

    this.pendingCajaConfirm.set(null);
    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.actionMessage.set(null);

    if (pending.tipo === 'consolidar') {
      this.cajaService.consolidarTodasLasCajas().subscribe({
        next: (res: any) => {
          this.actionMessage.set(`¡Cierre Total Consolidado Ejecutado! Total Recaudado: $${res.totalRecaudado.toFixed(2)} USD.`);
          this.refrescarAdmin();
          this.isLoading.set(false);
        },
        error: (err: any) => {
          this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al consolidar las cajas.');
          this.isLoading.set(false);
        }
      });
      return;
    }

    const caja = pending.caja;
    if (!caja) {
      this.isLoading.set(false);
      return;
    }

    this.cajaService.forzarCierreCaja(caja.id).subscribe({
      next: () => {
        this.actionMessage.set(`¡Cierre forzado exitosamente para la caja de ${caja.usuario}!`);
        this.refrescarAdmin();
        this.isLoading.set(false);
      },
      error: (err: any) => {
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al forzar el cierre de la caja.');
        this.isLoading.set(false);
      }
    });
  }

  auditarCaja(caja: any) {
    const desglose = this.obtenerDesglose(caja);
    if (desglose.length === 0) {
      this.errorMessage.set("Esta caja no cuenta con una declaración detallada (es un cierre del sistema anterior o incompleto).");
      return;
    }
    this.errorMessage.set(null);
    this.selectedCajaParaAuditar.set({
      ...caja,
      desglose
    });
  }

  cerrarAuditoria() {
    this.selectedCajaParaAuditar.set(null);
  }

  exportarAuditoria(userId?: string) {
    this.isLoading.set(true);
    const dateStr = new Date().toISOString().split('T')[0];
    
    this.cajaService.exportExcelCashClosing(userId, dateStr, true).subscribe({
      next: (blob) => {
        const label = userId || 'Global';
        triggerFileDownload(blob, `Auditoria_Caja_${label}_${dateStr}.xlsx`);
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
        this.errorMessage.set("Error al exportar Excel de auditoría");
      }
    });
  }

  exportarMiCaja() {
    const user = this.authService.currentUser();
    if (!user) return;
    
    this.isLoading.set(true);
    const dateStr = new Date().toISOString().split('T')[0];
    
    this.cajaService.exportExcelCashClosing(user.username, dateStr, false).subscribe({
      next: (blob) => {
        triggerFileDownload(blob, `Cierre_Caja_${user.username}_${dateStr}.xlsx`);
        this.isLoading.set(false);
      },
      error: () => {
        this.isLoading.set(false);
        this.errorMessage.set("Error al exportar su reporte de caja");
      }
    });
  }

  toggleCajaDetalle(cajaId: string) {
    if (this.selectedCajaId() === cajaId) {
      this.selectedCajaId.set(null);
    } else {
      this.selectedCajaId.set(cajaId);
    }
  }

  obtenerDesglose(caja: any): any[] {
    if (Array.isArray(caja.declaraciones) && caja.declaraciones.length > 0) {
      return caja.declaraciones;
    }
    if (!caja.declaracionCierreJson) return [];
    try {
      return JSON.parse(caja.declaracionCierreJson);
    } catch {
      return [];
    }
  }
}
