import { environment } from '../../../../environments/environment';


import { CurrencyBsPipe } from '../../../shared/pipes/currency-bs.pipe';
import { Component, inject, signal, computed, effect, untracked, ViewChild } from '@angular/core';
import { PermissionService } from '../../../core/services/permission.service';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';

import { firstValueFrom } from 'rxjs';

import { FacturacionService, CargarServicioACuentaRequest } from '../../../core/services/facturacion.service';
import { AuthService } from '../../../core/services/auth.service';
import { SpecialtyService } from '../../../core/services/specialty.service';
import { ActivatedRoute } from '@angular/router';
import { CatalogService } from '../../../core/services/catalog.service';
import { CatalogItem } from '../../../core/models/priced-item.model';
import { BillingFacadeService } from '../../../core/services/billing-facade.service';
import { PatientSelectorComponent } from '../../../shared/components/patient-selector/patient-selector.component';
import { ServiceCatalogComponent } from './components/service-catalog/service-catalog.component';
import { BillingCartComponent } from './components/billing-cart/billing-cart.component';
import { PaymentModuleComponent } from './components/payment-module/payment-module.component';
import { PatientService, PatientRecord } from '../../../core/services/patient.service';
import { CajaService } from '../../../core/services/caja.service';
import { PrintService } from '../../../core/services/print.service';
import { ServerTimeService, toLocalDateInputValue } from '../../../core/services/server-time.service';
import { ConveniosService } from '../../../core/services/convenios.service';
import { SettingsService } from '../../../core/services/settings.service';
import { generateSecureUuid } from '../../../core/utils/secure-id';
import { resolverDetallesInformeServicio, esEstudioTecnico, permiteRepeticionEnCarrito, hayInformeEnCuenta, contarInformesEnCuenta, hayInformeSinAsignarEnCuenta, esServicioInforme, buscarServicioInformeCatalogo } from '../../../core/utils/servicio-informe.resolver';
import { CatalogItemClassifier } from '../../../core/utils/catalog-item-classifier';
import { TipoServicioEnum } from '../../../core/models/tipo-servicio.enum';
import { TIPO_INGRESO, esTipoIngresoAcumulativo } from '../../../core/constants/tipo-ingreso.constants';
import { ACCIONES_CIERRE, AccionCierreType } from '../../../core/constants/billing-action.constants';
import { resolveItemPriceBs, resolveItemPriceUsd } from '../../../core/utils/currency.util';
import { openBlobInNewTab } from '../../../core/utils/file-download.util';
import { buildCompromisoDto, formatTelefonoVenezolano } from '../../../core/utils/compromiso-pdf.util';
import { extractErrorMessage } from '../../../core/utils/error-handler.util';
import { SupervisorAuthDialogComponent } from '../../../shared/components/supervisor-auth-dialog/supervisor-auth-dialog.component';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  LucideAngularModule,
  CreditCard,
  RefreshCcw,
  Check,
  Plus,
  User,
  Calendar,
  Search,
  Package,
  Clock,
  SearchX,
  Info,
  ChevronRight,
  Trash2,
  X,
  UserPlus,
  Phone,
  Mail,
  Layout,
  ShieldAlert,
  Shield,
  ShieldCheck,
  FileText,
  CalendarCheck,
  Edit3,
  Sparkles
} from 'lucide-angular';

@Component({
  selector: 'app-facturacion',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    LucideAngularModule,
    CurrencyBsPipe,
    PatientSelectorComponent,
    ServiceCatalogComponent,
    BillingCartComponent,
    PaymentModuleComponent,
    SupervisorAuthDialogComponent,
    PageHeaderComponent
  ],
  templateUrl: './facturacion.component.html',
  styleUrl: './facturacion.component.css'
})
export class FacturacionComponent {
  public readonly systemVersion = environment.systemVersion;
  readonly icons = {
    CreditCard,
    RefreshCcw,
    Check,
    Plus,
    User,
    Calendar,
    Search,
    Package,
    Clock,
    SearchX,
    Info,
    ChevronRight,
    Trash2,
    X,
    UserPlus,
    Phone,
    Mail,
    Layout,
    ShieldAlert,
    Shield,
    ShieldCheck,
    FileText,
    CalendarCheck,
    Edit3,
    Sparkles
  };
  private readonly facturacionService = inject(FacturacionService);
  private readonly authService = inject(AuthService);
  private readonly specialtyService = inject(SpecialtyService);
  private readonly catalogService = inject(CatalogService);
  private readonly patientService = inject(PatientService);
  private readonly cajaService = inject(CajaService);
  private readonly printService = inject(PrintService);
  private readonly conveniosService = inject(ConveniosService);
  private readonly settingsService = inject(SettingsService);
  public readonly billingFacade = inject(BillingFacadeService);
  public readonly permissionService = inject(PermissionService);
  private readonly route = inject(ActivatedRoute);
  private readonly serverTimeService = inject(ServerTimeService);

  @ViewChild('supervisorDialog') supervisorDialog!: SupervisorAuthDialogComponent;
  @ViewChild('billingCart') billingCart!: BillingCartComponent;

  // --- Estados de Facturación y Usuario (Senior Design Patterns) ---
  public user = this.authService.currentUser;
  public isAdmin = this.authService.isAdmin;
  public isParticularAssistant = this.authService.isParticularAssistant;
  public isInsuranceAssistant = this.authService.isInsuranceAssistant;
  public isRxAssistant = this.authService.isRxAssistant;
  public isHospitalAssistant = this.authService.isHospitalAssistant;
  public isEmergencyAssistant = this.authService.isEmergencyAssistant;

  // --- Estados del Wizard (SSoT) ---
  public currentStep = signal<number>(1);
  public isAssistantOnly = computed(() => 
    (this.isHospitalAssistant() || this.isEmergencyAssistant()) && !this.permissionService.can('Permissions.Facturacion.Particular')
  );
  public maxSteps = computed(() => (this.tipoIngreso() === TIPO_INGRESO.PARTICULAR || this.isAssistantOnly()) ? 2 : 3);

  // --- Estados de Cuenta y Carrito (Delegados al Facade V11.1 Guid) ---
  public pacienteId = signal<string | null>(null);
  public selectedPatientData = signal<PatientRecord | null>(null);
  public pacienteSeleccionado = computed(() => !!this.pacienteId());

  public cuentaId = this.billingFacade.cuentaId;
  public carritoLocal = this.billingFacade.carritoLocal;
  public serviciosEnBackend = this.billingFacade.serviciosEnBackend;
  public pagos = this.billingFacade.pagos;
  public serviciosCargados = this.billingFacade.serviciosCargados;
  public totalCargadoUSD = this.billingFacade.totalCargadoUSD;
  public totalCargadoBS = this.billingFacade.totalCargadoBS;

  public tipoIngreso = signal<string>(TIPO_INGRESO.PARTICULAR);
  public convenioId = signal<number | null>(null);
  public modalidadIngreso = signal<'Particular' | 'Convenio'>('Particular');
  public tasaCambioDia = this.billingFacade.tasaCambioDia;
  public editandoTasa = signal<boolean>(false);
  public tasaEditValue = signal<number>(0);

  // --- Catálogos y Búsqueda (Delegados al Facade V7.0) ---
  public especialidades = this.billingFacade.especialidades;
  public medicosFiltrados = this.billingFacade.medicosFiltrados;
  public serviciosFiltradosPorRol = this.billingFacade.serviciosFiltrados;
  public searchTermServicio = this.billingFacade.searchTermServicio;
  public selectedEspecialidad = this.billingFacade.selectedEspecialidad;
  public selectedMedicoId = this.billingFacade.selectedMedicoId;
  public suggestedServices = signal<CatalogItem[]>([]);
  public convenios = signal<any[]>([]);
  public selectedConvenioNombre = computed(() => {
    const id = this.convenioId();
    if (!id) return '';
    const c = this.convenios().find(x => x.id === id || x.Id === id);
    return c ? (c.nombre || c.Nombre || '') : '';
  });
  public isPdvsaConvenio = computed(() => {
    const nombre = this.selectedConvenioNombre();
    return nombre.toUpperCase().includes('PDVSA');
  });

  // --- Sugerencias Dinámicas (Fase 12.5 Refactored) ---
  public showSuggestionModal = signal<boolean>(false);
  public activeSuggestions = signal<CatalogItem[]>([]);
  public selectedSuggestions = signal<Record<string, boolean>>({});

  // --- Modal Explícito por Estudio de Imagenología (RX / Tomografía 1 a 1) ---
  public showImagingInformeModal = signal<boolean>(false);
  public pendingImagingService = signal<CatalogItem | null>(null);
  public pendingImagingInformeService = signal<CatalogItem | null>(null);
  public pendingImagingZona = signal<string>('');

  constructor() {
    const localFallbackDate = toLocalDateInputValue();
    this.serverTimeService.getServerDate().subscribe(serverDate => {
      this.serverToday.set(serverDate);
      if (this.fechaCita() === localFallbackDate) {
        this.fechaCita.set(serverDate);
      }
      if (this.newPatientData.fechaNacimiento === localFallbackDate) {
        this.newPatientData = { ...this.newPatientData, fechaNacimiento: serverDate };
      }
    });

    // 1. Sincronización Real-time de Tasa via SignalR
    this.settingsService.tasa$.pipe(takeUntilDestroyed()).subscribe(monto => {
      this.tasaCambioDia.set(monto);
    });

    // 2. Cargar Tasa de Cambio Inicial desde Backend
    this.settingsService.getTasa().pipe(takeUntilDestroyed()).subscribe({
      next: (res) => this.tasaCambioDia.set(res.monto),
      error: () => this.tasaCambioDia.set(36.5) // Fallback
    });

    // 4. Inicialización Reactiva de Estados según QueryParams (Fase 41 - Ultra Robust)
    this.route.queryParams.pipe(takeUntilDestroyed()).subscribe(params => {
      const typeParam = params['type'];
      const oldType = this.tipoIngreso();
      
      if (this.isHospitalAssistant() && !this.isAdmin()) {
        this.tipoIngreso.set(TIPO_INGRESO.HOSPITALIZACION);
      } else if (this.isEmergencyAssistant() && !this.isAdmin()) {
        this.tipoIngreso.set(TIPO_INGRESO.EMERGENCIA);
      } else if (typeParam) {
        this.tipoIngreso.set(typeParam);
      } else if (this.isInsuranceAssistant()) {
        this.tipoIngreso.set(TIPO_INGRESO.SEGURO);
      } else if (this.isParticularAssistant()) {
        this.tipoIngreso.set(TIPO_INGRESO.PARTICULAR);
      }

      // Si el tipo cambió o es la primera carga, reseteamos al paso 1 del flujo correspondiente
      if (typeParam !== oldType || !this.pacienteId()) {
          this.currentStep.set(1);
          this.billingFacade.resetCart();
          
          // Forzar recarga de catálogo con el nuevo contexto
          const currentConv = typeParam === TIPO_INGRESO.SEGURO ? this.convenioId() : null;
          this.refreshCatalog(currentConv);
      }
    });

    // 5. Cargar Especialidades Dinámicas
    this.specialtyService.getAll().pipe(takeUntilDestroyed()).subscribe(res => {
      const active = res.filter(e => e.activo);
      this.billingFacade.especialidades.set(active.map(e => e.nombre));
      this.billingFacade.especialidadesFull.set(active);
    });

    // 6. Cargar Convenios Dinámicos (Pachón Pro)
    this.conveniosService.getAll().pipe(takeUntilDestroyed()).subscribe((res: any[]) => {
      this.convenios.set(res);
    });

    // 7. Cargar Catálogo Inicial
    this.refreshCatalog();

    // 7.1. Asegurar que los Métodos de Pago estén disponibles (Resilience Fix)
    this.billingFacade.reloadPaymentCatalogIfEmpty();

    // 8. Reaccionar a cambios en convenio para actualizar precios (Fase 39)
    effect(() => {
      const convId = this.convenioId();
      this.refreshCatalog(convId);
    });

    // 8.5 Reaccionar a cambios en modalidadIngreso para limpiar convenioId
    effect(() => {
      const mod = this.modalidadIngreso();
      if (mod === TIPO_INGRESO.PARTICULAR) {
        this.convenioId.set(null);
      }
    });

    // 9. Reaccionar a cambios en paciente o tipo de ingreso para cargar cuenta abierta de hospitalización/emergencia (V12.0)
    effect(() => {
      const pId = this.pacienteId();
      const tipo = this.tipoIngreso();
      if (pId && esTipoIngresoAcumulativo(tipo)) {
        setTimeout(() => {
          this.billingFacade.loadOpenAccountForPatient(pId, tipo).subscribe({
            next: (cuenta) => {
              if (cuenta) {
                this.actionMessage.set(`Cuenta de ${tipo} abierta recuperada y enlazada.`);
                if (cuenta.convenioId) {
                  this.convenioId.set(cuenta.convenioId);
                  this.modalidadIngreso.set('Convenio');
                } else {
                  this.convenioId.set(null);
                  this.modalidadIngreso.set(TIPO_INGRESO.PARTICULAR as any);
                }
              }
            },
            error: () => {
              this.errorMessage.set(`Error al intentar recuperar la cuenta de ${tipo} del paciente.`);
            }
          });
        });
      }
    });
  }

  // Resolución de consulta únicamente mediante el vínculo explícito persistido.
  private resolveConsultationsForSpecialty(esp: string | null | undefined): CatalogItem[] {
    if (!esp) return [];
    const specialty = this.billingFacade.especialidadesFull()?.find((e: any) => e.nombre === esp);
    const defaultId = specialty?.servicioConsultaDefaultId ?? specialty?.ServicioConsultaDefaultId;
    if (!defaultId) return [];
    const service = this.billingFacade.servicesCatalog().find((s: CatalogItem) =>
      s.id.toLowerCase() === String(defaultId).toLowerCase() && s.isConsultation && s.activo !== false);
    return service ? [service] : [];
  }

  // Efectos de Negocio
  // (Sin duplicados de señales)

  // Efecto para Auto-sugerir Servicio según Especialidad
  private _specialtyEffect = effect(() => {
    const esp = this.selectedEspecialidad();
    if (!esp) {
      this.suggestedServices.set([]);
      return;
    }

    const matches = this.resolveConsultationsForSpecialty(esp);
    this.suggestedServices.set(matches);
  });

  // Consulta pendiente cuando el usuario pulsó '+' antes de seleccionar médico
  public pendingConsultationServiceId = signal<string | null>(null);

  // Completa automáticamente una consulta pendiente una sola vez cuando el usuario elige al médico
  private readonly _pendingConsultationEffect = effect(() => {
    const medId = this.selectedMedicoId();
    const pendingId = this.pendingConsultationServiceId();

    if (medId && pendingId) {
      untracked(() => {
        this.pendingConsultationServiceId.set(null);
        this.cargarServicio(pendingId);
      });
    }
  });

  // Efecto para Resetear Convenio si no es Seguro, Hospitalización o Emergencia (Consistency V2.5)
  private _convenioResetEffect = effect(() => {
    const tipo = this.tipoIngreso();
    if (tipo !== 'Seguro' && tipo !== 'Hospitalizacion' && tipo !== 'Emergencia') {
      this.convenioId.set(null);
    }
  });

  public comentarioCita = signal<string | null>(null);
  public serverToday = signal<string>(toLocalDateInputValue());
  public fechaCita = signal<string>(toLocalDateInputValue());

  public nombreMedicoSeleccionado = computed(() => {
    const id = this.selectedMedicoId();
    if (!id) return '';
    const m = this.medicosFiltrados().find(x => (x.id || (x as any).Id) === id);
    return m ? (m.nombre || (m as any).Nombre || '') : '';
  });

  public telefonoMedicoSeleccionado = computed(() => {
    const id = this.selectedMedicoId();
    if (!id) return '';
    const m = this.medicosFiltrados().find(x => (x.id || (x as any).Id) === id);
    return m ? (m.telefono || (m as any).Telefono || '') : '';
  });

  // Helpers de Moneda delegados a utilidades globales (SRP & DRY)
  public getFormattedBs(item: any): string {
    return resolveItemPriceBs(item, this.tasaCambioDia());
  }
  public getDisplayPriceUsd(item: any): string {
    return resolveItemPriceUsd(item);
  }

  // Feedback UI (Sistema de Toasts Premium V2.5)
  public isLoading = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);

  // V12.1: Post-Billing Success States
  public billingSuccess = signal(false);
  public lastBillResult = signal<any>(null);
  public isInsuranceFlow = signal(false);
  public isGeneratingPdf = signal(false);

  // Metadatos para Documentos Detallados (V12.1)
  public trabajadorEsPaciente = signal<boolean>(true);
  public trabajadorData = signal<{
    cedula: string;
    nombre: string;
    parentesco: string;
    telefono: string;
    direccion: string;
  }>({
    cedula: '',
    nombre: '',
    parentesco: 'Titular',
    telefono: '',
    direccion: ''
  });

  public toggleTrabajadorEsPaciente(): void {
    const next = !this.trabajadorEsPaciente();
    this.trabajadorEsPaciente.set(next);
    if (next) {
      const p: any = this.selectedPatientData();
      if (p) {
        this.sincronizarTrabajadorDesdePaciente(p);
      } else {
        this.trabajadorData.update(t => ({ ...t, parentesco: 'Titular' }));
      }
    } else {
      this.trabajadorData.update(t => ({
        ...t,
        parentesco: t.parentesco === 'Titular' ? 'Hijo(a)' : t.parentesco
      }));
    }
  }

  public updateTrabajadorField(field: 'cedula' | 'nombre' | 'parentesco' | 'telefono' | 'direccion', value: string): void {
    const val = value ?? '';
    this.trabajadorData.update(t => ({ ...t, [field]: val }));
    if (field === 'parentesco') {
      const esTitular = val === 'Titular';
      this.trabajadorEsPaciente.set(esTitular);
      if (esTitular) {
        const p: any = this.selectedPatientData();
        if (p) {
          this.sincronizarTrabajadorDesdePaciente(p);
        }
      }
    }
  }

  private sincronizarTrabajadorDesdePaciente(p: any): void {
    const nombreCompleto = `${p.nombre || p.Nombre || ''} ${p.apellidos || p.Apellidos || ''}`.trim();
    const cedula = (p.cedula || p.Cedula || p.cedulaPasaporte || '').toString().trim();
    const tel = (p.celular || p.telefono || p.telefonoContact || '').toString().trim();
    const dir = (p.direccion || '').toString().trim();
    this.trabajadorData.set({
      cedula,
      nombre: nombreCompleto,
      parentesco: 'Titular',
      telefono: tel,
      direccion: dir
    });
  }

  public buildResponsableTrabajador(): import('../../../core/services/facturacion.service').ResponsableIngreso | null {
    if (this.tipoIngreso() !== 'Seguro' && !this.convenioId()) {
      return null;
    }
    const t = this.trabajadorData();
    const cedula = (t.cedula || '').trim().toUpperCase();
    const nombre = (t.nombre || '').trim();
    if (!cedula || !nombre) {
      return null;
    }
    return {
      nombresApellidos: nombre,
      cedulaPasaporte: cedula,
      parentesco: (t.parentesco || 'Titular').trim(),
      telefonoPrincipal: (t.telefono || '').trim() || 'No especificado',
      direccionHabitacion: (t.direccion || '').trim() || undefined,
      esGaranteFinanciero: true,
      esContactoEmergencia: true
    };
  }

  public docMetadata = signal({
    quienAutorizo: '',
    doctorProcedimiento: '',
    informacionAdicional: '',
    diasLiquidar: 1,
    fechaVencimiento: '',
    cuotas: 1,
    montoGarantia: 0,
    descripcionGarantia: '',
    esBeneficiario: false,
    esResponsableParticular: false,
    nombreResponsable: '',
    cedulaResponsable: '',
    relacionResponsable: 'Hijo(a)',
    telefonoResponsable: '',
    direccionResponsable: '',
    codigoCelularTitular: '0414',
    telefonoTitular: ''
  });

  public anexarGarantia = signal<boolean>(true);
  public garantiasItems = signal<{descripcion: string, valorEstimado: number}[]>([]);

  public totalMontoGarantias = computed(() => {
    return this.garantiasItems().reduce((acc, item) => acc + (item.valorEstimado || 0), 0);
  });

  public addGarantiaItem(): void {
    this.garantiasItems.update(items => [...items, { descripcion: '', valorEstimado: 0 }]);
  }

  public removeGarantiaItem(index: number): void {
    this.garantiasItems.update(items => items.filter((_, i) => i !== index));
  }

  public pendingCheckoutAction = signal<AccionCierreType | null>(null);
  public showARWarningModal = signal<boolean>(false);
  public showCompromisoModal = signal<boolean>(false);
  public saldoPendiente = computed(() => Math.max(0, this.totalCargadoUSD() - this.billingFacade.totalFacturadoUSD()));

  public modalErrorMessage = signal<string | null>(null);

  public setDiasLiquidar(dias: number) {
    const safeDias = Number.isFinite(dias) && dias >= 1 ? Math.floor(dias) : 1;
    const base = this.getTodayLocalDate();
    base.setDate(base.getDate() + safeDias);
    this.docMetadata.update(m => ({
      ...m,
      diasLiquidar: safeDias,
      fechaVencimiento: this.formatDateLocalYYYYMMDD(base)
    }));
  }

  public onDiasLiquidarChange(value: number | string) {
    const parsed = Number(value);
    if (!Number.isFinite(parsed) || parsed < 1) {
      this.docMetadata.update(m => ({ ...m, diasLiquidar: 0, fechaVencimiento: '' }));
      return;
    }
    this.setDiasLiquidar(parsed);
  }

  public onFechaVencimientoChange(dateStr: string) {
    const trimmed = (dateStr || '').trim();
    if (!trimmed) {
      this.docMetadata.update(m => ({ ...m, fechaVencimiento: '' }));
      return;
    }
    const parsed = this.parseLocalDate(trimmed);
    if (!parsed) {
      this.docMetadata.update(m => ({ ...m, fechaVencimiento: trimmed }));
      return;
    }
    const today = this.getTodayLocalDate();
    const diffMs = parsed.getTime() - today.getTime();
    const diffDays = Math.round(diffMs / (24 * 60 * 60 * 1000));
    this.docMetadata.update(m => ({
      ...m,
      fechaVencimiento: trimmed,
      diasLiquidar: diffDays >= 1 ? diffDays : 1
    }));
  }

  public getFechaVencimiento(): Date {
    const meta = this.docMetadata();
    const parsed = meta.fechaVencimiento ? this.parseLocalDate(meta.fechaVencimiento) : null;
    if (parsed) {
      return parsed;
    }
    const dias = meta.diasLiquidar || 1;
    const d = this.getTodayLocalDate();
    d.setDate(d.getDate() + dias);
    return d;
  }

  public getFechaVencimientoValue(): string {
    const meta = this.docMetadata();
    if (meta.fechaVencimiento && this.parseLocalDate(meta.fechaVencimiento)) {
      return meta.fechaVencimiento;
    }
    return this.formatDateLocalYYYYMMDD(this.getFechaVencimiento());
  }

  public getDiasLiquidarEfectivos(): number {
    if (this.isInsuranceFlow() || this.tipoIngreso() === 'Seguro' || !!this.convenioId()) {
      return 180;
    }
    return this.docMetadata().diasLiquidar;
  }

  public getFechaVencimientoEfectivaValue(): string {
    if (this.isInsuranceFlow() || this.tipoIngreso() === 'Seguro' || !!this.convenioId()) {
      const d = this.getTodayLocalDate();
      d.setDate(d.getDate() + 180);
      return this.formatDateLocalYYYYMMDD(d);
    }
    return this.getFechaVencimientoValue();
  }

  private getTodayLocalDate(): Date {
    const today = this.parseLocalDate(this.serverToday()) ?? new Date();
    return new Date(today.getFullYear(), today.getMonth(), today.getDate());
  }

  private formatDateLocalYYYYMMDD(date: Date): string {
    const y = date.getFullYear();
    const m = String(date.getMonth() + 1).padStart(2, '0');
    const d = String(date.getDate()).padStart(2, '0');
    return `${y}-${m}-${d}`;
  }

  private parseLocalDate(dateStr: string): Date | null {
    const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec((dateStr || '').trim());
    if (!match) return null;
    const y = Number(match[1]);
    const m = Number(match[2]);
    const d = Number(match[3]);
    const dt = new Date(y, m - 1, d);
    if (dt.getFullYear() !== y || dt.getMonth() !== m - 1 || dt.getDate() !== d) {
      return null;
    }
    return dt;
  }

  public abrirModalCompromiso(): void {
    const p: any = this.selectedPatientData();
    if (p) {
      const cod = p.codigoCelular || p.CodigoCelular || '0414';
      const num = p.celular || p.Celular || p.telefono || p.Telefono || '';
      let resolvedCod = cod;
      let resolvedNum = num;

      if (num.includes('-')) {
        const parts = num.split('-');
        resolvedCod = parts[0] || '0414';
        resolvedNum = parts[1] || '';
      } else if (num.length === 11 && (num.startsWith('04') || num.startsWith('02'))) {
        resolvedCod = num.slice(0, 4);
        resolvedNum = num.slice(4);
      } else if (num.length === 10 && (num.startsWith('4') || num.startsWith('2'))) {
        resolvedCod = '0' + num.slice(0, 3);
        resolvedNum = num.slice(3);
      }

      this.docMetadata.update(m => ({
        ...m,
        codigoCelularTitular: resolvedCod,
        telefonoTitular: resolvedNum
      }));
    }
    this.modalErrorMessage.set(null);
    this.showCompromisoModal.set(true);
  }

  public cancelarCompromisoModal() {
    this.modalErrorMessage.set(null);
    this.showCompromisoModal.set(false);
  }

  public validarCompromisoForm(): { valido: boolean; mensaje?: string } {
    const meta = this.docMetadata();
    if (meta.fechaVencimiento && !this.parseLocalDate(meta.fechaVencimiento)) {
      return { valido: false, mensaje: 'La fecha de vencimiento indicada no es válida.' };
    }
    if (meta.fechaVencimiento) {
      const parsed = this.parseLocalDate(meta.fechaVencimiento)!;
      const today = this.getTodayLocalDate();
      if (parsed.getTime() < today.getTime()) {
        return { valido: false, mensaje: 'La fecha de vencimiento no puede ser anterior a la fecha actual.' };
      }
    }
    if (!meta.diasLiquidar || meta.diasLiquidar < 1) {
      return { valido: false, mensaje: 'Debe indicar al menos 1 día como plazo para liquidar el compromiso.' };
    }
    if (!meta.cuotas || meta.cuotas < 1) {
      return { valido: false, mensaje: 'Debe indicar al menos 1 cuota para el financiamiento.' };
    }
    if (meta.esResponsableParticular) {
      if (!meta.nombreResponsable || meta.nombreResponsable.trim() === '') {
        return { valido: false, mensaje: 'Ha activado Garante Solidario: ingrese el Nombre Completo del Garante.' };
      }
      if (!meta.cedulaResponsable || meta.cedulaResponsable.trim() === '') {
        return { valido: false, mensaje: 'Ha activado Garante Solidario: ingrese la Cédula de Identidad del Garante.' };
      }
    }
    return { valido: true };
  }

  public async confirmarCompromisoYPagar() {
    const v = this.validarCompromisoForm();
    if (!v.valido) {
      this.modalErrorMessage.set(v.mensaje!);
      return;
    }

    if (this.docMetadata().telefonoTitular) {
      const p: any = this.selectedPatientData();
      if (p) {
        p.codigoCelular = this.docMetadata().codigoCelularTitular;
        p.celular = this.docMetadata().telefonoTitular;
        this.selectedPatientData.set({ ...p });
      }
    }

    this.modalErrorMessage.set(null);
    this.showCompromisoModal.set(false);
    await this.ejecutarOmitirComprobante(true);
  }

  public async confirmarCheckoutAction(): Promise<void> {
    const action = this.pendingCheckoutAction();
    this.showARWarningModal.set(false);
    this.pendingCheckoutAction.set(null);
    
    switch (action) {
      case ACCIONES_CIERRE.COMPROBANTE:
        await this.ejecutarProcesarCobro();
        break;
      case ACCIONES_CIERRE.COMPROMISO:
        await this.ejecutarOmitirComprobante(true);
        break;
      case ACCIONES_CIERRE.OMITIR:
        await this.ejecutarOmitirComprobante(false);
        break;
    }
  }

  public cancelarCheckoutAction() {
    this.showARWarningModal.set(false);
    this.pendingCheckoutAction.set(null);
  }

  private _toastEffect = effect(() => {
    const action = this.actionMessage();
    const error = this.errorMessage();

    if (action || error) {
      setTimeout(() => {
        this.actionMessage.set(null);
        this.errorMessage.set(null);
      }, 5000); // 5 segundos de permanencia
    }
  });

  // States for Patient Search (Micro-Ciclo 9)
  public busquedaTermino = signal<string>('');
  public resultadosPacientes = signal<PatientRecord[]>([]);
  public buscandoPaciente = signal<boolean>(false);
  public showResultadosBusqueda = signal<boolean>(false);

  // States for New Patient Modal (Micro-Ciclo 29)
  public showRegisterModal = signal<boolean>(false);
  public noResultsFound = signal<boolean>(false);

  public newPatientData: any = {
    cedula: '',
    nombre: '',
    apellidos: '',
    correo: '',
    celular: '',
    telefono: '',
    direccion: '', // V12.1 Premium Requirement
    fechaNacimiento: toLocalDateInputValue(),
    sexo: 'ND',
    tipoCorreo: '@gmail.com',
    codigoCelular: '0414',
    codigoTelefono: '0274'
  };

  get fechaNacimientoFormatted(): string {
    const raw = this.newPatientData.fechaNacimiento;
    if (!raw) return '';
    const datePart = raw.split('T')[0];
    const parts = datePart.split('-');
    if (parts.length === 3 && parts[0].length === 4) {
      return `${parts[2]}-${parts[1]}-${parts[0]}`;
    }
    return raw;
  }

  set fechaNacimientoFormatted(val: string) {
    if (!val) {
      this.newPatientData.fechaNacimiento = '';
      return;
    }
    const cleaned = val.replaceAll('/', '-').trim();
    const parts = cleaned.split('-');
    if (parts.length === 3) {
      if (parts[0].length === 2 && parts[2].length === 4) {
        const dd = parts[0].padStart(2, '0');
        const mm = parts[1].padStart(2, '0');
        const yyyy = parts[2];
        this.newPatientData.fechaNacimiento = `${yyyy}-${mm}-${dd}`;
        return;
      } else if (parts[0].length === 4) {
        this.newPatientData.fechaNacimiento = cleaned;
        return;
      }
    }
    this.newPatientData.fechaNacimiento = val;
  }

  // Listas para Registro de Pacientes (Pachón Pro V2.9)
  public tiposCorreo = ['@gmail.com', '@hotmail.com', '@outlook.com', '@yahoo.com'];
  public codigosCelular = ['0416', '0426', '0414', '0424', '0412', '0422'];
  public codigosTelefono = ['0273', '0251', '0212', '0281', '0241'];
  public codigosTelefonoCombinados = ['0274', '0273', '0251', '0212', '0281', '0241', '0416', '0426', '0414', '0424', '0412', '0422'];
  public isEditingPatient = signal<boolean>(false);

  // --- Gestión de Seguridad de Precios (Fase 1) ---
  private pendingEditInfo: { index: number, isBackend: boolean } | null = null;

  handleEditarPrecio(event: { index: number, isBackend: boolean }) {
    this.pendingEditInfo = event;
    const isPrivileged = this.authService.isSupervisor() || this.authService.isAdministrador();

    if (isPrivileged) {
      this.solicitarNuevoPrecio();
    } else {
      this.supervisorDialog.open();
    }
  }

  onSupervisorAuthorized(key: string) {
    this.billingFacade.currentSupervisorKey.set(key);
    this.solicitarNuevoPrecio();
  }

  private solicitarNuevoPrecio() {
    if (!this.pendingEditInfo) return;
    const { index, isBackend } = this.pendingEditInfo;

    // UI REFINEMENT (Phase 9): Passing both price and honorary to the inline editor
    const item = isBackend ? this.serviciosEnBackend()[index] : this.carritoLocal()[index];
    const currentPrice = item.precioUsd || item.PrecioUsd || item.precio || 0;
    const currentHonorary = item.honorarioUsd ?? item.HonorarioUsd ?? item.honorario ?? item.Honorario ?? item.honorarioBase ?? item.HonorarioBase ?? 0;
    
    const hasHonorary = currentHonorary > 0 || item.isConsultation;
    const inputPrice = hasHonorary ? Math.max(0, currentPrice - currentHonorary) : currentPrice;
    const inputHonorary = currentHonorary;


    // Delegar al componente cart que inicie el modo edición
    this.billingCart.startEdit(index, isBackend, inputPrice, inputHonorary);
    this.pendingEditInfo = null;
  }

  onPrecioCambiado(event: { index: number, isBackend: boolean, newPrice: number, newHonorary: number }) {
    const { index, isBackend, newPrice, newHonorary } = event;

    if (Number.isNaN(newPrice) || newPrice < 0) {
      this.errorMessage.set("Ingrese un precio válido (mayor o igual a cero).");
      return;
    }

    if (isBackend) {
      this.errorMessage.set("Solo se permite editar precios de servicios nuevos antes de sincronizar.");
    } else {
      this.billingFacade.carritoLocal.update(cart => {
        const newCart = [...cart];
        const item = newCart[index];
        const finalPrice = newPrice + newHonorary; // Siempre Monto + Honorario (Regla Unificada)
        const finalHonorary = newHonorary;
        const baseHon = newHonorary;

        newCart[index] = new CatalogItem({ 
          ...item, 
          precioUsd: finalPrice, 
          precio: finalPrice, 
          honorarioUsd: finalHonorary, 
          honorarioBase: baseHon 
        });
        return newCart;
      });
      this.actionMessage.set("Precio y Honorario modificados exitosamente.");
    }
  }




  // Navegación del Wizard
  nextStep() {
    if (this.currentStep() >= this.maxSteps()) return;
    if (!this.canProceedToNextStep()) return;

    this.errorMessage.set(null);
    this.currentStep.update(s => s + 1);
  }

  private canProceedToNextStep(): boolean {
    if (this.maxSteps() === 3) {
      if (this.currentStep() === 1 && this.tipoIngreso() === 'Seguro' && !this.convenioId()) {
        this.errorMessage.set("Debe seleccionar un convenio para continuar.");
        return false;
      }
      if (this.currentStep() === 2 && this.serviciosCargados().length === 0) {
        this.errorMessage.set("Debe añadir al menos un servicio para continuar.");
        return false;
      }
    } else if (this.maxSteps() === 2 && this.currentStep() === 1 && this.serviciosCargados().length === 0) {
      this.errorMessage.set("Debe añadir al menos un servicio para continuar.");
      return false;
    }
    return true;
  }

  prevStep() {
    if (this.currentStep() > 1) {
      this.currentStep.update(s => s - 1);
    }
  }

  goToStep(step: number) {
    if (step < this.currentStep()) {
      this.currentStep.set(step);
    }
  }

  buscarPaciente() {
    const term = this.busquedaTermino().trim();
    if (term.length < 3) return;

    this.buscandoPaciente.set(true);
    this.showResultadosBusqueda.set(true);
    this.noResultsFound.set(false);

    this.patientService.searchPatients(term).subscribe({
      next: (res: PatientRecord[]) => {
        this.resultadosPacientes.set(res);
        this.buscandoPaciente.set(false);
        this.noResultsFound.set(res.length === 0);
      },
      error: () => {
        this.errorMessage.set("Error al buscar pacientes.");
        this.buscandoPaciente.set(false);
        this.noResultsFound.set(true);
      }
    });
  }

  seleccionarPaciente(p: any) {
    const pId = p.id || p.Id;
    if (pId) {
      this.pacienteId.set(pId);
      this.selectedPatientData.set(p);
      this.noResultsFound.set(false);
    }
    this.showResultadosBusqueda.set(false);
    this.busquedaTermino.set(p.cedula || p.Cedula);
    if ((this.tipoIngreso() === 'Seguro' || !!this.convenioId()) && this.trabajadorEsPaciente()) {
      this.sincronizarTrabajadorDesdePaciente(p);
    }
    this.actionMessage.set(`Paciente seleccionado: ${p.nombre || p.Nombre || ''} ${p.apellidos || p.Apellidos || ''}`.trim());
  }

  /**
   * Sincroniza los items del carrito local con el backend (Facade Delegation V10.2)
   */
  public async sincronizarCarrito(): Promise<boolean> {
    const pId = this.pacienteId();
    if (!pId) return false;

    this.isLoading.set(true);
    try {
      await firstValueFrom(this.billingFacade.syncCartWithBackend(
        pId,
        this.tipoIngreso(),
        this.user()?.username || '',
        this.convenioId(),
        this.selectedPatientData()?.idPacienteLegacy ?? (this.selectedPatientData() as any)?.IdPacienteLegacy,
        this.buildResponsableTrabajador()
      ));
      this.isLoading.set(false);
      return true;
    } catch (err: any) {
      this.errorMessage.set(err?.error?.error || "Error al sincronizar carrito con el servidor.");
      this.isLoading.set(false);
      return false;
    }
  }

  cambiarPaciente() {
    if (this.cuentaId()) {
      this.errorMessage.set('No puede cambiar el paciente después de iniciar la cuenta.');
      return;
    }
    this.pacienteId.set(null);
    this.selectedPatientData.set(null);
    this.busquedaTermino.set('');
    this.showResultadosBusqueda.set(false);
    this.resultadosPacientes.set([]);
    this.noResultsFound.set(false);
  }

  editarTasa() {
    this.tasaEditValue.set(this.tasaCambioDia());
    this.editandoTasa.set(true);
  }

  guardarTasa() {
    const newTasa = this.tasaEditValue();
    if (newTasa <= 0) {
      this.errorMessage.set('La tasa debe ser mayor a 0.');
      return;
    }
    this.settingsService.updateTasa(newTasa).subscribe({
      next: () => {
        this.tasaCambioDia.set(newTasa);
        this.editandoTasa.set(false);
        this.actionMessage.set(`Tasa actualizada a Bs. ${newTasa}`);
      },
      error: (err) => {
        let errorMsg = 'Error al actualizar la tasa.';
        if (err.error?.error) {
          errorMsg = err.error.error;
        } else if (err.error?.Error) {
          errorMsg = err.error.Error;
        } else if (err.error?.message) {
          errorMsg = err.error.message;
        } else if (err.error?.errors && typeof err.error.errors === 'object') {
          const errList = Object.values(err.error.errors).flat();
          errorMsg = errList.join(' | ');
        } else if (err.message) {
          errorMsg = err.message;
        }
        this.errorMessage.set(errorMsg);
      }
    });
  }


  abrirRegistroPaciente() {
    const term = this.busquedaTermino();
    // Resetear data y asignar cedula buscada
    this.newPatientData = {
      cedula: term,
      nombre: '',
      apellidos: '',
      sexo: 'M',
      fechaNacimiento: this.serverToday(),
      correo: '',
      tipoCorreo: '@gmail.com',
      celular: '',
      codigoCelular: '0414',
      telefono: '',
      codigoTelefono: '0212',
      direccion: ''
    };
    this.isEditingPatient.set(false);
    this.showRegisterModal.set(true);
    this.showResultadosBusqueda.set(false);
    this.noResultsFound.set(false);
  }

  abrirEditarPaciente(patient: PatientRecord) {
    if (!patient) return;
    
    // Safely parse fechaNacimiento. If it has time component, split it.
    let formattedDob = '';
    if (patient.fechaNacimiento) {
      formattedDob = patient.fechaNacimiento.split('T')[0];
    }

    this.newPatientData = {
      id: patient.id,
      idPacienteLegacy: patient.idPacienteLegacy,
      cedula: patient.cedula,
      nombre: patient.nombre,
      apellidos: patient.apellidos || '',
      sexo: patient.sexo || 'ND',
      fechaNacimiento: formattedDob,
      celular: patient.celular || '',
      codigoCelular: patient.codigoCelular || '0414',
      telefono: patient.telefono || '',
      codigoTelefono: patient.codigoTelefono || '0274',
      direccion: patient.direccion || ''
    };
    
    this.isEditingPatient.set(true);
    this.showRegisterModal.set(true);
  }

  guardarNuevoPaciente() {
    if (!this.newPatientData.cedula?.trim() || !this.newPatientData.nombre?.trim()) {
      this.errorMessage.set("La Cédula y los Nombres son campos obligatorios.");
      return;
    }

    this.newPatientData.apellidos = (this.newPatientData.apellidos || '').trim();
    this.newPatientData.celular = (this.newPatientData.celular || '').trim();

    this.isLoading.set(true);

    if (this.isEditingPatient()) {
      this.patientService.updatePatient(this.newPatientData).subscribe({
        next: (success: boolean) => {
          this.isLoading.set(false);
          if (success) {
            this.showRegisterModal.set(false);
            
            const updatedPatient: PatientRecord = {
              ...this.selectedPatientData(),
              id: this.newPatientData.id,
              idPacienteLegacy: this.newPatientData.idPacienteLegacy,
              cedula: this.newPatientData.cedula,
              nombre: this.newPatientData.nombre,
              apellidos: this.newPatientData.apellidos,
              sexo: this.newPatientData.sexo,
              fechaNacimiento: this.newPatientData.fechaNacimiento,
              celular: this.newPatientData.celular,
              codigoCelular: this.newPatientData.codigoCelular,
              telefono: this.newPatientData.telefono,
              codigoTelefono: this.newPatientData.codigoTelefono,
              direccion: this.newPatientData.direccion
            };
            this.selectedPatientData.set(updatedPatient);
            this.actionMessage.set("Datos del paciente actualizados exitosamente.");
          } else {
            this.errorMessage.set("No se pudieron actualizar los datos del paciente.");
          }
        },
        error: (err: any) => {
          this.isLoading.set(false);
          this.errorMessage.set(err.error?.message || err.error?.error || "Error al actualizar paciente.");
        }
      });
    } else {
      this.patientService.createPatient(this.newPatientData).subscribe({
        next: (p: PatientRecord) => {
          this.isLoading.set(false);
          this.showRegisterModal.set(false);
          this.seleccionarPaciente(p);
          this.actionMessage.set("Paciente registrado exitosamente en ambos sistemas.");
        },
        error: (err: any) => {
          this.isLoading.set(false);
          this.errorMessage.set(err.error?.message || err.error?.error || "Error al registrar paciente.");
        }
      });
    }
  }

  public refreshCatalog(convenioId?: number | null) {
    this.catalogService.getUnifiedCatalog(convenioId, false).subscribe({
      next: (items: CatalogItem[]) => {
        this.billingFacade.servicesCatalog.set(items);

        // Sincronización de precios si hay items en carrito (Legacy Fix V2.1)
        if (this.carritoLocal().length > 0) {
          this.billingFacade.carritoLocal.update(cart => cart.map(localItem => {
            const updated = items.find(i => i.id === localItem.id);
            return updated ? new CatalogItem({ ...localItem, precio: updated.precio }) : localItem;
          }));
        }
      },
      error: (err: any) => {
        console.error('[Facturacion] Error al cargar catálogo de servicios:', err);
        this.errorMessage.set("No se pudo cargar el catálogo de servicios.");
      }
    });
  }

  resetCitaSelection() {
    this.selectedMedicoId.set(null);
    this.comentarioCita.set(null);
    this.selectedEspecialidad.set(null);
    this.pendingConsultationServiceId.set(null);
  }

  public showAdminAppointmentsModal = signal(false); // Fase 10 Panel
  public activeAppointments = signal<any[]>([]); // Fase 10 Info

  agregarConsultaSeleccionada(selection: { servicioId: string; guardarComoDefault: boolean }): void {
    if (!this.selectedMedicoId()) {
      this.errorMessage.set('Seleccione un médico especialista para agregar la consulta.');
      return;
    }
    const specialty = this.billingFacade.especialidadesFull()?.find((e: any) => e.nombre === this.selectedEspecialidad());
    if (!specialty?.id) {
      this.errorMessage.set('Seleccione una especialidad válida antes de agregar la consulta.');
      return;
    }
    const selectedId = (selection?.servicioId || '').trim();
    const consultation = this.billingFacade.servicesCatalog().find((s: CatalogItem) =>
      s.id.toLowerCase() === selectedId.toLowerCase() && s.isConsultation && s.activo !== false);
    if (!consultation) {
      this.errorMessage.set('Seleccione una consulta médica activa del catálogo.');
      return;
    }
    const add = () => this.cargarServicio(consultation.id);
    if (!selection.guardarComoDefault) {
      add();
      return;
    }
    this.specialtyService.setConsultaDefault(specialty.id, consultation.id).subscribe({
      next: () => {
        this.billingFacade.especialidadesFull.update(items => items.map(item =>
          item.id === specialty.id ? { ...item, servicioConsultaDefaultId: consultation.id } : item));
        this.billingFacade.servicesCatalog.update(items => items.map(item =>
          item.id === consultation.id && !item.especialidadId
            ? new CatalogItem({ ...item, especialidadId: specialty.id }) : item));
        this.suggestedServices.set([consultation]);
        this.actionMessage.set('La consulta ' + consultation.descripcion + ' quedó vinculada a ' + specialty.nombre + '.');
        add();
      },
      error: (err: any) => {
        console.error('[Facturacion] No se pudo guardar la consulta predeterminada:', err);
        this.errorMessage.set('No se pudo guardar el vínculo de consulta. Puede desmarcar la opción de guardar y agregarla solo a esta factura.');
      }
    });
  }

  // La consulta se asocia a una especialidad solo mediante identificadores explícitos.
  seleccionarTipoConsulta(s: CatalogItem) {
    if (!s.isConsultation) return;
    const serviceId = String(s.id || '').toLowerCase();
    const specialtyId = String(s.especialidadId || '').toLowerCase();
    const match = this.billingFacade.especialidadesFull()?.find((esp: any) =>
      (specialtyId && String(esp.id || '').toLowerCase() === specialtyId) ||
      String(esp.servicioConsultaDefaultId || esp.ServicioConsultaDefaultId || '').toLowerCase() === serviceId);
    if (!match) {
      this.actionMessage.set('Esta consulta no tiene una especialidad vinculada. Seleccione la especialidad manualmente.');
      return;
    }
    this.selectedEspecialidad.set(match.nombre);
    this.selectedMedicoId.set(null);
    this.actionMessage.set('Especialidad ' + match.nombre + ' seleccionada. Elija el médico.');
    setTimeout(() => {
      const el = document.getElementById('seccion-medica');
      el?.scrollIntoView({ behavior: 'smooth', block: 'center' });
      const medicos = this.medicosFiltrados();
      if (medicos.length === 1) {
        const m = medicos[0], mId = m.id || (m as any).Id, mNombre = m.nombre || (m as any).Nombre;
        this.selectedMedicoId.set(mId);
        this.actionMessage.set('Especialidad ' + match.nombre + ' seleccionada. Médico sugerido: ' + mNombre);
      }
    }, 300);
  }

  cargarServicio(servId: string) {
    this.cargarServicioAsync(servId).catch(() => {});
  }

  private validateConsultaRequirements(s: CatalogItem): void {
    if (!this.selectedMedicoId()) {
      this.pendingConsultationServiceId.set(s.id);
      this.seleccionarTipoConsulta(s);
      this.errorMessage.set(`Indique el médico para procesar la ${s.descripcion}.`);
      throw new Error("Médico requerido");
    }
  }

  private calculateServicePricing(s: CatalogItem, esConsulta: boolean) {
    let finalDescripcion = s.descripcion;
    const esEstudioImagen = !esConsulta && !esServicioInforme(s) && esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
    const catalogHonorary = Number(s.honorarioUsd ?? s.honorarioBase ?? 0);
    const medId = this.selectedMedicoId();
    const selectedDoctor = (esConsulta || (!esEstudioImagen && catalogHonorary > 0)) && medId
      ? this.medicosFiltrados().find(m => String(m.id || (m as any).Id || '').toLowerCase() === String(medId).toLowerCase())
      : null;
    const doctorHonorary = selectedDoctor ? (selectedDoctor.honorarioBase ?? (selectedDoctor as any).HonorarioBase ?? 0) : 0;
    const precioBase = s.precioUsd ?? 0;
    const finalHonorary = esConsulta
      ? doctorHonorary
      : (selectedDoctor && doctorHonorary > 0 ? doctorHonorary : catalogHonorary);
    const finalPrecio = precioBase + finalHonorary;

    return { finalDescripcion, finalHonorary, finalPrecio, doctorHonorary };
  }

  private addServiceToLocalCart(
    s: CatalogItem, 
    finalDescripcion: string, 
    finalPrecio: number, 
    finalHonorary: number, 
    doctorHonorary: number, 
    esConsulta: boolean, 
    reqInforme: boolean | undefined, 
    interprete: string | undefined, 
    skipSuggestions: boolean,
    linkInfo?: { clientItemId?: string; parentClientItemId?: string; detallePadreId?: string }
  ): void {
    const esAcumulativo = esTipoIngresoAcumulativo(this.tipoIngreso());
    const sePuedeRepetir = esAcumulativo || permiteRepeticionEnCarrito(s);
    const yaEnCarrito = !sePuedeRepetir && (
      this.carritoLocal().some(x => x.id === s.id) ||
      this.serviciosEnBackend().some(x => x.id === s.id)
    );
    if (!yaEnCarrito) {
      const esEstudioImagen = !esConsulta && !esServicioInforme(s) && esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
      this.carritoLocal.update(prev => [...prev, new CatalogItem({
        ...s,
        clientItemId: linkInfo?.clientItemId || generateSecureUuid(),
        parentClientItemId: linkInfo?.parentClientItemId,
        detallePadreId: linkInfo?.detallePadreId,
        precioUsd: finalPrecio,
        precio: finalPrecio,
        precioBs: finalPrecio * this.tasaCambioDia(),
        honorarioUsd: finalHonorary,
        honorarioBase: esConsulta ? doctorHonorary : (s.honorarioBase ?? finalHonorary),
        descripcion: finalDescripcion,
        medicoId: (esConsulta || (!esEstudioImagen && (s.honorarioBase ?? 0) > 0)) ? this.selectedMedicoId() : undefined,
        medicoNombre: (esConsulta || (!esEstudioImagen && (s.honorarioBase ?? 0) > 0)) ? this.nombreMedicoSeleccionado() : undefined,
        horaCita: undefined,
        comentario: this.comentarioCita(),
        requiereInforme: reqInforme,
        medicoInterpreteId: interprete
      })]);
      this.resetCitaSelection();
      this.actionMessage.set(`Servicio "${finalDescripcion}" añadido al carrito temporal.`);
      
      if (!skipSuggestions) {
        this.triggerSuggestion(s);
      }
    } else {
      this.errorMessage.set("Este servicio ya está en el carrito.");
    }
  }

  async cargarServicioAsync(
    servId: string,
    skipSuggestions = false,
    options?: {
      descripcionOverride?: string;
      requiereInformeOverride?: boolean;
      clientItemId?: string;
      parentClientItemId?: string;
      detallePadreId?: string;
    }
  ): Promise<string | undefined> {
    console.log("DEBUG-CARGAR: cargarServicioAsync called with ID:", servId, "skipSuggestions:", skipSuggestions);
    const s = this.billingFacade.servicesCatalog().find((x: CatalogItem) => x.id === servId);
    if (!s) {
      console.log("DEBUG-CARGAR: Service not found in servicesCatalog. ID:", servId);
      return undefined;
    }
    console.log("DEBUG-CARGAR: Found service in catalog:", s.codigo, s.descripcion);

    const esComboBom = CatalogItemClassifier.isBomCombo(s);
    const esConsulta = !esComboBom && s.isConsultation;
    if (esConsulta) {
      this.validateConsultaRequirements(s);
    }

    // Interceptar todo estudio de RX o Tomografía ANTES de persistir para preguntar explícitamente por estudio si lleva Informe Médico
    const esEstudioImagen = !esConsulta && !esServicioInforme(s) && esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
    if (!skipSuggestions && esEstudioImagen) {
      const informeSvc = buscarServicioInformeCatalogo(s, this.billingFacade.servicesCatalog()) || null;
      this.pendingImagingService.set(s);
      this.pendingImagingInformeService.set(informeSvc);
      this.pendingImagingZona.set('');
      this.showImagingInformeModal.set(true);
      return undefined;
    }

    const { finalDescripcion: baseDesc, finalHonorary, finalPrecio, doctorHonorary } = this.calculateServicePricing(s, esConsulta);
    const finalDescripcion = options?.descripcionOverride?.trim() || baseDesc;
    const hasInformeSinAsignar = hayInformeSinAsignarEnCuenta(this.serviciosCargados());
    const { reqInforme: resolvedReqInf, interprete } = resolverDetallesInformeServicio(s, this.selectedMedicoId(), hasInformeSinAsignar);
    const reqInforme = options?.requiereInformeOverride !== undefined ? options.requiereInformeOverride : resolvedReqInf;
    const clientItemId = options?.clientItemId || generateSecureUuid();

    const pId = this.pacienteId();
    if (pId === null) {
      this.addServiceToLocalCart(
        s,
        finalDescripcion,
        finalPrecio,
        finalHonorary,
        doctorHonorary,
        esConsulta,
        reqInforme,
        interprete,
        skipSuggestions,
        {
          clientItemId,
          parentClientItemId: options?.parentClientItemId,
          detallePadreId: options?.detallePadreId
        }
      );
      if (esServicioInforme(s) && !options?.parentClientItemId && !options?.detallePadreId) {
        this.sincronizarEstudiosConInformesEnCuenta();
      }
      return undefined;
    }

    const esAcumulativo = esTipoIngresoAcumulativo(this.tipoIngreso());
    const sePuedeRepetir = esAcumulativo || permiteRepeticionEnCarrito(s);
    if (!sePuedeRepetir && this.serviciosEnBackend().some(x => x.id === s.id)) {
      this.errorMessage.set("Este servicio ya está cargado en la cuenta.");
      return undefined;
    }

    // Si hay paciente, cargar directamente al backend (el servidor registra la hora de llegada)
    this.isLoading.set(true);

    const rawConvenio = this.convenioId();
    const parsedConvenio = rawConvenio !== null && rawConvenio !== undefined && String(rawConvenio) !== 'null'
      ? Number(rawConvenio)
      : NaN;
    const safeConvenioId = Number.isFinite(parsedConvenio) && parsedConvenio > 0 ? parsedConvenio : undefined;

    const payload: CargarServicioACuentaRequest = {
      cuentaId: this.cuentaId() || undefined,
      pacienteId: pId,
      tipoIngreso: this.tipoIngreso(),
      convenioId: safeConvenioId,
      servicioId: s.id,
      descripcion: finalDescripcion,
      precio: finalPrecio,
      honorario: finalHonorary,
      cantidad: 1,
      tipoServicio: s.tipo,
      usuarioCarga: this.user()?.username || '',
      medicoId: (esConsulta || (!esEstudioImagen && (s.honorarioBase ?? 0) > 0)) ? this.selectedMedicoId() || undefined : undefined,
      horaCita: undefined,
      comentario: this.comentarioCita() || undefined,
      requiereInforme: reqInforme,
      medicoInterpreteId: interprete,
      detallePadreId: options?.detallePadreId
    };

    const idempotencyKey = generateSecureUuid();

    try {
      const res: any = await firstValueFrom(this.facturacionService.cargarServicio(payload, idempotencyKey));
      this.cuentaId.set(res.cuentaId);
      this.serviciosEnBackend.update((prev: any[]) => [...prev, new CatalogItem({
        ...s,
        clientItemId,
        parentClientItemId: options?.parentClientItemId,
        detalleId: res.detalleId, // Guárdalo para eliminación precisa (V4.8)
        detallePadreId: options?.detallePadreId,
        descripcion: finalDescripcion,
        medicoId: (esConsulta || (!esEstudioImagen && (s.honorarioBase ?? 0) > 0)) ? this.selectedMedicoId() : undefined, // Guardar ID para limpieza de cita
        hora: undefined,
        medicoNombre: (esConsulta || (!esEstudioImagen && (s.honorarioBase ?? 0) > 0)) ? this.nombreMedicoSeleccionado() : undefined,
        precio: payload.precio,
        precioBs: payload.precio * this.tasaCambioDia(),
        precioUsd: payload.precio,
        honorarioUsd: payload.honorario,
        honorarioBase: esConsulta ? doctorHonorary : (s.honorarioBase ?? payload.honorario),
        requiereInforme: reqInforme,
        medicoInterpreteId: interprete
      })]);
      if (esServicioInforme(s) && !options?.detallePadreId) {
        this.sincronizarEstudiosConInformesEnCuenta();
      }
      this.resetCitaSelection();
      this.actionMessage.set("Servicio cargado exitosamente.");

      // AUTO-SUGERENCIA: Resaltar servicios relacionados (para no-imagenología)
      if (!skipSuggestions && !esEstudioImagen) {
        this.triggerSuggestion(s);
      }
      
      this.errorMessage.set(null);
      return res.detalleId;
    } catch (err: any) {
      this.errorMessage.set(extractErrorMessage(err, 'Error al cargar servicio.'));
      throw err;
    } finally {
      this.isLoading.set(false);
    }
  }

  public async confirmarCargaImagenologia(incluirInforme: boolean): Promise<void> {
    const study = this.pendingImagingService();
    const informeSvc = this.pendingImagingInformeService();
    const zona = this.pendingImagingZona().trim();

    this.showImagingInformeModal.set(false);
    this.pendingImagingService.set(null);
    this.pendingImagingInformeService.set(null);
    this.pendingImagingZona.set('');

    if (!study) return;

    const descripcionEstudio = zona
      ? `${study.descripcion} (${zona.toUpperCase()})`
      : study.descripcion;

    const studyClientId = generateSecureUuid();
    const studyDetalleId = await this.cargarServicioAsync(study.id, true, {
      descripcionOverride: descripcionEstudio,
      requiereInformeOverride: incluirInforme && !!informeSvc,
      clientItemId: studyClientId
    });

    if (incluirInforme && informeSvc) {
      const descripcionInforme = `${informeSvc.descripcion} - ${descripcionEstudio}`;
      await this.cargarServicioAsync(informeSvc.id, true, {
        descripcionOverride: descripcionInforme,
        requiereInformeOverride: true,
        clientItemId: generateSecureUuid(),
        parentClientItemId: studyClientId,
        detallePadreId: studyDetalleId
      });
    }
  }

  public cancelarCargaImagenologia(): void {
    this.showImagingInformeModal.set(false);
    this.pendingImagingService.set(null);
    this.pendingImagingInformeService.set(null);
    this.pendingImagingZona.set('');
  }

  private triggerSuggestion(s: CatalogItem) {
    console.log("DEBUG-SUGGESTION: triggerSuggestion called for:", s.codigo, s.descripcion);
    const sugIds = [...(s.sugerenciasIds || s.SugerenciasIds || [])];

    // 1. Vinculación Inteligente por Maestro de Servicios (ServicioInformeId)
    const infId = s.servicioInformeId || (s as any).ServicioInformeId;
    if (infId && !sugIds.includes(infId)) {
      sugIds.push(infId);
    }

    // 2. Si es estudio técnico de Imagenología (RX o TOMO según TipoServicioEnum) y no tiene sugIds configurados:
    // Sugerencia dinámica inteligente buscando el informe médico en el catálogo
    const esImagen = esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
    if (esImagen && sugIds.length === 0) {
      const informeService = this.billingFacade.servicesCatalog().find(item =>
        item.activo !== false && (item.esServicioInforme || item.tipoServicioId === TipoServicioEnum.Informe || item.codigo === 'S006' || (item.descripcion || '').toUpperCase().includes('INFORME'))
      );
      if (informeService && !sugIds.includes(informeService.id)) {
        sugIds.push(informeService.id);
      }
    }

    console.log("DEBUG-SUGGESTION: sugIds for item:", JSON.stringify(sugIds));
    if (sugIds.length > 0) {
      console.log("DEBUG-SUGGESTION: servicesCatalog count:", this.billingFacade.servicesCatalog().length);
      const matches = this.billingFacade.servicesCatalog().filter(item => 
        item.activo !== false && sugIds.includes(item.id)
      );
      console.log("DEBUG-SUGGESTION: matches found in catalog:", JSON.stringify(matches.map(m => ({ id: m.id, codigo: m.codigo, descripcion: m.descripcion }))));
      
      const filteredMatches = matches;
      console.log("DEBUG-SUGGESTION: filteredMatches:", JSON.stringify(filteredMatches.map(m => ({ id: m.id, codigo: m.codigo, descripcion: m.descripcion }))));
      
      if (filteredMatches.length > 0) {
        this.activeSuggestions.set(filteredMatches);
        // Seleccionar todas por defecto
        const initialSelected: Record<string, boolean> = {};
        filteredMatches.forEach(m => {
          initialSelected[m.id] = true;
        });
        this.selectedSuggestions.set(initialSelected);
        this.showSuggestionModal.set(true);
        console.log("DEBUG-SUGGESTION: showSuggestionModal set to true. Active suggestions:", JSON.stringify(this.activeSuggestions()));
      } else {
        console.log("DEBUG-SUGGESTION: No new suggested matches to display.");
      }
    } else {
      console.log("DEBUG-SUGGESTION: sugIds is empty.");
    }
  }

  public toggleSuggestionSelection(id: string) {
    this.selectedSuggestions.update(prev => ({
      ...prev,
      [id]: !prev[id]
    }));
  }

  private sincronizarEstudiosConInformesEnCuenta(): void {
    const allItems = this.serviciosCargados();
    const totalInformes = contarInformesEnCuenta(allItems);
    if (totalInformes <= 0) return;

    const yaAsignados = allItems.filter(
      it => !esServicioInforme(it) && esEstudioTecnico(it.tipoServicioId, it.servicioInformeId) && it.requiereInforme === true
    ).length;

    let restantesPorAsignar = totalInformes - yaAsignados;
    if (restantesPorAsignar <= 0) return;

    // Priorizar el estudio más reciente en carritoLocal y luego en serviciosEnBackend
    this.carritoLocal.update(items => {
      const next = [...items];
      for (let i = next.length - 1; i >= 0 && restantesPorAsignar > 0; i--) {
        const it = next[i];
        if (!esServicioInforme(it) && esEstudioTecnico(it.tipoServicioId, it.servicioInformeId) && !it.requiereInforme) {
          next[i] = new CatalogItem({ ...it, requiereInforme: true });
          restantesPorAsignar--;
        }
      }
      return next;
    });

    if (restantesPorAsignar > 0) {
      this.serviciosEnBackend.update(items => {
        const next = [...items];
        for (let i = next.length - 1; i >= 0 && restantesPorAsignar > 0; i--) {
          const it = next[i];
          if (!esServicioInforme(it) && esEstudioTecnico(it.tipoServicioId, it.servicioInformeId) && !it.requiereInforme) {
            next[i] = new CatalogItem({ ...it, requiereInforme: true });
            restantesPorAsignar--;
          }
        }
        return next;
      });
    }
  }

  public async aceptarSugerencias() {
    const selectedIds = Object.entries(this.selectedSuggestions())
      .filter(([_, selected]) => selected)
      .map(([id, _]) => id);

    this.showSuggestionModal.set(false);

    if (selectedIds.length > 0) {
      this.isLoading.set(true);
      await Promise.all(selectedIds.map(async (id) => {
        try {
          await this.cargarServicioAsync(id, true);
        } catch (e) {
          console.error("Error al cargar sugerencia:", id, e);
        }
      }));
      this.isLoading.set(false);
      this.activeSuggestions.set([]);
      this.selectedSuggestions.set({});

      this.sincronizarEstudiosConInformesEnCuenta();
    }
  }

  public rechazarSugerencia() {
    this.showSuggestionModal.set(false);
    this.activeSuggestions.set([]);
    this.selectedSuggestions.set({});
  }

  async procesarCobro() {
    if (!this.pacienteSeleccionado()) {
      this.errorMessage.set("Debe identificar y seleccionar un beneficiario antes de emitir.");
      return;
    }

    if (this.saldoPendiente() > 0.01) {
      this.pendingCheckoutAction.set(ACCIONES_CIERRE.COMPROBANTE);
      this.showARWarningModal.set(true);
    } else {
      await this.ejecutarProcesarCobro();
    }
  }

  async ejecutarProcesarCobro() {
    if (!this.pacienteSeleccionado()) {
      this.errorMessage.set("Debe identificar y seleccionar un beneficiario antes de emitir.");
      return;
    }

    // Validación de Último Recurso (Fase 11): Verificar que todas las consultas tengan médico
    const inconsistente = this.serviciosCargados().find(s => s.isConsultation && (!s.medicoId && !s.MedicoId));
    if (inconsistente) {
      this.errorMessage.set(`La consulta '${inconsistente.descripcion}' no tiene un médico asignado. Elimínela y vuelva a cargarla seleccionando un especialista.`);
      this.isLoading.set(false);
      return;
    }

    this.isLoading.set(true);

    // Si hay items locales, sincronizar primero antes de cerrar (V10.2 Timing Fix)
    if (this.carritoLocal().length > 0) {
      const synced = await this.sincronizarCarrito();
      if (!synced) {
        this.isLoading.set(false);
        return; // Error ya manejado en sincronizarCarrito
      }
      // Delay Estratégico (V10.8 Force Robustness)
      await new Promise(resolve => setTimeout(resolve, 500));
    }

    if (!this.cuentaId()) {
      this.errorMessage.set("No hay una cuenta activa sincronizada.");
      this.isLoading.set(false);
      return;
    }

    this.facturacionService.closeAccount({
      cuentaId: this.cuentaId()!,
      usuarioCajero: this.user()?.username || '',
      usuarioId: this.user()?.id || '',
      tasaCambio: this.tasaCambioDia(),
      pagos: this.pagos(),
      quienAutorizo: this.docMetadata().quienAutorizo,
      doctorProcedimiento: this.docMetadata().doctorProcedimiento,
      informacionAdicional: this.docMetadata().informacionAdicional,
      diasLiquidar: this.getDiasLiquidarEfectivos(),
      fechaVencimiento: this.getFechaVencimientoEfectivaValue(),
      cuotas: this.docMetadata().cuotas
    }).subscribe({
      next: (res: any) => {
        const p: any = this.selectedPatientData();
        const pNombre = p ? (p.nombre || p.Nombre || '') : '';
        const pApellidos = p ? (p.apellidos || p.Apellidos || '') : '';
        const pacienteNombre = p ? `${pNombre} ${pApellidos}`.trim() : '';
        this.actionMessage.set(`¡Facturación Exitosa! Paciente: ${pacienteNombre}.`);

        // Automatización Total (V12.4): Abrir PDF directamente
        const reciboId = res.reciboId || res.id;
        if (reciboId) {
          const downloadUrl = `${environment.apiUrl}/api/ReciboFactura/${reciboId}/Download`;
          window.open(downloadUrl, '_blank');
        }

        this.resetForm();
        this.isLoading.set(false);
      },
      error: (err: any) => {
        this.errorMessage.set(err.error?.error || "Error al procesar cobro.");
        this.isLoading.set(false);
      }
    });
  }

  /**
   * Strategy Pattern: Cierra la cuenta omitiendo deliberadamente la impresión.
   * @param autoPrintCompromiso Si es true y es flujo de seguro, genera el PDF automáticamente al finalizar.
   * [Fase 12.1 Refinement]
   */
  async omitirComprobante(autoPrintCompromiso: boolean = false) {
    // Si ya fue exitoso y el usuario hace clic otra vez en "Compromiso de Pago", simplemente re-imprimir (V12.6 Fix: Particular Flow)
    if (this.billingSuccess() && autoPrintCompromiso) {
       this.imprimirCompromiso();
       return;
    }

    if (!this.pacienteSeleccionado()) {
      this.errorMessage.set("⚠️ Debe seleccionar un paciente en el Paso 3 antes de cerrar la cuenta.");
      return;
    }

    if (autoPrintCompromiso) {
      if (this.saldoPendiente() <= 0.01) {
        this.actionMessage.set("Esta cuenta no tiene saldo pendiente. Utilice 'Emitir Comprobante Final'.");
        return;
      }
      this.abrirModalCompromiso();
      return;
    }

    if (this.saldoPendiente() > 0.01) {
      this.pendingCheckoutAction.set(ACCIONES_CIERRE.OMITIR);
      this.showARWarningModal.set(true);
    } else {
      await this.ejecutarOmitirComprobante(false);
    }
  }

  async ejecutarOmitirComprobante(autoPrintCompromiso: boolean = false) {
    // Si ya fue exitoso y el usuario hace clic otra vez en "Compromiso de Pago", simplemente re-imprimir (V12.6 Fix: Particular Flow)
    if (this.billingSuccess() && autoPrintCompromiso) {
       this.imprimirCompromiso();
       return;
    }

    if (!this.pacienteSeleccionado()) {
      this.errorMessage.set("⚠️ Debe seleccionar un paciente en el Paso 3 antes de cerrar la cuenta.");
      return;
    }

    this.isLoading.set(true);

    // Si hay items locales, sincronizar primero antes de cerrar (V10.2 Timing Fix)
    if (this.carritoLocal().length > 0) {
      const synced = await this.sincronizarCarrito();
      if (!synced) {
        this.isLoading.set(false);
        return; // Error ya manejado en sincronizarCarrito
      }
      // Delay Estratégico (V10.8 Force Robustness)
      await new Promise(resolve => setTimeout(resolve, 500));
    }

    if (!this.cuentaId()) {
      this.errorMessage.set("⚠️ No hay una cuenta activa en el servidor.");
      this.isLoading.set(false);
      return;
    }

    this.facturacionService.closeAccount({
      cuentaId: this.cuentaId()!,
      usuarioCajero: this.user()?.username || '',
      usuarioId: this.user()?.id || '',
      tasaCambio: this.tasaCambioDia(),
      pagos: this.pagos(),
      quienAutorizo: this.docMetadata().quienAutorizo,
      doctorProcedimiento: this.docMetadata().doctorProcedimiento,
      informacionAdicional: this.docMetadata().informacionAdicional,
      diasLiquidar: this.getDiasLiquidarEfectivos(),
      fechaVencimiento: this.getFechaVencimientoEfectivaValue(),
      cuotas: this.docMetadata().cuotas
    }).subscribe({
      next: (res: any) => {
        const p: any = this.selectedPatientData();
        const pNombre = p ? (p.nombre || p.Nombre || '') : '';
        const pApellidos = p ? (p.apellidos || p.Apellidos || '') : '';
        const pacienteNombre = p ? `${pNombre} ${pApellidos}`.trim() : '';
        
        // V12.1 Integration: Capturar resultado para panel de éxito
        this.lastBillResult.set(res);
        this.isInsuranceFlow.set(this.tipoIngreso() === 'Seguro' || !!this.convenioId());
        this.billingSuccess.set(true);

        if (autoPrintCompromiso) {
           this.imprimirCompromiso();
        }

        this.actionMessage.set(`Ha agregado satisfactoriamente a: ${pacienteNombre}`);
        this.isLoading.set(false);
      },
      error: (err: any) => {
        this.errorMessage.set(err.error?.error || "Error al cerrar cuenta.");
        this.isLoading.set(false);
      }
    });
  }

  imprimirRecibo(reciboId: string) {
    this.facturacionService.getReceiptPrintData(reciboId).subscribe({
      next: (data: any) => {
        const printData = {
          id: data.reciboId || data.id || reciboId,
          numeroRecibo: data.numeroRecibo || data.numeroFactura || '',
          fechaEmision: data.fechaEmision,
          pacienteNombre: data.pacienteNombre,
          pacienteCedula: data.pacienteCedula,
          tipoIngreso: data.tipoIngreso,
          totalUSD: data.totalUSD ?? data.totalUsd ?? 0,
          totalBS: data.totalBS ?? data.totalBs ?? 0,
          tasaBcv: data.tasaBcv ?? data.tasaCambio ?? 0,
          detalles: (data.detalles || []).map((d: any) => ({
            descripcion: d.descripcion,
            cantidad: d.cantidad,
            precioUnitario: d.precioUnitarioUsd ?? d.precioUnitario ?? 0,
            subtotal: d.subtotalUsd ?? d.subtotal ?? 0
          })),
          pagos: (data.pagos || []).map((p: any) => ({
            metodoPago: p.metodo || p.metodoPago || '',
            montoOriginal: p.montoOriginal || 0,
            equivalenteBase: p.montoBs || p.equivalenteBase || 0,
            referencia: p.referencia || ''
          }))
        };
        const content = this.printService.generateReceiptHtml(printData);
        this.printService.print(content, `Recibo ${printData.numeroRecibo}`);
      },
      error: () => this.errorMessage.set("Error al generar vista de impresión.")
    });
  }

  quitarServicio(event: { index: number, isBackend: boolean }) {
    const { index, isBackend } = event;

    this.isLoading.set(true);
    this.billingFacade.removeService(index, isBackend).subscribe({
      next: () => {
        this.actionMessage.set("Servicio removido.");
        this.isLoading.set(false);
      },
      error: (err: any) => {
        this.errorMessage.set(err.error?.error || "Error al remover servicio.");
        this.isLoading.set(false);
      }
    });
  }

  // Métodos de Gestión Administrativa (Fase 10)
  verCitasActivas() {
    if (!this.isAdmin()) return;

    this.isLoading.set(true);
    this.showAdminAppointmentsModal.set(true);
    // Por ahora listamos las del día actual, o todas si no se especifica
    this.facturacionService.getAppointments(this.fechaCita()).subscribe({
      next: (res) => {
        this.activeAppointments.set(res);
        this.isLoading.set(false);
      },
      error: () => {
        this.errorMessage.set("Error al cargar citas activas.");
        this.isLoading.set(false);
      }
    });
  }

  anularCitaAdmin(citaId: string) {
    if (!confirm("¿Está seguro de anular esta cita? Esta acción liberará la cita de forma permanente.")) return;

    this.isLoading.set(true);
    this.facturacionService.cancelAppointment(citaId).subscribe({
      next: () => {
        this.actionMessage.set("Cita anulada exitosamente.");
        this.verCitasActivas(); // Refrescar lista
      },
      error: () => {
        this.errorMessage.set("No se pudo anular la cita.");
        this.isLoading.set(false);
      }
    });
  }

  private resetForm() {
    this.pagos.set([]);
    this.serviciosEnBackend.set([]);
    this.carritoLocal.set([]);
    this.cuentaId.set(null);
    this.pacienteId.set(null);
    this.selectedPatientData.set(null);
    this.currentStep.set(1);
    this.billingSuccess.set(false); // V12.1
    this.trabajadorEsPaciente.set(true);
    this.trabajadorData.set({
      cedula: '',
      nombre: '',
      parentesco: 'Titular',
      telefono: '',
      direccion: ''
    });

    this.docMetadata.set({
      quienAutorizo: '',
      doctorProcedimiento: '',
      informacionAdicional: '',
      diasLiquidar: 1,
      fechaVencimiento: '',
      cuotas: 1,
      montoGarantia: 0,
      descripcionGarantia: '',
      esBeneficiario: false,
      esResponsableParticular: false,
      nombreResponsable: '',
      cedulaResponsable: '',
      relacionResponsable: 'Hijo(a)',
      telefonoResponsable: '',
      direccionResponsable: '',
      codigoCelularTitular: '0414',
      telefonoTitular: ''
    });
    this.anexarGarantia.set(true);

    // Recargar métodos de pago si se perdieron durante la sesión
    this.billingFacade.reloadPaymentCatalogIfEmpty();
  }

  // --- Lógica de Gestión de Documentos Post-Facturación (V12.1) ---
  private calcularEdad(fechaNacimiento: string): number {
    if (!fechaNacimiento) return 0;
    const today = this.parseLocalDate(this.serverToday()) ?? new Date();
    const birth = this.parseLocalDate(fechaNacimiento) ?? new Date(fechaNacimiento);
    let age = today.getFullYear() - birth.getFullYear();
    const m = today.getMonth() - birth.getMonth();
    if (m < 0 || (m === 0 && today.getDate() < birth.getDate())) {
      age--;
    }
    return age;
  }

  private extractPatientDataForDoc(p: any, res: any) {
    const nombre = p ? (p.nombre || p.Nombre || '') : '';
    const apellidos = p ? (p.apellidos || p.Apellidos || '') : '';
    const cedula = p ? (p.cedula || p.Cedula || '') : (res?.pacienteCedula || '');
    const direccion = p ? (p.direccion || p.Direccion || '') : 'No especificada';
    const codigoCelular = p ? (p.codigoCelular || p.CodigoCelular || '0414') : '0414';
    const celular = p ? (p.celular || p.Celular || '') : '';
    const codigoTelefono = p ? (p.codigoTelefono || p.CodigoTelefono || '0273') : '0273';
    const telefono = p ? (p.telefono || p.Telefono || '') : '';
    const fechaNacimiento = p ? (p.fechaNacimiento || p.FechaNacimiento || '') : '';
    const telefonoFormateado = formatTelefonoVenezolano(codigoCelular, celular || telefono);
    return { 
      nombre, 
      apellidos, 
      cedula, 
      direccion, 
      codigoCelular, 
      celular, 
      codigoTelefono, 
      telefono, 
      telefonoFormateado, 
      fechaNacimiento 
    };
  }

  private extractResponsableDataForDoc(pInfo: { nombre: string; apellidos: string; cedula: string; direccion: string; celular: string; telefono: string; telefonoFormateado: string; codigoCelular: string }, meta: any, isParticularResp: boolean) {
    const nombreResp = isParticularResp && meta.nombreResponsable ? meta.nombreResponsable.trim() : `${pInfo.nombre} ${pInfo.apellidos}`.trim();
    const cedulaResp = isParticularResp && meta.cedulaResponsable ? meta.cedulaResponsable.trim() : pInfo.cedula;
    const relacionResp = isParticularResp ? meta.relacionResponsable : 'Titular';
    const direccionResp = isParticularResp && meta.direccionResponsable ? meta.direccionResponsable.trim() : (pInfo.direccion || 'No especificada');

    let telefonoResp: string;
    if (isParticularResp && meta.telefonoResponsable) {
      telefonoResp = formatTelefonoVenezolano(undefined, meta.telefonoResponsable);
    } else {
      telefonoResp = meta.telefonoTitular
        ? formatTelefonoVenezolano(meta.codigoCelularTitular || '0414', meta.telefonoTitular)
        : pInfo.telefonoFormateado;
    }

    return { nombreResp, cedulaResp, relacionResp, direccionResp, telefonoResp };
  }

  imprimirCompromiso() {
    if (this.isInsuranceFlow() || this.tipoIngreso() === TIPO_INGRESO.SEGURO || this.isPdvsaConvenio()) {
      this.imprimirConformidad();
      return;
    }

    const res = this.lastBillResult();
    const p: any = this.selectedPatientData();
    if (!p && !res) {
      this.errorMessage.set('⚠️ No hay datos disponibles para generar el compromiso de pago.');
      return;
    }

    const pInfo = this.extractPatientDataForDoc(p, res);

    const validItems = (this.tipoIngreso() === TIPO_INGRESO.PARTICULAR ? this.garantiasItems() : [])
      .filter(i => i.descripcion && i.descripcion.trim() !== '');
    const validMontoGarantia = validItems.reduce((acc, curr) => acc + (curr.valorEstimado || 0), 0);
    const validDescripcionGarantia = validItems.map(i => i.descripcion).join(', ');

    this.isGeneratingPdf.set(true);
    const meta = this.docMetadata();
    const isParticularResp = this.tipoIngreso() === TIPO_INGRESO.PARTICULAR && meta.esResponsableParticular;
    const respInfo = this.extractResponsableDataForDoc(pInfo, meta, isParticularResp);
    const dias = meta.diasLiquidar > 0 ? meta.diasLiquidar : 21;
    const cuotas = meta.cuotas > 0 ? meta.cuotas : 1;
    const conceptosStr = (() => {
      const marcados = this.serviciosCargados().filter(s => s.mostrarEnCompromiso || s.MostrarEnCompromiso);
      if (marcados.length > 0) {
        return marcados.map(s => s.descripcion || s.Descripcion).join(', ');
      }
      return this.serviciosCargados().map(s => s.descripcion || s.Descripcion).join(', ') || 'Servicios Clínicos y Hospitalarios';
    })();

    const telPacienteFinal = meta.telefonoTitular 
      ? formatTelefonoVenezolano(meta.codigoCelularTitular || '0414', meta.telefonoTitular)
      : pInfo.telefonoFormateado;

    const montoTotal = this.totalCargadoUSD() > 0
      ? this.totalCargadoUSD()
      : Number(res?.montoTotal || 0);
    const pagosFac = this.billingFacade.pagos();
    const montoAbonado = this.billingFacade.totalFacturadoUSD() > 0
      ? this.billingFacade.totalFacturadoUSD()
      : Number(res?.totalPagado ?? 0);
    const saldoPendiente = Math.max(0, Number((montoTotal - montoAbonado).toFixed(2)));
    const abonosReconocidos = pagosFac
      .filter(p => Number(p.equivalenteAbonadoBase) > 0)
      .map(p => ({
        fechaPago: (p as any).fechaPago || (p as any).FechaPago || new Date().toISOString(),
        metodoPago: p.metodoPago || 'Método no especificado',
        referencia: p.referenciaBancaria || undefined,
        montoEquivalenteUSD: Number(p.equivalenteAbonadoBase)
      }));

    const dto = buildCompromisoDto({
      cuentaPorCobrarId: res?.cuentaPorCobrarId || null,
      patient: {
        nombre: pInfo.nombre,
        apellidos: pInfo.apellidos,
        cedula: pInfo.cedula || 'N/A',
        direccion: pInfo.direccion,
        telefono: telPacienteFinal,
        codigoCelular: meta.codigoCelularTitular || pInfo.codigoCelular,
        fechaNacimiento: pInfo.fechaNacimiento
      },
      responsable: {
        nombreResp: respInfo.nombreResp || 'Paciente Titular',
        relacionResp: respInfo.relacionResp || 'Titular',
        cedulaResp: respInfo.cedulaResp || 'N/A',
        direccionResp: respInfo.direccionResp,
        telefonoResp: respInfo.telefonoResp
      },
      conceptosTexto: conceptosStr,
      montoTotal,
      montoAbonado,
      saldoPendiente,
      abonosReconocidos,
      diasLiquidar: dias,
      fechaVencimiento: this.getFechaVencimientoValue(),
      cuotas: cuotas,
      quienAutorizo: meta.quienAutorizo,
      doctorProcedimiento: meta.doctorProcedimiento,
      informacionAdicional: meta.informacionAdicional,
      esPagoCompletado: montoTotal > 0 && saldoPendiente <= 0.005,
      garantias: validItems,
      anexarGarantia: this.tipoIngreso() === 'Particular' && this.anexarGarantia()
    });

    this.facturacionService.generarCompromisoPdf(dto).subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGeneratingPdf.set(false);
      },
      error: (err) => {
        let errMsg = 'Error al generar compromiso de pago';
        if (err.error?.message) errMsg = err.error.message;
        else if (err.error?.error) errMsg = err.error.error;
        else if (err.message) errMsg = err.message;
        this.errorMessage.set(errMsg);
        this.isGeneratingPdf.set(false);
      }
    });
  }

  imprimirConformidad() {
    const res = this.lastBillResult();
    const p: any = this.selectedPatientData();
    if (!res || !p) return;

    this.isGeneratingPdf.set(true);
    const meta = this.docMetadata();
    const pInfo = this.extractPatientDataForDoc(p, res);
    const nombreResp = meta.esBeneficiario && meta.nombreResponsable ? meta.nombreResponsable.trim() : `${pInfo.nombre} ${pInfo.apellidos}`.trim();
    const cedulaResp = meta.esBeneficiario && meta.cedulaResponsable ? meta.cedulaResponsable.trim() : pInfo.cedula;
    const relacionResp = meta.esBeneficiario ? meta.relacionResponsable : 'Titular';

    const dto = buildCompromisoDto({
      cuentaPorCobrarId: res.cuentaPorCobrarId,
      patient: {
        nombre: pInfo.nombre,
        apellidos: pInfo.apellidos,
        cedula: pInfo.cedula,
        direccion: pInfo.direccion,
        telefono: pInfo.telefonoFormateado,
        codigoCelular: pInfo.codigoCelular,
        fechaNacimiento: pInfo.fechaNacimiento
      },
      responsable: {
        nombreResp,
        relacionResp,
        cedulaResp,
        direccionResp: pInfo.direccion,
        telefonoResp: pInfo.telefonoFormateado
      },
      conceptosTexto: this.serviciosCargados().map(s => s.descripcion || s.Descripcion).join(', '),
      montoTotal: this.totalCargadoUSD(),
      diasLiquidar: this.getDiasLiquidarEfectivos(),
      fechaVencimiento: this.getFechaVencimientoEfectivaValue(),
      cuotas: meta.cuotas,
      quienAutorizo: meta.quienAutorizo,
      doctorProcedimiento: meta.doctorProcedimiento,
      informacionAdicional: meta.informacionAdicional,
      esPagoCompletado: this.lastBillResult()?.totalPagado >= this.lastBillResult()?.montoTotal
    });

    this.facturacionService.generarConformidadPdf(dto).subscribe({
      next: (blob) => {
        openBlobInNewTab(blob);
        this.isGeneratingPdf.set(false);
      },
      error: () => {
        this.errorMessage.set('Error al generar conformidad de servicios');
        this.isGeneratingPdf.set(false);
      }
    });
  }

  imprimirGarantia() {
      const res = this.lastBillResult();
      const p: any = this.selectedPatientData();
      if (!res || !p) return;
  
      this.isGeneratingPdf.set(true);
      const meta = this.docMetadata();
      const pInfo = this.extractPatientDataForDoc(p, res);
      const isParticularResp = this.tipoIngreso() === 'Particular' && meta.esResponsableParticular;
      const respInfo = this.extractResponsableDataForDoc(pInfo, meta, isParticularResp);
      const validItems = this.garantiasItems().filter(i => i.descripcion && i.descripcion.trim() !== '');

      const telPacienteGarantia = meta.telefonoTitular
        ? formatTelefonoVenezolano(meta.codigoCelularTitular || '0414', meta.telefonoTitular)
        : pInfo.telefonoFormateado;

      const dto = buildCompromisoDto({
        cuentaPorCobrarId: res.cuentaPorCobrarId,
        patient: {
          nombre: pInfo.nombre,
          apellidos: pInfo.apellidos,
          cedula: pInfo.cedula,
          direccion: pInfo.direccion,
          telefono: telPacienteGarantia,
          codigoCelular: meta.codigoCelularTitular || pInfo.codigoCelular,
          fechaNacimiento: pInfo.fechaNacimiento
        },
        responsable: {
          nombreResp: respInfo.nombreResp || 'Paciente Titular',
          relacionResp: respInfo.relacionResp || 'Titular',
          cedulaResp: respInfo.cedulaResp || 'N/A',
          direccionResp: respInfo.direccionResp,
          telefonoResp: respInfo.telefonoResp
        },
        conceptosTexto: this.serviciosCargados().map(s => s.descripcion || s.Descripcion).join(', '),
        montoTotal: this.totalCargadoUSD(),
        diasLiquidar: meta.diasLiquidar,
        fechaVencimiento: this.getFechaVencimientoValue(),
        cuotas: meta.cuotas,
        quienAutorizo: meta.quienAutorizo,
        doctorProcedimiento: meta.doctorProcedimiento,
        informacionAdicional: meta.informacionAdicional,
        esPagoCompletado: this.lastBillResult()?.totalPagado >= this.lastBillResult()?.montoTotal,
        garantias: validItems,
        anexarGarantia: true
      });
  
      this.facturacionService.generarGarantiaPdf(dto).subscribe({
        next: (blob) => {
          openBlobInNewTab(blob);
          this.isGeneratingPdf.set(false);
        },
        error: () => {
          this.errorMessage.set('Error al generar garantía de pago');
          this.isGeneratingPdf.set(false);
        }
      });
  }

  finalizarFlujoFacturacion() {
    const res = this.lastBillResult();
    const meta = this.docMetadata();
    if (res?.cuentaPorCobrarId) {
      const validItems = (this.tipoIngreso() === 'Particular' && this.anexarGarantia() ? this.garantiasItems() : [])
        .filter(i => i.descripcion?.trim() !== '');
      this.facturacionService.updateARMetadata({
        cuentaPorCobrarId: res.cuentaPorCobrarId,
        quienAutorizo: meta.quienAutorizo || null,
        doctorProcedimiento: meta.doctorProcedimiento || null,
        informacionAdicional: meta.informacionAdicional || null,
        diasLiquidar: this.getDiasLiquidarEfectivos() > 0 ? this.getDiasLiquidarEfectivos() : null,
        fechaVencimiento: this.getFechaVencimientoEfectivaValue(),
        cuotas: meta.cuotas > 0 ? meta.cuotas : null,
        garantiasItems: validItems
      }).subscribe({
        next: () => console.log('Metadata de documentos guardada exitosamente.'),
        error: (err) => console.error('Error al guardar metadata:', err)
      });
    }

    this.resetForm();
    this.billingSuccess.set(false);
    this.lastBillResult.set(null);
  }
}
