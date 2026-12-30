import { CommonModule, DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LucideAngularModule, DollarSign, CreditCard, RefreshCcw, AlertCircle, Check, LayoutDashboard, Users, Lock, TrendingUp, TrendingDown, Eye, FileSpreadsheet, FileText, Clock, Wallet, Landmark } from 'lucide-angular';
import { finalize } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import { CajaService, MiTurnoCajaDto, TableroAdminCajaDto, CajaTransaccionesDto, MiTurnoMetodoDto, TableroCajaTurnoDto } from '../../../core/services/caja.service';
import { triggerFileDownload } from '../../../core/utils/file-download.util';

type CajaTab = 'turno' | 'tablero' | 'movimientos';
type DeclarationValue = {
  montoIngreso: number;
  montoVueltos: number;
  tasaCambioAplicada: number;
  numeroLoteReferencia: string;
  observacion: string;
};

@Component({
  selector: 'app-cajas',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, LucideAngularModule, DatePipe, DecimalPipe],
  templateUrl: './cajas.component.html',
  styleUrl: './cajas.component.css'
})
export class CajasComponent implements OnInit {
  readonly auth = inject(AuthService);
  private readonly cajaService = inject(CajaService);

  private loadedCajaId: string | null = null;
  private readonly editedMethods = new Set<string>();

  readonly icons = {
    DollarSign, CreditCard, RefreshCcw, AlertCircle, Check, LayoutDashboard,
    Users, Lock, TrendingUp, TrendingDown, Eye, FileSpreadsheet, FileText, Clock, Wallet, Landmark
  };

  readonly pockets = ['EFECTIVO_FISICO', 'BANCO_DIVISA', 'BANCO_VES'] as const;

  readonly activeTab = signal<CajaTab>('turno');
  readonly isLoading = signal(false);
  readonly actionMessage = signal<string | null>(null);
  readonly errorMessage = signal<string | null>(null);
  readonly miTurno = signal<MiTurnoCajaDto | null>(null);
  readonly dashboard = signal<TableroAdminCajaDto | null>(null);
  readonly transactions = signal<CajaTransaccionesDto | null>(null);
  readonly selectedCajaId = signal<string | null>(null);
  readonly ultimoTurnoCerradoId = signal<string | null>(null);
  readonly mostrarTodosMetodos = signal(false);

  readonly montoInicialUsd = signal(0);
  readonly montoInicialBs = signal(0);
  readonly sedeId = signal('');
  readonly tasaReferencia = signal(0);
  readonly observaciones = signal('');
  readonly consolidarInmediatamente = signal(true);
  readonly declarations = signal<Record<string, DeclarationValue>>({});
  readonly denominations = signal<Record<number, number>>({ 100: 0, 50: 0, 20: 0, 10: 0, 5: 0, 1: 0 });

  readonly desde = signal(this.todayVenezuela());
  readonly hasta = signal(this.todayVenezuela());
  readonly filtroUsuario = signal('');
  readonly filtroEstado = signal('');
  readonly cajaParaForzar = signal<TableroCajaTurnoDto | null>(null);
  readonly motivoAuditoria = signal('');
  readonly selectedCashier = signal('');
  readonly guardiaPreset = signal<'nocturna' | 'diurna' | 'personalizada'>('diurna');
  readonly guardiaFechaHasta = signal(this.todayVenezuela());
  readonly guardiaFechaDesde = signal(this.todayVenezuela());
  readonly guardiaHoraDesde = signal('07:00');
  readonly guardiaHoraHasta = signal('19:00');
  readonly responsableGuardia = signal('');

  readonly isAdmin = computed(() => this.auth.isAdmin() || this.auth.isSupervisor());
  readonly expiredTurnCount = computed(() => this.dashboard()?.turnos.filter(c => c.estadoId === 4).length ?? 0);
  readonly hasExpiredTurns = computed(() => this.expiredTurnCount() > 0);
  readonly pendingConsolidationCount = computed(() =>
    this.dashboard()?.cierresPendientesConsolidarCount
    ?? this.dashboard()?.turnos.filter(c => c.estadoId === 2).length
    ?? 0
  );
  readonly turnoActivo = computed(() => !!this.miTurno()?.cajaId && this.miTurno()?.estadoId === 1);
  readonly turnoVencido = computed(() => this.miTurno()?.estadoId === 4);
  readonly puedeVerEsperado = computed(() => this.miTurno()?.puedeVerEsperado === true);
  readonly totalBilletesUsd = computed(() =>
    Object.entries(this.denominations()).reduce((sum, [value, count]) => sum + Number(value) * Number(count || 0), 0)
  );
  readonly metodosActivosCount = computed(() =>
    (this.miTurno()?.metodos || []).filter(m => this.methodHasActivity(m)).length
  );
  readonly metodosOcultosEnCeroCount = computed(() => {
    const total = this.miTurno()?.metodos?.length ?? 0;
    return Math.max(0, total - this.metodosActivosCount());
  });
  readonly visiblePockets = computed(() =>
    this.pockets.filter(p => this.hasVisibleMethodsInPocket(p))
  );
  readonly diferenciaVisible = computed(() => {
    const turn = this.miTurno();
    if (!turn?.puedeVerEsperado || turn.totalEsperadoBaseUsd == null) return null;
    const declaredBase = (turn.metodos || []).reduce((sum, method) => {
      const v = this.getDeclaration(method.metodoPagoId);
      const amount = method.esVuelto ? -v.montoVueltos : v.montoIngreso - v.montoVueltos;
      const rate = method.monedaCodigo === 'USD' ? 1 : (v.tasaCambioAplicada || this.tasaReferencia() || turn.tasaReferenciaCierre || 1);
      return sum + (method.monedaCodigo === 'USD' ? amount : amount / rate);
    }, 0);
    return declaredBase - turn.totalEsperadoBaseUsd;
  });

  constructor() {
    this.initDefaultGuardiaWindow();
  }

  ngOnInit(): void {
    this.consolidarInmediatamente.set(this.isAdmin());
    this.cargarMiTurno();
    if (this.isAdmin()) this.cargarTablero();
  }

  private todayVenezuela(): string {
    return new Date().toLocaleDateString('en-CA', { timeZone: 'America/Caracas' });
  }

  private currentHourVenezuela(): number {
    const hourText = new Date().toLocaleTimeString('en-GB', {
      timeZone: 'America/Caracas',
      hour: '2-digit',
      hour12: false
    });
    const parsed = Number.parseInt(hourText, 10);
    return Number.isFinite(parsed) ? parsed : 12;
  }

  private initDefaultGuardiaWindow(): void {
    const today = this.todayVenezuela();
    const hour = this.currentHourVenezuela();
    if (hour >= 7 && hour < 19) {
      this.guardiaPreset.set('diurna');
      this.guardiaFechaDesde.set(today);
      this.guardiaFechaHasta.set(today);
      this.guardiaHoraDesde.set('07:00');
      this.guardiaHoraHasta.set('19:00');
    } else if (hour >= 19) {
      const tomorrow = this.addCalendarDays(today, 1);
      this.guardiaPreset.set('nocturna');
      this.guardiaFechaDesde.set(today);
      this.guardiaFechaHasta.set(tomorrow);
      this.guardiaHoraDesde.set('19:00');
      this.guardiaHoraHasta.set('07:00');
    } else {
      this.guardiaPreset.set('nocturna');
      this.guardiaFechaDesde.set(this.addCalendarDays(today, -1));
      this.guardiaFechaHasta.set(today);
      this.guardiaHoraDesde.set('19:00');
      this.guardiaHoraHasta.set('07:00');
    }
  }

  private addCalendarDays(value: string, days: number): string {
    const [year, month, day] = value.split('-').map(Number);
    const date = new Date(Date.UTC(year, month - 1, day + days));
    return `${date.getUTCFullYear()}-${String(date.getUTCMonth() + 1).padStart(2, '0')}-${String(date.getUTCDate()).padStart(2, '0')}`;
  }

  onGuardiaPresetChange(preset: 'nocturna' | 'diurna' | 'personalizada'): void {
    this.guardiaPreset.set(preset);
    const fechaCierre = this.guardiaFechaHasta();
    if (preset === 'nocturna') {
      this.guardiaFechaDesde.set(this.addCalendarDays(fechaCierre, -1));
      this.guardiaHoraDesde.set('19:00');
      this.guardiaHoraHasta.set('07:00');
    } else if (preset === 'diurna') {
      this.guardiaFechaDesde.set(fechaCierre);
      this.guardiaHoraDesde.set('07:00');
      this.guardiaHoraHasta.set('19:00');
    }
  }

  onGuardiaFechaHastaChange(fecha: string): void {
    this.guardiaFechaHasta.set(fecha);
    if (this.guardiaPreset() !== 'personalizada') {
      this.onGuardiaPresetChange(this.guardiaPreset());
    }
  }

  toggleMostrarTodosMetodos(): void {
    this.mostrarTodosMetodos.update(v => !v);
  }

  methodHasActivity(method: MiTurnoMetodoDto): boolean {
    if (method.tieneMovimientos === true) return true;
    const espIngreso = Math.abs(Number(method.esperadoIngresoOriginal ?? 0));
    const espVuelto = Math.abs(Number(method.esperadoVueltosOriginal ?? 0));
    const espNeto = Math.abs(Number(method.esperadoNetoOriginal ?? 0));
    if (espIngreso > 0.0001 || espVuelto > 0.0001 || espNeto > 0.0001) return true;

    const decl = this.declarations()[method.metodoPagoId];
    if (decl && (Math.abs(Number(decl.montoIngreso || 0)) > 0.0001 || Math.abs(Number(decl.montoVueltos || 0)) > 0.0001)) {
      return true;
    }
    return false;
  }

  isMethodVisibleInPocket(method: MiTurnoMetodoDto, pocket: string): boolean {
    if (!this.isMethodInPocket(method, pocket)) return false;
    return this.mostrarTodosMetodos() || this.methodHasActivity(method);
  }

  hasVisibleMethodsInPocket(pocket: string): boolean {
    return (this.miTurno()?.metodos || []).some(m => this.isMethodVisibleInPocket(m, pocket));
  }

  trasladarEsperadoADeclarado(): void {
    const turn = this.miTurno();
    if (!turn?.puedeVerEsperado) return;
    const tasa = this.tasaReferencia() || turn.tasaReferenciaCierre || 0;
    const next: Record<string, DeclarationValue> = {};
    for (const method of turn.metodos || []) {
      const prev = this.getDeclaration(method.metodoPagoId);
      next[method.metodoPagoId] = this.buildDefaultDeclaration(method, true, tasa, prev);
    }
    this.editedMethods.clear();
    this.declarations.set(next);
  }

  private buildDefaultDeclaration(
    method: MiTurnoMetodoDto,
    puedeVerEsperado: boolean,
    tasaBase: number,
    prev?: DeclarationValue
  ): DeclarationValue {
    const defaultRate = method.monedaCodigo === 'USD' ? 1 : (prev?.tasaCambioAplicada || tasaBase || 0);
    if (!puedeVerEsperado) {
      return {
        montoIngreso: prev?.montoIngreso ?? 0,
        montoVueltos: prev?.montoVueltos ?? 0,
        tasaCambioAplicada: defaultRate,
        numeroLoteReferencia: prev?.numeroLoteReferencia ?? '',
        observacion: prev?.observacion ?? ''
      };
    }

    return {
      montoIngreso: method.esVuelto ? 0 : Math.max(0, Number(method.esperadoIngresoOriginal ?? 0)),
      montoVueltos: method.esVuelto ? Math.max(0, Number(method.esperadoVueltosOriginal ?? 0)) : 0,
      tasaCambioAplicada: defaultRate,
      numeroLoteReferencia: prev?.numeroLoteReferencia ?? '',
      observacion: prev?.observacion ?? ''
    };
  }

  exportarCierreGuardiaCaja(cajaId: string): void {
    if (!cajaId) return;
    this.isLoading.set(true);
    this.clearMessages();
    this.cajaService.exportCierreGuardia({ cajaId }).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: blob => triggerFileDownload(blob, `Cierre_Guardia_Caja_${cajaId}.xlsx`),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo exportar el cierre de guardia.'))
    });
  }

  exportarCierreGuardiaRango(): void {
    const fechaDesde = this.guardiaFechaDesde();
    const fechaHasta = this.guardiaFechaHasta();
    if (!fechaDesde || !fechaHasta) {
      this.errorMessage.set('Debes indicar las fechas de la guardia.');
      return;
    }

    this.isLoading.set(true);
    this.clearMessages();
    this.cajaService.exportCierreGuardia({
      fechaDesde,
      horaDesde: this.guardiaHoraDesde(),
      fechaHasta,
      horaHasta: this.guardiaHoraHasta(),
      usuarioId: this.filtroUsuario() || undefined,
      responsableGuardia: this.responsableGuardia().trim() || undefined
    }).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: blob => triggerFileDownload(blob, `Cierre_Guardia_${fechaHasta}.xlsx`),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo exportar el cierre de guardia por rango.'))
    });
  }

  getDeclaration(methodId: string): DeclarationValue {
    return this.declarations()[methodId] ?? {
      montoIngreso: 0,
      montoVueltos: 0,
      tasaCambioAplicada: 0,
      numeroLoteReferencia: '',
      observacion: ''
    };
  }

  updateDeclaration(methodId: string, field: keyof DeclarationValue, value: string | number): void {
    this.editedMethods.add(methodId);
    this.declarations.update(current => ({
      ...current,
      [methodId]: {
        ...this.getDeclaration(methodId),
        [field]: typeof value === 'string' && field !== 'numeroLoteReferencia' && field !== 'observacion'
          ? Number(value || 0) : value
      }
    }));
  }

  updateDenomination(faceValue: number, value: number): void {
    this.denominations.update(current => ({ ...current, [faceValue]: Math.max(0, Math.floor(value || 0)) }));
  }

  cargarMiTurno(): void {
    this.isLoading.set(true);
    this.cajaService.getMiTurno().pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: turn => {
        const incomingCajaId = turn.cajaId ?? null;
        const isNewTurnContext = incomingCajaId !== this.loadedCajaId;
        if (isNewTurnContext) {
          this.loadedCajaId = incomingCajaId;
          this.editedMethods.clear();
          this.mostrarTodosMetodos.set(false);
          this.observaciones.set('');
        }

        this.miTurno.set(turn);
        this.cajaService.isCajaAbierta.set(turn.estadoId === 1);
        const tasa = turn.tasaReferenciaCierre || 0;
        this.tasaReferencia.set(tasa);

        const next: Record<string, DeclarationValue> = {};
        for (const method of turn.metodos || []) {
          const prev = isNewTurnContext ? undefined : this.declarations()[method.metodoPagoId];
          if (!isNewTurnContext && this.editedMethods.has(method.metodoPagoId) && prev) {
            next[method.metodoPagoId] = prev;
          } else {
            next[method.metodoPagoId] = this.buildDefaultDeclaration(method, turn.puedeVerEsperado === true, tasa, prev);
          }
        }
        this.declarations.set(next);
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo consultar el turno de caja.'))
    });
  }

  abrirMiTurno(): void {
    this.isLoading.set(true);
    this.clearMessages();
    this.ultimoTurnoCerradoId.set(null);
    this.cajaService.abrirCaja({
      montoInicialDivisa: Math.max(0, Number(this.montoInicialUsd() || 0)),
      montoInicialBs: Math.max(0, Number(this.montoInicialBs() || 0)),
      sedeId: this.sedeId() || null
    }).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: () => {
        this.actionMessage.set('Turno de caja abierto correctamente.');
        this.cargarMiTurno();
        if (this.isAdmin()) this.cargarTablero();
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo abrir el turno.'))
    });
  }

  cerrarMiTurno(): void {
    const turn = this.miTurno();
    if (!turn?.cajaId) return;

    const closedId = turn.cajaId;
    const declaraciones = (turn.metodos || []).map(method => {
      const value = this.getDeclaration(method.metodoPagoId);
      return {
        metodoPagoId: method.metodoPagoId,
        metodoPago: method.metodoPago,
        montoIngreso: method.esVuelto ? 0 : value.montoIngreso,
        montoVueltos: method.esVuelto ? value.montoVueltos : value.montoVueltos,
        tasaCambioAplicada: value.tasaCambioAplicada,
        numeroLoteReferencia: value.numeroLoteReferencia || null,
        observacion: value.observacion || null
      };
    });

    this.isLoading.set(true);
    this.clearMessages();
    const consolidado = this.consolidarInmediatamente() && this.isAdmin();
    this.cajaService.cerrarCaja({
      cajaId: closedId,
      declaraciones,
      denominacionesUsd: this.denominations(),
      tasaReferenciaCierre: this.tasaReferencia() || turn.tasaReferenciaCierre,
      observaciones: this.observaciones(),
      consolidarInmediatamente: consolidado
    }).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: result => {
        this.ultimoTurnoCerradoId.set(result?.cajaId || closedId);
        const totalDeclarado = Number(result?.totalDeclaradoBaseUSD ?? result?.totalIngresosUSD ?? 0).toFixed(2);
        const diferencia = Number(result?.diferenciaBaseUSD ?? 0).toFixed(2);
        const destino = consolidado ? 'consolidado en bóveda' : 'trasladado al tablero administrativo';
        this.actionMessage.set(
          `Cierre de turno registrado y ${destino}. Declarado: $${totalDeclarado} USD · Diferencia: $${diferencia} USD.`
        );
        this.cargarMiTurno();
        if (this.isAdmin()) this.cargarTablero();
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo registrar el arqueo.'))
    });
  }

  irATablero(): void {
    if (!this.isAdmin()) return;
    this.activeTab.set('tablero');
    this.cargarTablero();
  }

  cargarTablero(): void {
    if (!this.isAdmin()) return;
    this.isLoading.set(true);
    this.cajaService.getTableroAdmin(
      this.desde(), this.hasta(),
      this.filtroUsuario() || undefined,
      undefined,
      this.filtroEstado() ? Number(this.filtroEstado()) : undefined
    ).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: result => this.dashboard.set(result),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo cargar el tablero administrativo.'))
    });
  }

  verTransacciones(cajaId: string): void {
    this.selectedCajaId.set(cajaId);
    this.activeTab.set('movimientos');
    this.isLoading.set(true);
    this.cajaService.getTransacciones(cajaId).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: result => this.transactions.set(result),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudieron cargar los movimientos del turno.'))
    });
  }

  consolidarTurno(caja: TableroCajaTurnoDto): void {
    this.isLoading.set(true);
    this.clearMessages();
    this.cajaService.consolidarCaja(caja.cajaId).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: () => {
        this.actionMessage.set(`Turno de ${caja.usuario} consolidado en bóveda correctamente.`);
        this.cargarTablero();
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo consolidar el turno.'))
    });
  }

  consolidarTodosPendientes(): void {
    if (!this.isAdmin()) return;
    this.isLoading.set(true);
    this.clearMessages();
    this.cajaService.consolidarTodasLasCajas().pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: res => {
        const boveda = Number(res?.efectivoEnBoveda ?? 0).toFixed(2);
        this.actionMessage.set(`Turnos pendientes consolidados en bóveda. Efectivo acumulado en bóveda: $${boveda} USD.`);
        this.cargarTablero();
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudieron consolidar los turnos pendientes.'))
    });
  }

  iniciarForzarCierre(caja: TableroCajaTurnoDto): void {
    this.cajaParaForzar.set(caja);
    this.motivoAuditoria.set('');
  }

  cancelarForzarCierre(): void {
    this.cajaParaForzar.set(null);
    this.motivoAuditoria.set('');
  }

  confirmarForzarCierre(): void {
    const caja = this.cajaParaForzar();
    const motivo = this.motivoAuditoria().trim();
    if (!caja || !motivo) {
      this.errorMessage.set('Debes indicar el motivo de auditoría para forzar el cierre.');
      return;
    }
    this.isLoading.set(true);
    this.clearMessages();
    this.cajaService.forzarCierreCaja(caja.cajaId, motivo).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: () => {
        this.cajaParaForzar.set(null);
        this.actionMessage.set(`Cierre forzado registrado para ${caja.usuario}.`);
        this.cargarTablero();
      },
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo forzar el cierre.'))
    });
  }

  descargarActa(cajaId: string): void {
    this.isLoading.set(true);
    this.cajaService.getActaPdf(cajaId).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: blob => triggerFileDownload(blob, `Acta_Cierre_Caja_${cajaId}.pdf`),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo descargar el acta PDF.'))
    });
  }

  exportarAuditoria(): void {
    this.isLoading.set(true);
    this.cajaService.exportExcelCashClosing(undefined, this.desde(), true).pipe(finalize(() => this.isLoading.set(false))).subscribe({
      next: blob => triggerFileDownload(blob, `Auditoria_Caja_${this.desde()}.xlsx`),
      error: err => this.errorMessage.set(this.errorText(err, 'No se pudo exportar la auditoría.'))
    });
  }

  abrirActaDesdeMiTurno(): void {
    const cajaId = this.miTurno()?.cajaId || this.ultimoTurnoCerradoId();
    if (cajaId) this.descargarActa(cajaId);
  }

  pocketTitle(pocket: string): string {
    if (pocket === 'EFECTIVO_FISICO') return '1 · Efectivo físico';
    if (pocket === 'BANCO_DIVISA') return '2 · Bancos y medios digitales USD';
    return '3 · Bancos y medios digitales VES';
  }

  currencyLabel(code: string): string {
    switch ((code || '').toUpperCase()) {
      case 'USD': return '$';
      case 'VES': return 'Bs.';
      case 'EUR': return '€';
      case 'COP': return 'COP';
      case 'ARS': return 'ARS';
      default: return code || '';
    }
  }

  isMethodInPocket(method: MiTurnoMetodoDto, pocket: string): boolean {
    return method.categoriaBolsillo === pocket;
  }

  private clearMessages(): void {
    this.errorMessage.set(null);
    this.actionMessage.set(null);
  }

  private errorText(error: any, fallback: string): string {
    return error?.error?.error || error?.error?.Error || error?.error?.message || error?.message || fallback;
  }
}
