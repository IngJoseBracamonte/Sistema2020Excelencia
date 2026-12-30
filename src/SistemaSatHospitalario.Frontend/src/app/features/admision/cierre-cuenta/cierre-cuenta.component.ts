import { Component, inject, signal, computed, effect, OnInit, OnDestroy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AdminBillingService, CuentaAdministrativaDto, CuentaAdministrativaDetailDto } from '../../../core/services/admin-billing.service';
import { FacturacionService, DetallePagoDto, CloseAccountRequest, ResponsableIngreso } from '../../../core/services/facturacion.service';
import { PatientService, PatientRecord } from '../../../core/services/patient.service';
import { AuthService } from '../../../core/services/auth.service';
import { PrintService } from '../../../core/services/print.service';
import { ConveniosService } from '../../../core/services/convenios.service';
import { SettingsService } from '../../../core/services/settings.service';
import { SignalrService } from '../../../core/services/signalr.service';
import { environment } from '../../../../environments/environment';
import { parseNumeric as parseNumericUtil } from '../../../core/utils/currency.util';
import { openBlobInNewTab } from '../../../core/utils/file-download.util';
import { Subscription, firstValueFrom } from 'rxjs';
import { HttpClient } from '@angular/common/http';
import { MedicoService, Medico } from '../../../core/services/medico.service';
import { MultiSedeService, AreaClinica, SedeDto } from '../../../core/services/multi-sede.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { PageHeaderComponent } from '../../../shared/components/page-header/page-header.component';
// Wizard components shared with Enfermeria
import { DynamicStepperComponent } from '../../enfermeria/components/dynamic-stepper/dynamic-stepper.component';
import { NursingCartComponent } from '../../enfermeria/components/nursing-cart/nursing-cart.component';
import { StepCatalogSearchComponent } from '../../enfermeria/components/step-panels/step-catalog-search.component';
import { StepDoctorSelectComponent } from '../../enfermeria/components/step-panels/step-doctor-select.component';
import { StepLabRxPriceComponent } from '../../enfermeria/components/step-panels/step-lab-rx-price.component';
import { StepQuantityComponent } from '../../enfermeria/components/step-panels/step-quantity.component';
import { StepConfirmComponent } from '../../enfermeria/components/step-panels/step-confirm.component';
import { TrasladosDestinoComponent } from '../../enfermeria/components/traslados-destino/traslados-destino.component';
import {
  ServicioCatalogo,
  CartItem,
  StepperMode,
  ItemClassification,
  ITEM_CLASSIFICATIONS
} from '../../enfermeria/enfermeria.component';
import { CatalogItemClassifier } from '../../../core/utils/catalog-item-classifier';
import { TipoServicioEnum } from '../../../core/models/tipo-servicio.enum';
import { buscarServicioInformeCatalogo, esEstudioTecnico, esServicioInforme } from '../../../core/utils/servicio-informe.resolver';
import {
  LucideAngularModule,
  Search,
  RefreshCcw,
  Check,
  X,
  ChevronRight,
  ChevronDown,
  Info,
  Calendar,
  User,
  Clock,
  Plus,
  Trash2,
  Edit,
  DollarSign,
  CreditCard,
  ArrowLeft,
  ArrowRight,
  Activity,
  FileText,
  UserPlus,
  UserCheck,
  Phone
} from 'lucide-angular';

@Component({
  selector: 'app-cierre-cuenta',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    RouterLink,
    LucideAngularModule,
    DynamicStepperComponent,
    NursingCartComponent,
    StepCatalogSearchComponent,
    StepDoctorSelectComponent,
    StepLabRxPriceComponent,
    StepQuantityComponent,
    StepConfirmComponent,
    PageHeaderComponent,
    TrasladosDestinoComponent
  ],
  templateUrl: './cierre-cuenta.component.html',
  styleUrl: './cierre-cuenta.component.css'
})
export class CierreCuentaComponent implements OnInit, OnDestroy {
  // Services
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly adminBillingService = inject(AdminBillingService);
  private readonly facturacionService = inject(FacturacionService);
  private readonly patientService = inject(PatientService);
  private readonly authService = inject(AuthService);
  private readonly printService = inject(PrintService);
  private readonly conveniosService = inject(ConveniosService);
  private readonly settingsService = inject(SettingsService);
  private readonly http = inject(HttpClient);
  private readonly medicoService = inject(MedicoService);
  private readonly multiSedeService = inject(MultiSedeService);
  private readonly signalrService = inject(SignalrService);

  constructor() {
    effect(() => {
      const update = this.signalrService.incomingARUpdates();
      if (update) {
        this.accounts.update(list =>
          list.map(acc =>
            acc.cuentaId === update.cuentaId
              ? {
                  ...acc,
                  total: update.montoTotal,
                  totalPagado: update.montoPagado,
                  saldoPendiente: update.saldoPendiente
                }
              : acc
          )
        );

        const currentSel = this.selectedAccount();
        if (currentSel?.cuentaId === update.cuentaId) {
          this.selectedAccount.set({
            ...currentSel,
            total: update.montoTotal,
            totalPagado: update.montoPagado,
            saldoPendiente: update.saldoPendiente
          });
          this.actionMessage.set(
            `Actualización en tiempo real: Abono registrado en Caja/CxC (Total abonado: $${update.montoPagado.toFixed(2)} USD).`
          );
          setTimeout(() => this.actionMessage.set(null), 5000);
        }
      }
    }, { allowSignalWrites: true });
  }

  readonly icons = {
    Search,
    RefreshCcw,
    Check,
    X,
    ChevronRight,
    ChevronDown,
    Info,
    Calendar,
    User,
    Clock,
    Plus,
    Trash2,
    Edit,
    DollarSign,
    CreditCard,
    ArrowLeft,
    ArrowRight,
    Activity,
    FileText,
    UserPlus,
    UserCheck,
    Phone
  };

  // State Signals
  public type = signal<string>('Hospitalizacion'); // 'Hospitalizacion', 'Emergencia' o 'Clinicas'
  public selectedFiltroSedeId = signal<string>('TODAS');
  public accounts = signal<CuentaAdministrativaDto[]>([]);
  public patientDetailsMap = signal<Record<string, PatientRecord | undefined>>({});
  public searchTerm = signal<string>('');
  public isLoading = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);
  public isGeneratingCorte = signal<boolean>(false);

  // Traslado de Paciente Modal State
  public showTrasladoModal = signal<boolean>(false);
  public allCamas = signal<any[]>([]);
  public sedes = signal<SedeDto[]>([]);

  public sedesClinicasActivas = computed(() =>
    this.sedes().filter(s => {
      if (s.activo === false || s.esPrincipal) return false;
      const cod = (s.codigo || '').toUpperCase();
      return Boolean(s.esAreaAtencion || s.tipoIngresoId != null || (cod !== 'CIRUGIA' && cod !== 'SEDE-CIRUGIA'));
    })
  );

  // Ingresar Paciente Modal State
  public showIngresoModal = signal<boolean>(false);
  public searchIngresoTerm = signal<string>('');
  public patientsEncontrados = signal<PatientRecord[]>([]);
  public isSearchingPatient = signal<boolean>(false);
  public selectedPatientForIngreso = signal<PatientRecord | null>(null);
  public convenioIngresoId = signal<number | null>(null);
  public showNewPatientForm = signal<boolean>(false);
  public selectedCamaId = signal<string | null>(null);
  public camasDisponibles = signal<any[]>([]);
  public camasDisponiblesFiltradas = computed(() => {
    const camas = this.camasDisponibles();
    const activeClinicalSedes = this.sedesClinicasActivas();
    const activeIds = new Set(activeClinicalSedes.map(s => (s.id || '').toLowerCase()));
    const camasActivas = activeIds.size > 0
      ? camas.filter(c => !c.sedeId || activeIds.has((c.sedeId || '').toLowerCase()))
      : camas;

    const filtroSede = this.selectedFiltroSedeId();
    if (filtroSede && filtroSede !== 'TODAS') {
      return camasActivas.filter(c => (c.sedeId || '').toLowerCase() === filtroSede.toLowerCase());
    }

    const currentType = this.type();
    if (!currentType || currentType === 'Clinicas') {
      return camasActivas;
    }

    const sedesDelTipo = activeClinicalSedes.filter(s =>
      this.resolverTipoIngresoDesdeSede(s).toLowerCase() === currentType.toLowerCase()
    );
    if (sedesDelTipo.length > 0) {
      const targetIds = new Set(sedesDelTipo.map(s => (s.id || '').toLowerCase()));
      return camasActivas.filter(c => targetIds.has((c.sedeId || '').toLowerCase()));
    }

    return camasActivas;
  });

  private resolverTipoIngresoDesdeSede(sede: SedeDto | null | undefined): string {
    const code = (sede?.tipoIngresoCodigo || sede?.tipoIngresoNombre || '').toUpperCase();
    if (code.includes('EMERG')) return 'Emergencia';
    if (code.includes('UCI')) return 'UCI';
    if (code.includes('HOSP')) return 'Hospitalizacion';
    const nombre = (sede?.nombre || '').toUpperCase();
    if (nombre.includes('EMERG')) return 'Emergencia';
    if (nombre.includes('UCI')) return 'UCI';
    return 'Hospitalizacion';
  }

  public readonly esFlujoClinico = computed(() => {
    const t = this.type();
    return t === 'Emergencia' || t === 'Hospitalizacion' || t === 'UCI' || t === 'Clinicas';
  });

  public readonly effectiveAdmissionType = computed(() => {
    const t = this.type();
    if (t !== 'Clinicas') return t;
    const bedId = this.selectedCamaId();
    if (bedId) {
      const bed = this.camasDisponibles().find(c => c.camaId === bedId);
      const sede = this.sedesClinicasActivas().find(s => s.id === bed?.sedeId);
      if (sede) return this.resolverTipoIngresoDesdeSede(sede);
    }
    return 'Hospitalizacion';
  });

  public onFiltroSedeCierreChange(sedeIdOrTodas: string): void {
    const value = sedeIdOrTodas || 'TODAS';
    this.selectedFiltroSedeId.set(value);
    this.selectedAccount.set(null);

    if (value === 'TODAS') {
      this.type.set('Clinicas');
    } else {
      const sede = this.sedesClinicasActivas().find(s => s.id === value);
      this.type.set(this.resolverTipoIngresoDesdeSede(sede));
    }
    this.loadOpenAccounts();
  }

  // Step admission & Triage Signals
  public ingresoStep = signal<number>(1);
  public triageSelectedPatientId = signal<string | null>(null);
  public omitirTriage = signal<boolean>(false);

  // Triage & Assessment Inputs
  public triageMotivoConsulta = signal<string>('');
  public triageTensionArterial = signal<string>('');
  public triageFrecuenciaCardiaca = signal<number>(80);
  public triageFrecuenciaRespiratoria = signal<number>(18);
  public triageTemperatura = signal<number>(37.0);
  public triageSaturacionO2 = signal<number>(98);
  public triageGlicemiaCapilar = signal<number | null>(null);
  public triageClasificacion = signal<string>('Nivel III (Amarillo)');

  public triageEstadoConciencia = signal<string>('Alerta');
  public triageGlasgowOcular = signal<number>(4);
  public triageGlasgowVerbal = signal<number>(5);
  public triageGlasgowMotor = signal<number>(6);
  public triageGlasgowTotal = computed(() => Number(this.triageGlasgowOcular()) + Number(this.triageGlasgowVerbal()) + Number(this.triageGlasgowMotor()));

  public triageViaAerea = signal<string>('Permeable');
  public triageVentilacion = signal<string>('Normal');
  public triagePulso = signal<string>('Rítmico');
  public triagePielMucosas = signal<string>('Normocoloreada');
  public triageLlenadoCapilar = signal<string>('< 2 segundos');
  public triagePupilas = signal<string>('Isocóricas');

  public triageAlergiasNinguna = signal<boolean>(true);
  public triageAlergiasEspecificar = signal<string>('');
  public triageAccesosVenososTrae = signal<boolean>(false);
  public triageAccesosVenososLugar = signal<string>('');
  public triagePertenencias = signal<string>('Entregadas a familiar');
  public triageAntecedenteHTA = signal<boolean>(false);
  public triageAntecedenteDiabetes = signal<boolean>(false);
  public triageAntecedenteCardiopatia = signal<boolean>(false);

  // Responsable / Acompañante de Ingreso State
  public registrarResponsableIngreso = signal<boolean>(false);
  public responsableIngresoData = {
    nombresApellidos: '',
    cedulaPasaporte: '',
    parentesco: 'Padre',
    codigoCelular: '0414',
    celular: '',
    telefonoSecundario: '',
    direccionHabitacion: '',
    esGaranteFinanciero: true,
    esContactoEmergencia: true
  };
  public parentescosComunes = ['Padre', 'Madre', 'Cónyuge', 'Hijo(a)', 'Hermano(a)', 'Tutor Legal', 'Otro'];
  public responsableCuentaActual = signal<ResponsableIngreso | null>(null);
  public showModalAsignarResponsable = signal<boolean>(false);

  public esMenorDeEdad = computed(() => {
    const rawDob = this.showNewPatientForm()
      ? this.newPatientData.fechaNacimiento
      : this.selectedPatientForIngreso()?.fechaNacimiento;
    if (!rawDob) return false;
    const dob = new Date(rawDob);
    if (Number.isNaN(dob.getTime())) return false;
    const hoy = new Date();
    let edad = hoy.getFullYear() - dob.getFullYear();
    const m = hoy.getMonth() - dob.getMonth();
    if (m < 0 || (m === 0 && hoy.getDate() < dob.getDate())) {
      edad--;
    }
    return edad < 18;
  });

  public newPatientData = {
    cedula: '',
    nombre: '',
    apellidos: '',
    correo: '',
    celular: '',
    telefono: '',
    direccion: '',
    fechaNacimiento: new Date().toISOString().split('T')[0],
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

  public codigosCelular = ['0416', '0426', '0414', '0424', '0412', '0422'];
  public codigosTelefonoCombinados = ['0274', '0273', '0251', '0212', '0281', '0241', '0416', '0426', '0414', '0424', '0412', '0422'];

  // Selected Account State
  public selectedAccount = signal<CuentaAdministrativaDto | null>(null);
  public estadoFiltro = signal<'Abierta' | 'Facturada'>('Abierta');
  public fechaEgreso = signal<string>(new Date().toISOString().split('T')[0]);
  public horaEgreso = signal<string>(new Date().toTimeString().substring(0, 5));
  public diagnostico = signal<string>('Diagnóstico General / Control Médico');
  public destinoPaciente = signal<string>('Alta Médica');
  public personalRelevo = signal<string>('');
  public mostrarSeccionPago = signal<boolean>(false);
  public mostrarDetalleItems = signal<boolean>(false);

  // Billing Fields
  public tasaCambioDia = signal<number>(36.5);
  public editandoTasa = signal<boolean>(false);
  public tasaEditValue = signal<number>(36.5);

  private readonly catalogService = inject(CatalogService);

  // Payments List (DB-Driven Signal)
  public pagos = signal<DetallePagoDto[]>([]);
  public metodosPagoDb = signal<any[]>([]);
  public nuevoPagoMetodoId = signal<string>('');
  public nuevoPagoMetodo = signal<string>('');
  public nuevoPagoReferencia = signal<string>('');
  public nuevoPagoMontoMoneda = signal<number>(0);
  public cerrarConSaldoPendiente = signal<boolean>(false);

  // Convenios Catalog
  public convenios = signal<any[]>([]);
  public convenioSeleccionadoId = signal<number | null>(null);
  public seguroCoberturaPorcentaje = signal<number>(80); // Default 80% coverage

  // Roles Helpers for Template (V17.0 Standards)
  public canCollectAndClose = computed(() => {
    return this.authService.isCajero() || this.authService.isAdmin();
  });

  public isEmergencyNurse = computed(() => {
    return this.authService.isEmergencyAssistant() && !this.authService.isCajero();
  });

  public isAdmin = computed(() => {
    return this.authService.isAdmin();
  });

  // Clinical Item Loading — Wizard (shared with Enfermeria)
  public servicesCatalog = signal<ServicioCatalogo[]>([]);
  public fastChargeSearchTerm = signal<string>('');
  public filteredServices = signal<ServicioCatalogo[]>([]);
  public selectedService = signal<ServicioCatalogo | null>(null);
  public fastChargeQuantity = signal<number>(1);
  public isSavingFastCharge = signal<boolean>(false);
  public triageHistoryMap = signal<Record<string, any[]>>({});
  // Medicos Catalog
  public medicos = signal<Medico[]>([]);
  public medicoTratanteId = signal<string | null>(null);
  public isSavingMedicoTratante = signal<boolean>(false);
  private medicoSavePromise: Promise<boolean> = Promise.resolve(true);
  // Wizard signals
  public selectedMedicoId = signal<string | null>(null);
  public selectedAreaClinicaId = signal<string | null>(null);
  public areasClinicas = signal<AreaClinica[]>([]);
  public customPrecio = signal<number | null>(null);
  public customHonorario = signal<number | null>(null);
  public activeSuggestions = signal<ServicioCatalogo[]>([]);
  public selectedSuggestions = signal<Record<string, boolean>>({});
  public currentStep = signal<number>(1);
  public activeStepperMode = signal<StepperMode>('catalog');
  public cartItems = signal<CartItem[]>([]);
  public soloConStock = signal<boolean>(true);

  public selectedSedeNombre = computed<string>(() => {
    const areaId = this.selectedAreaClinicaId();
    if (!areaId) return 'Sede No Seleccionada';
    const area = this.areasClinicas().find(a => a.id === areaId);
    return area ? area.nombre : 'Sede Seleccionada';
  });

  public selectedServiceStockDisponible = computed<number>(() => {
    const service = this.selectedService();
    if (!service?.esInventariable) return 999999;
    const inCart = this.cartItems()
      .filter(i => String(i.servicioId) === String(service.id))
      .reduce((acc, i) => acc + i.cantidad, 0);
    const baseStock = Number(service.stockActual ?? 0);
    return Math.max(0, baseStock - inCart);
  });

  public isQuantityExceedingStock = computed<boolean>(() => {
    const service = this.selectedService();
    if (!service?.esInventariable) return false;
    const mode = this.activeStepperMode();
    if (mode !== 'medicamento' && mode !== 'procedimiento') return false;
    const requested = Number(this.fastChargeQuantity() || 0);
    const available = this.selectedServiceStockDisponible();
    return requested > available;
  });

  // Computed: cart total
  public cartTotalUSD = computed(() =>
    this.cartItems().reduce((acc, item) => acc + (item.precioBase + item.honorario) * item.cantidad, 0)
  );
  public cartItemCount = computed(() => this.cartItems().length);

  // Computed: item classification delegated to shared rules engine
  public itemClassification = computed<ItemClassification>(() => CatalogItemClassifier.classifyCatalogItem(this.selectedService()));

  // Computed: medicos filtered by service specialty
  public medicosFiltrados = computed(() => {
    const service = this.selectedService();
    const allMedicos = this.medicos();
    if (!service) return allMedicos;
    const descUpper = (service.descripcion || '').toUpperCase();
    const tipoUpper = (service.tipo || '').toUpperCase();
    const filtered = allMedicos.filter(m => {
      if (!m.especialidad) return false;
      const espClean = m.especialidad.trim().toUpperCase();
      const words = espClean.split(/\s+/);
      const matchesWord = words.some(w => {
        const p = w.substring(0, 4);
        return p.length >= 3 && (descUpper.includes(p) || tipoUpper.includes(p));
      });
      const prefix = espClean.substring(0, 4);
      if (prefix.length < 3) return false;
      return matchesWord || descUpper.includes(prefix) || tipoUpper.includes(prefix);
    });
    return filtered.length > 0 ? filtered : allMedicos;
  });

  // Computed: precio final (base + honorario) por item seleccionado
  public precioFinalCalculado = computed<number>(() => {
    const s = this.selectedService();
    if (!s) return 0;
    const classification = this.itemClassification();
    const customPriceVal = this.customPrecio();
    const pureBasePrice = s.precioUsd ?? 0;
    const basePrice = customPriceVal ?? pureBasePrice;
    if (classification === ITEM_CLASSIFICATIONS.CONSULTA ||
        classification === ITEM_CLASSIFICATIONS.SERVICIO ||
        classification === ITEM_CLASSIFICATIONS.PROCEDIMIENTO) {
      const customHonoraryVal = this.customHonorario();
      const honorario = customHonoraryVal ?? s.honorarioBase ?? 0;
      return basePrice + honorario;
    }
    if (classification === ITEM_CLASSIFICATIONS.LABORATORIO || classification === ITEM_CLASSIFICATIONS.RX) {
      return basePrice;
    }
    const qty = Number(this.fastChargeQuantity()) || 1;
    return basePrice * qty;
  });

  private paramSub!: Subscription;

  // Computed Properties for the Patient Directory (Antesala)
  public filteredAccounts = computed(() => {
    const term = this.searchTerm().toLowerCase().trim();
    const list = this.accounts();
    const filtered = !term ? list : list.filter(acc =>
      acc.pacienteNombre.toLowerCase().includes(term) ||
      acc.pacienteCedula.toLowerCase().includes(term)
    );

    // Ordenar de más reciente a más antiguo (descendente por fecha)
    return filtered.slice().sort((a, b) => {
      const rawA = a.fechaCarga || a.fechaIngreso || a.fechaApertura;
      const rawB = b.fechaCarga || b.fechaIngreso || b.fechaApertura;
      const timeA = rawA ? new Date(rawA).getTime() : 0;
      const timeB = rawB ? new Date(rawB).getTime() : 0;
      const validA = !Number.isNaN(timeA) ? timeA : 0;
      const validB = !Number.isNaN(timeB) ? timeB : 0;
      return (validB - validA) || (b.cuentaId || '').localeCompare(a.cuentaId || '');
    });
  });

  public enrichedAccounts = computed(() => {
    const list = this.filteredAccounts();
    const map = this.patientDetailsMap();
    return list.map((acc) => {
      // Determinamos iniciales del paciente
      const names = (acc.pacienteNombre || '').trim().split(/\s+/);
      const initials = names.map(n => n.charAt(0)).join('').substring(0, 2).toUpperCase();

      // Estado de la cuenta y ubicación real asignada
      const patient = map[acc.pacienteId];
      const status = acc.estado || 'Abierta';
      const room = acc.areaClinicaNombre || (this.type() === 'Hospitalizacion' ? 'Habitación' : 'Box');

      let statusClass = 'text-emerald-400 bg-emerald-500/10 border border-emerald-500/20';
      if (acc.subAreaClinica === 'UCI' || acc.tipoIngreso === 'UCI') {
        statusClass = 'text-rose-500 bg-rose-500/10 border border-rose-500/20';
      } else if (status !== 'Abierta') {
        statusClass = 'text-amber-500 bg-amber-500/10 border border-amber-500/20';
      }

      return {
        ...acc,
        initials,
        status,
        room,
        statusClass,
        grupoSanguineo: patient?.grupoSanguineo || 'N/R',
        fechaNacimiento: patient?.fechaNacimiento
      };
    });
  });

  public capacidadUnidad = computed(() => {
    const activeCount = this.accounts().length;
    return activeCount === 0 ? 0 : Math.min(95, 60 + activeCount * 4);
  });

  public estanciaPromedio = computed(() => {
    const list = this.accounts();
    if (list.length === 0) return 0;
    let totalDays = 0;
    const now = new Date();
    list.forEach(acc => {
      const ingreso = new Date(acc.fechaCarga);
      const diff = now.getTime() - ingreso.getTime();
      const days = Math.ceil(diff / (1000 * 60 * 60 * 24));
      totalDays += days <= 0 ? 1 : days;
    });
    return Math.round((totalDays / list.length) * 10) / 10;
  });

  public calcularEdad(fechaNacimiento: string | null | undefined): string {
    if (!fechaNacimiento) return '—';
    const nacimiento = new Date(fechaNacimiento);
    if (Number.isNaN(nacimiento.getTime())) return '—';

    const hoy = new Date();
    let años = hoy.getFullYear() - nacimiento.getFullYear();
    let meses = hoy.getMonth() - nacimiento.getMonth();
    let dias = hoy.getDate() - nacimiento.getDate();

    if (dias < 0) {
      meses--;
      const mesAnterior = new Date(hoy.getFullYear(), hoy.getMonth(), 0);
      dias += mesAnterior.getDate();
    }
    if (meses < 0) {
      años--;
      meses += 12;
    }

    if (años > 0) return `${años} ${años === 1 ? 'año' : 'años'}`;
    if (meses > 0) return `${meses} ${meses === 1 ? 'mes' : 'meses'}`;
    return `${dias} ${dias === 1 ? 'día' : 'días'}`;
  }

  public alertasCriticosCount = computed(() => {
    return this.enrichedAccounts().filter(a => a.status === 'Crítico').length;
  });

  public recentActivities = computed(() => {
    const list = this.accounts();
    const triageMap = this.triageHistoryMap();
    const activities: any[] = [];

    list.forEach(acc => {
      const name = acc.pacienteNombre;
      const cedula = acc.pacienteCedula;
      const cId = acc.cuentaId;

      // 1. Evento de Admisión
      if (acc.fechaCarga) {
        const date = new Date(acc.fechaCarga);
        activities.push({
          timestamp: date,
          time: this.formatTime(date),
          source: 'SISTEMA',
          message: `Paciente ${name} (Cédula: ${cedula}) ingresado a la sección de ${acc.tipoIngreso}.`,
          badge: 'Ingreso',
          badgeClass: 'bg-blue-500/10 text-blue-400 border border-blue-500/20'
        });
      }

      // 2. Eventos de Servicios/Medicamentos Cargados
      if (acc.detalles && acc.detalles.length > 0) {
        acc.detalles.forEach(item => {
          const date = item.fechaCarga ? new Date(item.fechaCarga) : new Date();
          activities.push({
            timestamp: date,
            time: this.formatTime(date),
            source: 'ENFERMERÍA',
            message: `Servicio de ${item.descripcion} (Cantidad: ${item.cantidad}) cargado a la cuenta de ${name}.`,
            badge: 'Servicio',
            badgeClass: 'bg-indigo-500/10 text-indigo-400 border border-indigo-500/20'
          });
        });
      }

      // 3. Eventos de Triage e Historial Clínico Real
      const triages = triageMap[cId] || [];
      triages.forEach(tr => {
        const rawDate = tr.fechaRegistro || tr.FechaRegistro || acc.fechaCarga;
        const date = new Date(rawDate);
        const user = tr.usuarioRegistro || tr.UsuarioRegistro || 'sistema';

        activities.push({
          timestamp: date,
          time: this.formatTime(date),
          source: 'ENFERMERÍA',
          message: `Valoración física y triage inicial registrados por ${user} para ${name}.`,
          badge: 'Triage',
          badgeClass: 'bg-emerald-500/10 text-emerald-400 border border-emerald-500/20'
        });

        this.processTriageAlerts(tr, date, name, cedula, activities);
      });
    });

    // Ordenar por fecha decreciente
    activities.sort((a, b) => b.timestamp.getTime() - a.timestamp.getTime());

    // Si está vacío, mostrar mensaje de información por defecto
    if (activities.length === 0) {
      activities.push({
        timestamp: new Date(),
        time: this.formatTime(new Date()),
        source: 'SISTEMA',
        message: `No hay pacientes activos en la sección de ${this.type()} en este momento.`,
        badge: 'Info',
        badgeClass: 'bg-blue-500/10 text-blue-400 border border-blue-500/20'
      });
    }

    return activities;
  });

  private processTriageAlerts(tr: any, date: Date, name: string, cedula: string, activities: any[]): void {
    const fc = tr.frecuenciaCardiaca ?? tr.FrecuenciaCardiaca;
    if (fc !== undefined && fc > 0 && (fc > 100 || fc < 60)) {
      activities.push({
        timestamp: new Date(date.getTime() + 1000),
        time: this.formatTime(date),
        source: 'SISTEMA',
        message: `ALERTA: Frecuencia cardíaca fuera de rango (${fc} lpm) para paciente ${name} (ID: ${cedula}).`,
        badge: 'Alerta',
        badgeClass: 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
      });
    }

    const temp = tr.temperatura ?? tr.Temperatura;
    if (temp !== undefined && temp > 0 && (temp > 37.8 || temp < 35.5)) {
      activities.push({
        timestamp: new Date(date.getTime() + 2000),
        time: this.formatTime(date),
        source: 'SISTEMA',
        message: `ALERTA: Temperatura corporal fuera de rango (${temp} °C) para paciente ${name} (ID: ${cedula}).`,
        badge: 'Alerta',
        badgeClass: 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
      });
    }

    const sat = tr.saturacionO2 ?? tr.SaturacionO2;
    if (sat !== undefined && sat > 0 && sat < 95) {
      activities.push({
        timestamp: new Date(date.getTime() + 3000),
        time: this.formatTime(date),
        source: 'SISTEMA',
        message: `ALERTA: Saturación de O2 baja (${sat}%) para paciente ${name} (ID: ${cedula}).`,
        badge: 'Alerta',
        badgeClass: 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
      });
    }

    const glasgow = tr.glasgowTotal ?? tr.GlasgowTotal;
    if (glasgow !== undefined && glasgow > 0 && glasgow < 15) {
      activities.push({
        timestamp: new Date(date.getTime() + 4000),
        time: this.formatTime(date),
        source: 'SISTEMA',
        message: `ALERTA: Compromiso neurológico detectado (Glasgow: ${glasgow}/15) para paciente ${name} (ID: ${cedula}).`,
        badge: 'Alerta',
        badgeClass: 'bg-rose-500/10 text-rose-500 border border-rose-500/20'
      });
    }
  }

  private formatTime(date: Date): string {
    return date.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  }

  // Calculations
  public subtotalServicios = computed(() => {
    const acc = this.selectedAccount();
    if (!acc) return 0;
    let sum = 0;
    if (acc.detalles && acc.detalles.length > 0) {
      sum = acc.detalles.reduce((accSum, d) => {
        if (d.incluidoEnTarifaBase) return accSum;
        const p = Number(d.precio || 0);
        const q = Number(d.cantidad || 1);
        return accSum + (p * q);
      }, 0);
    }
    if (sum <= 0 && acc.total > 0) {
      sum = acc.total;
    }
    const cartSum = this.cartTotalUSD() || 0;
    return sum + cartSum;
  });

  public totalGeneral = computed(() => {
    return this.subtotalServicios();
  });

  public coberturaSeguro = computed(() => {
    const isInsurance = this.nuevoPagoMetodo() === 'Seguro Médico (Convenio)';
    if (!isInsurance) return 0;
    const total = this.totalGeneral();
    const pct = this.seguroCoberturaPorcentaje() / 100;
    return Math.round(total * pct * 100) / 100;
  });

  public totalPagadoLocal = computed(() => {
    return this.pagos().reduce((accSum, p) => accSum + p.equivalenteAbonadoBase, 0);
  });

  public totalPagadoPrevio = computed(() => this.selectedAccount()?.totalPagado || 0);

  public totalAPagarPaciente = computed(() => {
    const total = this.totalGeneral();
    const cob = this.coberturaSeguro();
    const neto = Math.max(0, total - cob);
    const pagadoPrevio = this.totalPagadoPrevio();
    const abonosLocales = this.totalPagadoLocal();
    const restante = neto - pagadoPrevio - abonosLocales;
    return restante <= 0.005 ? 0 : Math.round(restante * 100) / 100;
  });

  public avisoSobrepasoPago = computed<string | null>(() => {
    const total = this.totalGeneral();
    const cob = this.coberturaSeguro();
    const pagadoPrevio = this.totalPagadoPrevio();
    const netoDespuesDePrevios = Math.max(0, total - cob - pagadoPrevio);
    const abonosLocales = this.totalPagadoLocal();
    const exceso = abonosLocales - netoDespuesDePrevios;
    if (exceso > 0.005) {
      return `⚠️ AVISO DE SOBREPASO: El monto en el carrito ($${abonosLocales.toFixed(2)} USD) supera el saldo restante de la cuenta ($${netoDespuesDePrevios.toFixed(2)} USD) por $${exceso.toFixed(2)} USD. Verifique si otro cajero ya procesó un abono.`;
    }
    return null;
  });

  // Pago en edición: moneda del método, equivalente USD y proyección del restante
  public esMetodoNuevoPagoEnBs = computed(() => this.esMetodoEnBs(this.nuevoPagoMetodo()));

  public simboloMonedaNuevoPago = computed(() => this.esMetodoNuevoPagoEnBs() ? 'Bs.' : '$');

  public equivalenteUsdNuevoPago = computed(() =>
    this.convertirMontoAUsd(this.nuevoPagoMontoMoneda(), this.esMetodoNuevoPagoEnBs()));

  public restanteTrasNuevoPago = computed(() => {
    const diff = this.totalAPagarPaciente() - this.equivalenteUsdNuevoPago();
    return diff <= 0.005 ? 0 : Math.round(diff * 100) / 100;
  });

  public restanteEnMonedaNuevoPago = computed(() => {
    const restanteUsd = this.totalAPagarPaciente();
    return this.esMetodoNuevoPagoEnBs()
      ? Math.round(restanteUsd * this.tasaCambioDia() * 100) / 100
      : restanteUsd;
  });

  public esMetodoEnBs(nombreMetodo: string): boolean {
    const metodoInfo = this.metodosPagoDb().find((m: any) => (m.nombre || m.valor) === nombreMetodo);
    return metodoInfo?.grupoMoneda === 2 || metodoInfo?.monedaCodigo === 'VES' || metodoInfo?.moneda === 'VES' || metodoInfo?.esUSD === false || metodoInfo?.isUSD === false;
  }

  public esPagoEnBs(pago: DetallePagoDto): boolean {
    return this.esMetodoEnBs(pago.metodoPago);
  }

  private convertirMontoAUsd(monto: number, esBs: boolean): number {
    if (!esBs) return monto;
    const tasa = this.tasaCambioDia();
    return tasa > 0 ? Math.round(monto / tasa * 100) / 100 : 0;
  }

  // Calculate Estancia Days
  public diasEstancia = computed(() => {
    const acc = this.selectedAccount();
    if (!acc) return 1;
    const ingreso = new Date(acc.fechaCarga);
    const egreso = new Date(`${this.fechaEgreso()}T${this.horaEgreso()}:00`);
    const diff = egreso.getTime() - ingreso.getTime();
    const days = Math.ceil(diff / (1000 * 60 * 60 * 24));
    return days <= 0 ? 1 : days;
  });

  ngOnInit() {
    // 1. Cargar Tasa de Cambio Inicial
    this.settingsService.getTasa().subscribe({
      next: (res) => this.tasaCambioDia.set(res.monto),
      error: () => this.tasaCambioDia.set(36.5)
    });

    // 2. Cargar Convenios y Métodos de Pago DB-Driven
    this.conveniosService.getAll().subscribe({
      next: (res) => this.convenios.set(res),
      error: (err) => console.error('[CIERRE-CUENTA] Error convenios:', err)
    });

    this.catalogService.getPaymentMethods(true).subscribe({
      next: (methods) => {
        this.metodosPagoDb.set(methods || []);
        if (methods && methods.length > 0) {
          const firstId = methods[0].id || methods[0].valor || methods[0].nombre;
          this.nuevoPagoMetodoId.set(firstId);
          this.nuevoPagoMetodo.set(methods[0].nombre || methods[0].valor);
        }
      },
      error: (err) => console.error('[CIERRE-CUENTA] Error metodos pago:', err)
    });

    // 3. Suscribirse a los parámetros de la ruta para detectar el tipo de ingreso
    this.paramSub = this.route.params.subscribe(params => {
      const routeType = params['type'];
      if (routeType === 'Hospitalizacion' || routeType === 'Emergencia') {
        this.type.set(routeType);
      } else {
        this.type.set('Hospitalizacion'); // Default
      }
      this.selectedAccount.set(null); // Resetear selección al cambiar de área
      this.loadOpenAccounts();
    });

    // 3.1 Suscribirse a los queryParams para auto-seleccionar paciente
    this.route.queryParams.subscribe(queryParams => {
      const cedula = queryParams['cedula'];
      if (cedula) {
        this.searchTerm.set(cedula);
      }
    });

    // 4. Cargar catálogo unificado de servicios/medicamentos con filtro de stock inicial
    this.loadCatalogForSede(this.selectedAreaClinicaId(), this.soloConStock());

    // 5. Cargar catálogo de médicos activos
    this.medicoService.getAll().subscribe({
      next: (res) => this.medicos.set(res.filter(m => m.activo)),
      error: (err) => console.error('[CIERRE-CUENTA] Error al cargar médicos:', err)
    });

    // 5.1 Cargar Sedes Operativas (excluyendo la Sede Principal / Almacén Central)
    this.multiSedeService.getSedes().subscribe({
      next: (sedes) => {
        this.sedes.set(sedes || []);
      },
      error: (err) => console.error('[CIERRE-CUENTA] Error al cargar sedes:', err)
    });

    // 5.2 Cargar Áreas Clínicas reales de la Base de Datos
    this.multiSedeService.getAreasClinicas().subscribe({
      next: (areas) => {
        const activas = (areas || []).filter(a => a.activo !== false);
        this.areasClinicas.set(activas);
        if (this.selectedAccount()) {
          this.autoSelectAreaClinicaForAccount(this.selectedAccount());
        }
      },
      error: (err) => console.error('[CIERRE-CUENTA] Error al cargar áreas clínicas:', err)
    });

    // 6. Cargar áreas clínicas (camas)
    this.loadCamasDisponibles();
  }

  public loadCamasDisponibles() {
    this.http.get<any[]>(`${environment.apiUrl}/api/AreaClinica/monitoreo`).subscribe({
      next: (res) => {
        this.allCamas.set(res || []);
        // Almacenar todas las camas y filtrar las disponibles
        const libres = (res || []).filter((c: any) => c.estado === 'Disponible');
        this.camasDisponibles.set(libres);
      },
      error: (err) => console.error('[CIERRE-CUENTA] Error al cargar áreas clínicas/camas:', err)
    });
  }

  ngOnDestroy() {
    if (this.paramSub) {
      this.paramSub.unsubscribe();
    }
  }

  // Cargar cuentas abiertas del tipo/sede actual
  public loadOpenAccounts() {
    this.isLoading.set(true);
    const filtroSede = this.selectedFiltroSedeId();
    const obs = (filtroSede && filtroSede !== 'TODAS')
      ? this.adminBillingService.getCuentasAdministrativas(undefined, this.type(), this.estadoFiltro(), filtroSede)
      : this.adminBillingService.getCuentasAdministrativas(undefined, this.type(), this.estadoFiltro());
    obs.subscribe({
      next: (res) => {
        this.accounts.set(res);
        this.isLoading.set(false);

        // Auto re-seleccionar la cuenta activa actual para ver cambios (como nuevos items cargados)
        const currentSel = this.selectedAccount();
        if (currentSel) {
          const updated = res.find(acc => acc.cuentaId === currentSel.cuentaId);
          if (updated) {
            this.selectedAccount.set(updated);
          } else {
            this.selectedAccount.set(null); // Si ya se cerró/no está, deseleccionar
          }
        } else {
          // Auto-seleccionar cuenta basada en queryParam de cédula
          const cedulaParam = this.route.snapshot.queryParams['cedula'];
          if (cedulaParam) {
            const matchedAcc = res.find(acc => acc.pacienteCedula === cedulaParam);
            if (matchedAcc) {
              this.selectAccount(matchedAcc);
            }
          }
        }

        // Cargar detalles de pacientes y triage en paralelo
        res.forEach(acc => {
          this.patientService.searchPatients(acc.pacienteCedula).subscribe({
            next: (patients) => {
              const match = patients.find(p => p.id === acc.pacienteId);
              if (match) {
                this.patientDetailsMap.update(map => {
                  map[acc.pacienteId] = match;
                  return { ...map };
                });
              }
            }
          });

          // Cargar triage del backend para alertas reales
          this.http.get<any[]>(`${environment.apiUrl}/api/Enfermeria/TriageHistorial/${acc.cuentaId}`).subscribe({
            next: (history) => {
              this.triageHistoryMap.update(map => {
                map[acc.cuentaId] = history;
                return { ...map };
              });
            },
            error: (err) => console.error(`[CIERRE-CUENTA] Error al cargar triage de cuenta ${acc.cuentaId}:`, err)
          });
        });
      },
      error: (err) => {
        console.error('[CIERRE-CUENTA] Error al cargar cuentas:', err);
        this.errorMessage.set('Error al cargar la lista de pacientes activos.');
        this.isLoading.set(false);
      }
    });
  }

  // Seleccionar un paciente para ir al Cierre de Cuenta
  public selectAccount(acc: CuentaAdministrativaDto) {
    this.selectedAccount.set(acc);
    this.fechaEgreso.set(new Date().toISOString().split('T')[0]);
    this.horaEgreso.set(new Date().toTimeString().substring(0, 5));
    this.pagos.set([]); // Limpiar pagos temporales
    this.diagnostico.set('Diagnóstico General / Control Médico');
    this.destinoPaciente.set('Alta Médica');
    // Cargar médico tratante si la cuenta lo posee
    // Solo seleccionar el médico guardado en CuentasServicios.MedicoId.
    // Los médicos de detalles/cirugías son respaldo para el PDF, no asignación persistida de la cuenta.
    this.medicoTratanteId.set(acc.medicoId ?? null);
    this.medicoSavePromise = Promise.resolve(true);
    this.isSavingMedicoTratante.set(false);
    this.mostrarSeccionPago.set(false);
    this.mostrarDetalleItems.set(false);

    // Si la cuenta ya tiene convenio pre-configurado
    if (acc.convenioId) {
      this.convenioSeleccionadoId.set(acc.convenioId);
      this.nuevoPagoMetodo.set('Seguro Médico (Convenio)');
    } else {
      this.convenioSeleccionadoId.set(null);
      this.nuevoPagoMetodo.set('Particular - Tarjeta de Crédito/Débito');
    }

    // Auto-seleccionar el área clínica de carga
    this.autoSelectAreaClinicaForAccount(acc);

    // Cargar Responsable de Ingreso asignado a la cuenta
    this.responsableCuentaActual.set(null);
    this.facturacionService.obtenerResponsableCuenta(acc.cuentaId).subscribe({
      next: (resp) => this.responsableCuentaActual.set(resp),
      error: () => this.responsableCuentaActual.set(null)
    });
  }

  public autoSelectAreaClinicaForAccount(account: CuentaAdministrativaDto | null): void {
    if (!account) return;
    // Evitar heredar la ubicación de la cuenta seleccionada anteriormente.
    this.selectedAreaClinicaId.set(null);
    const areas = this.areasClinicas();
    if (!areas || areas.length === 0) return;

    // La cuenta ya fue admitida: respetar el AreaClinicaId persistido.
    const areaPersistida = account.areaClinicaId
      ? areas.find(area => area.id === account.areaClinicaId)
      : undefined;

    if (areaPersistida) {
      this.selectedAreaClinicaId.set(areaPersistida.id);
      this.loadCatalogForSede(areaPersistida.sedeId || account.sedeId || areaPersistida.id, this.soloConStock());
      return;
    }

    // Compatibilidad con cuentas antiguas que solo guardaron nombre o subárea.
    // No usar el tipo de ingreso ni la primera área como fallback.
    const terms = [account.areaClinicaNombre, account.subAreaClinica]
      .map(value => (value || '').toLowerCase().trim())
      .filter(Boolean);

    const normalize = (value: string) =>
      value.normalize('NFD').replace(/[\\u0300-\\u036f]/g, '').trim();

    const normalizedAreas = areas.map(area => ({
      area,
      nombre: normalize((area.nombre || '').toLowerCase()),
      codigo: normalize((area.codigo || '').toLowerCase())
    }));

    let matchedArea: AreaClinica | undefined;
    for (const term of terms) {
      const normalizedTerm = normalize(term);
      matchedArea = normalizedAreas.find(item =>
        item.nombre === normalizedTerm || item.codigo === normalizedTerm
      )?.area;

      if (!matchedArea) {
        matchedArea = normalizedAreas.find(item =>
          item.nombre.includes(normalizedTerm) || normalizedTerm.includes(item.nombre)
        )?.area;
      }

      if (matchedArea) break;
    }

    this.selectedAreaClinicaId.set(matchedArea?.id ?? null);
    const sedeCatalogo = matchedArea?.sedeId || account.sedeId || null;
    if (sedeCatalogo) {
      this.loadCatalogForSede(sedeCatalogo, this.soloConStock());
    }
  }

  // Volver a la Antesala (Directorio de Pacientes)
  public deselectAccount() {
    this.selectedAccount.set(null);
    this.responsableCuentaActual.set(null);
    this.showModalAsignarResponsable.set(false);
    this.mostrarSeccionPago.set(false);
    this.mostrarDetalleItems.set(false);
    this.loadOpenAccounts();
  }

  public abrirModalEditarResponsable(): void {
    const resp = this.responsableCuentaActual();
    if (resp) {
      this.responsableIngresoData.cedulaPasaporte = resp.cedulaPasaporte || '';
      this.responsableIngresoData.nombresApellidos = resp.nombresApellidos || '';
      this.responsableIngresoData.parentesco = resp.parentesco || 'Padre';
      this.responsableIngresoData.direccionHabitacion = resp.direccionHabitacion || '';
      this.responsableIngresoData.esGaranteFinanciero = resp.esGaranteFinanciero ?? true;
      this.responsableIngresoData.esContactoEmergencia = resp.esContactoEmergencia ?? true;

      if (resp.telefonoPrincipal?.includes('-')) {
        const [cod, num] = resp.telefonoPrincipal.split('-');
        this.responsableIngresoData.codigoCelular = cod;
        this.responsableIngresoData.celular = num;
      } else {
        this.responsableIngresoData.celular = resp.telefonoPrincipal || '';
      }

      this.responsableIngresoData.telefonoSecundario = resp.telefonoSecundario || '';
    } else {
      this.responsableIngresoData.cedulaPasaporte = '';
      this.responsableIngresoData.nombresApellidos = '';
      this.responsableIngresoData.parentesco = 'Padre';
      this.responsableIngresoData.celular = '';
      this.responsableIngresoData.telefonoSecundario = '';
      this.responsableIngresoData.direccionHabitacion = '';
      this.responsableIngresoData.esGaranteFinanciero = true;
      this.responsableIngresoData.esContactoEmergencia = true;
    }
    this.registrarResponsableIngreso.set(true);
    this.showModalAsignarResponsable.set(true);
  }

  public guardarResponsableParaCuentaActual(): void {
    const acc = this.selectedAccount();
    if (!acc) return;
    const payload = this.buildResponsablePayload();
    if (!payload || !payload.nombresApellidos || !payload.telefonoPrincipal) {
      this.errorMessage.set('Debe ingresar al menos los nombres y el teléfono celular del responsable.');
      return;
    }

    this.isLoading.set(true);
    this.facturacionService.guardarResponsableCuenta(acc.cuentaId, payload).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.responsableCuentaActual.set(payload);
        this.showModalAsignarResponsable.set(false);
        this.actionMessage.set('Responsable guardado exitosamente.');
        setTimeout(() => this.actionMessage.set(null), 4000);
      },
      error: (err: any) => {
        this.isLoading.set(false);
        this.errorMessage.set(err?.error?.message || err?.error || 'Error al guardar el responsable.');
      }
    });
  }

  // Métodos de Traslado y Ubicación de Paciente
  public abrirModalTraslado(): void {
    this.loadCamasDisponibles();
    this.showTrasladoModal.set(true);
  }

  public cerrarModalTraslado(): void {
    this.showTrasladoModal.set(false);
  }

  public onTrasladoFinalizado(mensaje: string): void {
    this.showTrasladoModal.set(false);
    this.actionMessage.set(mensaje || 'Traslado procesado exitosamente.');
    setTimeout(() => this.actionMessage.set(null), 5000);
    this.loadOpenAccounts();
    this.loadCamasDisponibles();
  }

  public onTrasladoError(mensaje: string): void {
    this.errorMessage.set(mensaje || 'Ocurrió un error al procesar el traslado.');
    setTimeout(() => this.errorMessage.set(null), 5000);
  }

  public obtenerUbicacionActual(): string {
    const acc = this.selectedAccount();
    if (!acc) return 'NO ASIGNADA';

    const cama = this.allCamas().find(c =>
      c.cuentaId === acc.cuentaId ||
      (acc.areaClinicaId && (c.camaId === acc.areaClinicaId || c.id === acc.areaClinicaId))
    );
    if (cama?.sedeNombre) {
      return cama.sedeNombre;
    }
    return acc.subAreaClinica || acc.areaClinicaNombre || acc.tipoIngreso || (this.type() === 'Hospitalizacion' ? 'HOSPITALIZACIÓN' : this.type());
  }

  public obtenerCamaActual(): string {
    const acc = this.selectedAccount();
    if (!acc) return 'SIN CAMA';

    const cama = this.allCamas().find(c =>
      c.cuentaId === acc.cuentaId ||
      (acc.areaClinicaId && (c.camaId === acc.areaClinicaId || c.id === acc.areaClinicaId))
    );
    if (cama) {
      return `${cama.nombre} (${cama.codigo})`;
    }
    if (acc.areaClinicaNombre) {
      return acc.areaClinicaNombre;
    }
    return 'SIN ASIGNAR';
  }

  // Cálculo de edad real a partir de fecha de nacimiento
  public getPatientAge(fechaNacStr?: string): string {
    if (!fechaNacStr) return 'N/R';
    const birth = new Date(fechaNacStr);
    if (Number.isNaN(birth.getTime())) return 'N/R';
    const ageDifMs = Date.now() - birth.getTime();
    const ageDate = new Date(ageDifMs);
    const age = Math.abs(ageDate.getUTCFullYear() - 1970);
    const dateStr = birth.toLocaleDateString('es-ES', { day: '2-digit', month: '2-digit', year: 'numeric' });
    return `${age} años (FN: ${dateStr})`;
  }

  // Tasa de Cambio Handlers
  public editarTasa() {
    this.tasaEditValue.set(this.tasaCambioDia());
    this.editandoTasa.set(true);
  }

  public guardarTasa() {
    if (this.tasaEditValue() <= 0) {
      this.errorMessage.set('La tasa de cambio debe ser mayor a cero.');
      return;
    }
    this.settingsService.updateTasa(this.tasaEditValue()).subscribe({
      next: () => {
        this.tasaCambioDia.set(this.tasaEditValue());
        this.editandoTasa.set(false);
        this.actionMessage.set('Tasa de cambio actualizada con éxito.');
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err) => {
        let errorMsg = 'Error al actualizar la tasa de cambio.';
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

  // Payments Management
  public onMontoNuevoPagoChange(valor: string | number | null): void {
    this.nuevoPagoMontoMoneda.set(this.parseNumeric(valor, 0));
  }

  public agregarPago() {
    const esBs = this.esMetodoNuevoPagoEnBs();
    let monto = this.nuevoPagoMontoMoneda();
    if (monto <= 0) {
      monto = this.restanteEnMonedaNuevoPago();
    }

    if (monto <= 0) {
      this.errorMessage.set('Ingrese un monto de pago válido mayor a cero.');
      return;
    }

    const equiv = this.convertirMontoAUsd(monto, esBs);

    const nuevoPago: DetallePagoDto = {
      metodoPago: this.nuevoPagoMetodo(),
      referenciaBancaria: this.nuevoPagoReferencia().trim() || 'EFECTIVO/SIN REF',
      montoAbonadoMoneda: monto,
      equivalenteAbonadoBase: equiv
    };

    this.pagos.update(list => [...list, nuevoPago]);
    this.nuevoPagoReferencia.set('');
    this.nuevoPagoMontoMoneda.set(0);
    this.errorMessage.set(null);
  }

  public eliminarPago(index: number) {
    this.pagos.update(list => list.filter((_, i) => i !== index));
  }

  // Administracion de Detalles de la Cuenta
  public selectedDetailToEdit = signal<CuentaAdministrativaDetailDto | null>(null);
  public editPrecio = 0;
  public editHonorario = 0;
  public editCantidad = 1;
  public modalErrorMessage = signal<string | null>(null);

  public iniciarEdicionDetalle(item: CuentaAdministrativaDetailDto) {
    this.selectedDetailToEdit.set(item);
    this.editPrecio = item.precio;
    this.editHonorario = item.honorario;
    this.editCantidad = item.cantidad;
    this.modalErrorMessage.set(null);
  }

  public cancelarEdicionDetalle() {
    this.selectedDetailToEdit.set(null);
    this.modalErrorMessage.set(null);
  }

  public parseNumeric(value: any, defaultValue: number = 0): number {
    return parseNumericUtil(value, defaultValue);
  }

  public guardarEdicionDetalle() {
    const detail = this.selectedDetailToEdit();
    const account = this.selectedAccount();
    if (!detail || !account) return;

    const precioSanitizado = this.parseNumeric(this.editPrecio, 0);
    const honorarioSanitizado = this.parseNumeric(this.editHonorario, 0);
    const cantidadSanitizada = this.parseNumeric(this.editCantidad, 1);

    if (cantidadSanitizada <= 0) {
      this.modalErrorMessage.set('La cantidad debe ser mayor a 0.');
      return;
    }

    this.isLoading.set(true);
    this.modalErrorMessage.set(null);
    this.errorMessage.set(null);

    const command = {
      cuentaId: account.cuentaId,
      correccionesPrecios: [
        {
          detalleId: detail.id,
          nuevoPrecio: precioSanitizado,
          nuevoHonorario: honorarioSanitizado,
          nuevaCantidad: cantidadSanitizada
        }
      ]
    };

    this.adminBillingService.updateCuentaAdministrativa(command as any).subscribe({
      next: () => {
        // Actualizar localmente el detalle en selectedAccount para reactividad inmediata
        const currentAccount = this.selectedAccount();
        if (currentAccount && currentAccount.detalles) {
          const updatedDetalles = currentAccount.detalles.map(d => {
            if (d.id === detail.id) {
              return {
                ...d,
                precio: precioSanitizado,
                honorario: honorarioSanitizado,
                cantidad: cantidadSanitizada
              };
            }
            return d;
          });
          this.selectedAccount.set({
            ...currentAccount,
            detalles: updatedDetalles
          });
        }

        this.actionMessage.set('Detalle de servicio actualizado con éxito.');
        this.isLoading.set(false);
        this.selectedDetailToEdit.set(null);
        this.modalErrorMessage.set(null);
        this.loadOpenAccounts();
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err: any) => {
        console.error('[CIERRE-CUENTA] Error al editar detalle:', err);
        const errMsg = err.error?.Error || err.error?.error || err.error?.message || 'Error al actualizar detalle.';
        this.modalErrorMessage.set(errMsg);
        this.errorMessage.set(errMsg);
        this.isLoading.set(false);
      }
    });
  }

  public anularDetalleServicio(item: CuentaAdministrativaDetailDto) {
    const account = this.selectedAccount();
    if (!account) return;

    const confirmDel = confirm(`¿Está seguro de que desea anular el servicio "${item.descripcion}" de la cuenta?`);
    if (!confirmDel) return;

    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.facturacionService.quitarServicio(account.cuentaId, item.id).subscribe({
      next: () => {
        this.actionMessage.set('Servicio anulado y removido de la cuenta con éxito.');
        this.isLoading.set(false);
        this.loadOpenAccounts();
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err: any) => {
        console.error('[CIERRE-CUENTA] Error al anular servicio:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al anular el servicio.');
        this.isLoading.set(false);
      }
    });
  }

  public toggleCortesiaDetalle(item: CuentaAdministrativaDetailDto, incluido: boolean) {
    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.adminBillingService.actualizarCortesiaDetalle(item.id, incluido).subscribe({
      next: () => {
        this.actionMessage.set(
          incluido
            ? `Servicio "${item.descripcion}" colocado en $0.00 y omitido del Corte de Cuenta.`
            : `Servicio "${item.descripcion}" incluido nuevamente en el Corte de Cuenta.`
        );
        this.isLoading.set(false);
        this.loadOpenAccounts();
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err: any) => {
        console.error('[CIERRE-CUENTA] Error al actualizar exclusión del Corte de Cuenta:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al actualizar la exclusión del Corte de Cuenta.');
        this.isLoading.set(false);
      }
    });
  }

  public revertirCheckOutActual() {
    const account = this.selectedAccount();
    if (!account) return;

    const confirmRev = confirm(`¿Está seguro de que desea revertir el Check-Out / Alta de la cuenta de "${account.pacienteNombre}"? Esto reabrirá la cuenta y restablecerá la cama como ocupada.`);
    if (!confirmRev) return;

    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.adminBillingService.revertirCheckOut(account.cuentaId).subscribe({
      next: () => {
        this.actionMessage.set('Check-Out revertido con éxito. Cuenta reabierta y cama restablecida.');
        this.isLoading.set(false);
        this.estadoFiltro.set('Abierta');
        this.loadOpenAccounts();
        this.deselectAccount();
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err: any) => {
        console.error('[CIERRE-CUENTA] Error al revertir check-out:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al revertir check-out.');
        this.isLoading.set(false);
      }
    });
  }

  public devolverInsumoQuirofano(item: CuentaAdministrativaDetailDto) {
    const account = this.selectedAccount();
    if (!account) return;

    const cantStr = prompt(`Ingrese la cantidad a devolver para "${item.descripcion}" (Máximo asignado: ${item.cantidad}):`, '1');
    if (cantStr === null) return;
    const cant = Number(cantStr);
    if (Number.isNaN(cant) || cant <= 0 || cant > item.cantidad) {
      alert('Cantidad inválida.');
      return;
    }

    this.isLoading.set(true);
    this.errorMessage.set(null);
    this.adminBillingService.devolverInsumoCirugia(account.cuentaId, item.servicioId, cant).subscribe({
      next: () => {
        this.actionMessage.set(`Se devolvieron ${cant} unidades de "${item.descripcion}" con éxito.`);
        this.isLoading.set(false);
        this.loadOpenAccounts();
        setTimeout(() => this.actionMessage.set(null), 3000);
      },
      error: (err: any) => {
        console.error('[CIERRE-CUENTA] Error al devolver insumo:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al procesar devolución de Quirófano.');
        this.isLoading.set(false);
      }
    });
  }

  // Print Emergency Release Report
  public imprimirReporteEgreso() {
    const acc = this.selectedAccount();
    if (!acc) return;

    const triages = this.triageHistoryMap()[acc.cuentaId] || [];
    const patientData = {
      diagnostico: this.diagnostico()
    };
    const loggedInUser = this.authService.currentUser()?.username || 'user_emergencia';

    const content = this.printService.generateDischargeReportHtml(
      patientData,
      acc,
      triages,
      this.destinoPaciente(),
      this.personalRelevo(),
      loggedInUser,
      this.responsableCuentaActual()
    );

    this.printService.print(content, `Reporte_Egreso_${acc.pacienteCedula}`);
  }

  public onMedicoTratanteChange(medicoId: string | null): void {
    const normalizado = medicoId && medicoId !== 'null' ? medicoId : null;
    this.medicoTratanteId.set(normalizado);

    const acc = this.selectedAccount();
    if (!acc?.cuentaId || (acc.medicoId ?? null) === normalizado) return;

    // Serializar cambios rápidos para que la última selección sea la última que llegue al servidor.
    this.medicoSavePromise = this.medicoSavePromise
      .catch(() => false)
      .then(() => this.persistirMedicoTratante(acc.cuentaId, normalizado));
  }

  private async persistirMedicoTratante(cuentaId: string, medicoId: string | null): Promise<boolean> {
    this.isSavingMedicoTratante.set(true);
    try {
      await firstValueFrom(this.adminBillingService.actualizarMedicoTratante(cuentaId, { medicoId }));
      const medicoNombre = medicoId
        ? this.medicos().find(m => m.id === medicoId)?.nombre
        : undefined;

      this.accounts.update(items => items.map(item =>
        item.cuentaId === cuentaId
          ? { ...item, medicoId: medicoId ?? undefined, medicoNombre: medicoNombre ?? item.medicoNombre }
          : item
      ));
      this.selectedAccount.update(current =>
        current?.cuentaId === cuentaId
          ? { ...current, medicoId: medicoId ?? undefined, medicoNombre: medicoNombre ?? current.medicoNombre }
          : current
      );
      return true;
    } catch (err: any) {
      console.error('[CORTE-CUENTA] Error al guardar médico tratante:', err);
      this.errorMessage.set(err?.error?.message || err?.error?.Message || 'No se pudo guardar el médico tratante de la cuenta.');
      return false;
    } finally {
      this.isSavingMedicoTratante.set(false);
    }
  }

  public async imprimirCorteCuenta(): Promise<void> {
    const acc = this.selectedAccount();
    if (!acc?.cuentaId) return;

    this.isGeneratingCorte.set(true);
    try {
      // Esperar cualquier PUT iniciado por el selector antes de pedir el PDF.
      let guardado = await this.medicoSavePromise;
      const cuentaActual = this.selectedAccount();
      if (!cuentaActual?.cuentaId) return;

      // Defensa adicional: sincronizar si el usuario cambió el valor justo antes de imprimir.
      if ((cuentaActual.medicoId ?? null) !== this.medicoTratanteId()) {
        guardado = await this.persistirMedicoTratante(cuentaActual.cuentaId, this.medicoTratanteId());
      }

      if (!guardado) {
        this.errorMessage.set('No se generó el corte porque no se pudo guardar el médico tratante.');
        return;
      }

      const blob = await firstValueFrom(
        this.adminBillingService.descargarCorteCuentaPdf(cuentaActual.cuentaId, this.diagnostico())
      );
      openBlobInNewTab(blob);
    } catch (err) {
      console.error('[CORTE-CUENTA] Error al generar corte de cuenta PDF:', err);
      this.errorMessage.set('No se pudo generar el documento de Corte de Cuenta en PDF.');
    } finally {
      this.isGeneratingCorte.set(false);
    }
  }

  private construirPagosFinales(acc: any): DetallePagoDto[] {
    const finalPayments = [...this.pagos()];
    if (this.nuevoPagoMetodo() === 'Seguro Médico (Convenio)') {
      const cob = this.coberturaSeguro();
      if (cob > 0) {
        finalPayments.push({
          metodoPago: `Seguro Médico (${acc.seguroNombre || 'Convenio'})`,
          referenciaBancaria: `COV-${acc.pacienteCedula}`,
          montoAbonadoMoneda: cob,
          equivalenteAbonadoBase: cob
        });
      }
    }
    return finalPayments;
  }

  private abrirReciboSiExiste(res: any): void {
    const reciboId = res?.reciboId || res?.id;
    if (reciboId) {
      const downloadUrl = `${environment.apiUrl}/api/ReciboFactura/${reciboId}/Download`;
      window.open(downloadUrl, '_blank');
    }
  }

  // Registrar Pago o Abono en Caja manteniendo SIEMPRE la cuenta abierta y cama ocupada
  public registrarPagoCuentaAbierta() {
    const acc = this.selectedAccount();
    if (!acc) return;

    const finalPayments = this.construirPagosFinales(acc);
    if (finalPayments.length === 0) {
      this.errorMessage.set('Debe ingresar al menos un pago o abono para registrar en caja.');
      return;
    }

    const saldoPendiente = this.totalAPagarPaciente();
    this.isLoading.set(true);
    this.errorMessage.set(null);

    const currentUser = this.authService.currentUser();
    const request: CloseAccountRequest = {
      cuentaId: acc.cuentaId,
      usuarioCajero: currentUser?.username || 'admin',
      usuarioId: currentUser?.id || '',
      tasaCambio: this.tasaCambioDia(),
      destinoPaciente: this.destinoPaciente(),
      personalRelevo: this.personalRelevo(),
      pagos: finalPayments,
      mantenerCuentaAbierta: true,
      cerrarConSaldoPendiente: false,
      confirmarEgresoDefinitivo: false
    };

    this.facturacionService.closeAccount(request).subscribe({
      next: (res: any) => {
        if (saldoPendiente <= 0.005) {
          this.actionMessage.set(`¡Pago del 100% registrado en Caja! La cuenta de ${acc.pacienteNombre} y su cama permanecen ABIERTAS hasta que se confirme el Egreso Definitivo.`);
        } else {
          this.actionMessage.set(`¡Abono registrado con éxito en Caja! La cuenta de ${acc.pacienteNombre} permanece ABIERTA con un saldo pendiente de $ ${saldoPendiente.toFixed(2)} USD.`);
        }

        this.pagos.set([]);
        this.isLoading.set(false);
        this.abrirReciboSiExiste(res);

        setTimeout(() => {
          this.actionMessage.set(null);
          this.loadOpenAccounts();
        }, 3000);
      },
      error: (err) => {
        console.error('[CIERRE-CUENTA] Error al registrar pago/abono:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al registrar el pago en caja.');
        this.isLoading.set(false);
      }
    });
  }

  // Cierre Definitivo de Cuenta y Alta / Liberación de Cama (botón explícito independiente de abonos)
  public procesarCierre() {
    const acc = this.selectedAccount();
    if (!acc) return;

    const finalPayments = this.construirPagosFinales(acc);
    const saldoPendiente = this.totalAPagarPaciente();
    const forceCloseWithAR = this.cerrarConSaldoPendiente();

    if (saldoPendiente > 0.005 && !forceCloseWithAR) {
      this.errorMessage.set(`La cuenta aún tiene saldo pendiente ($ ${saldoPendiente.toFixed(2)} USD). Registre el pago completo o autorice el cierre definitivo con saldo en CxC.`);
      return;
    }

    this.isLoading.set(true);
    this.errorMessage.set(null);

    const currentUser = this.authService.currentUser();
    const request: CloseAccountRequest = {
      cuentaId: acc.cuentaId,
      usuarioCajero: currentUser?.username || 'admin',
      usuarioId: currentUser?.id || '',
      tasaCambio: this.tasaCambioDia(),
      destinoPaciente: this.destinoPaciente(),
      personalRelevo: this.personalRelevo(),
      pagos: finalPayments,
      mantenerCuentaAbierta: false,
      cerrarConSaldoPendiente: forceCloseWithAR,
      confirmarEgresoDefinitivo: true
    };

    this.facturacionService.closeAccount(request).subscribe({
      next: (res: any) => {
        const dest = this.type() === 'Emergencia' ? ` con destino a ${this.destinoPaciente().toUpperCase()}` : '';
        this.actionMessage.set(`¡Cuenta de ${acc.pacienteNombre} cerrada y facturada con éxito${dest}!`);

        this.pagos.set([]);
        this.cerrarConSaldoPendiente.set(false);
        this.isLoading.set(false);
        this.abrirReciboSiExiste(res);

        setTimeout(() => {
          this.actionMessage.set(null);
          this.deselectAccount();
        }, 3000);
      },
      error: (err) => {
        console.error('[CIERRE-CUENTA] Error al procesar cierre/egreso:', err);
        this.errorMessage.set(err.error?.Error || err.error?.error || 'Error al procesar la operación de cierre y egreso.');
        this.isLoading.set(false);
      }
    });
  }

  // --- Ingresar Paciente / Abrir Cuenta Clinica Flow ---
  public abrirModalIngreso() {
    this.searchIngresoTerm.set('');
    this.patientsEncontrados.set([]);
    this.selectedPatientForIngreso.set(null);
    this.convenioIngresoId.set(null);
    this.showNewPatientForm.set(false);
    this.selectedCamaId.set(null);
    this.loadCamasDisponibles();
    this.newPatientData = {
      cedula: '',
      nombre: '',
      apellidos: '',
      correo: '',
      celular: '',
      telefono: '',
      direccion: '',
      fechaNacimiento: new Date().toISOString().split('T')[0],
      sexo: 'ND',
      tipoCorreo: '@gmail.com',
      codigoCelular: '0414',
      codigoTelefono: '0274'
    };
    this.errorMessage.set(null);

    // Reset triage signals
    this.ingresoStep.set(1);
    this.omitirTriage.set(false);
    this.triageSelectedPatientId.set(null);
    this.triageMotivoConsulta.set('');
    this.triageTensionArterial.set('');
    this.triageFrecuenciaCardiaca.set(80);
    this.triageFrecuenciaRespiratoria.set(18);
    this.triageTemperatura.set(37.0);
    this.triageSaturacionO2.set(98);
    this.triageGlicemiaCapilar.set(null);
    this.triageClasificacion.set('Nivel III (Amarillo)');
    this.triageEstadoConciencia.set('Alerta');
    this.triageGlasgowOcular.set(4);
    this.triageGlasgowVerbal.set(5);
    this.triageGlasgowMotor.set(6);
    this.triageViaAerea.set('Permeable');
    this.triageVentilacion.set('Normal');
    this.triagePulso.set('Rítmico');
    this.triagePielMucosas.set('Normocoloreada');
    this.triageLlenadoCapilar.set('< 2 segundos');
    this.triagePupilas.set('Isocóricas');
    this.triageAlergiasNinguna.set(true);
    this.triageAlergiasEspecificar.set('');
    this.triageAccesosVenososTrae.set(false);
    this.triageAccesosVenososLugar.set('');
    this.triagePertenencias.set('Entregadas a familiar');
    this.triageAntecedenteHTA.set(false);
    this.triageAntecedenteDiabetes.set(false);
    this.triageAntecedenteCardiopatia.set(false);

    // Reset Responsable
    this.registrarResponsableIngreso.set(false);
    this.responsableIngresoData = {
      nombresApellidos: '',
      cedulaPasaporte: '',
      parentesco: 'Padre',
      codigoCelular: '0414',
      celular: '',
      telefonoSecundario: '',
      direccionHabitacion: '',
      esGaranteFinanciero: true,
      esContactoEmergencia: true
    };

    this.showIngresoModal.set(true);
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  public buscarPacienteIngreso() {
    const term = this.searchIngresoTerm().trim();
    if (term.length >= 3) {
      this.isSearchingPatient.set(true);
      this.errorMessage.set(null);
      this.patientService.searchPatients(term).subscribe({
        next: (res) => {
          this.patientsEncontrados.set(res || []);
          this.isSearchingPatient.set(false);
          if (res?.length === 1) {
            this.seleccionarPacienteIngreso(res[0]);
          } else if (res?.length === 0) {
            this.errorMessage.set("No se encontró ningún paciente con la cédula o nombre ingresado.");
          }
        },
        error: (err) => {
          this.isSearchingPatient.set(false);
          this.errorMessage.set(err.error?.message || "Error al buscar paciente.");
        }
      });
    }
  }

  public seleccionarPacienteIngreso(p: PatientRecord) {
    this.selectedPatientForIngreso.set(p);
    this.patientsEncontrados.set([]);
    this.errorMessage.set(null);
  }

  public deseleccionarPacienteIngreso() {
    this.selectedPatientForIngreso.set(null);
  }

  public procesarIngreso() {
    this.errorMessage.set(null);

    if (this.registrarResponsableIngreso()) {
      if (!this.responsableIngresoData.nombresApellidos.trim()) {
        this.errorMessage.set("El Nombre y Apellido del responsable/acompañante es obligatorio.");
        return;
      }
      if (!this.responsableIngresoData.celular.trim()) {
        this.errorMessage.set("El Teléfono celular del responsable/acompañante es obligatorio.");
        return;
      }
    }

    if (this.showNewPatientForm()) {
      // Registrar nuevo paciente primero
      if (!this.newPatientData.cedula?.trim() || !this.newPatientData.nombre?.trim()) {
        this.errorMessage.set("La Cédula y los Nombres son campos obligatorios.");
        return;
      }

      this.newPatientData.apellidos = (this.newPatientData.apellidos || '').trim();
      this.newPatientData.celular = (this.newPatientData.celular || '').trim();

      this.isLoading.set(true);
      this.patientService.createPatient(this.newPatientData).subscribe({
        next: (p: PatientRecord) => {
          if (this.type() === 'Emergencia' && !this.omitirTriage()) {
            this.isLoading.set(false);
            this.triageSelectedPatientId.set(p.id);
            this.ingresoStep.set(2);
            window.scrollTo({ top: 0, behavior: 'smooth' });
          } else {
            this.abrirCuentaParaPaciente(p.id);
          }
        },
        error: (err: any) => {
          this.isLoading.set(false);
          this.errorMessage.set(err.error?.message || err.error?.error || "Error al registrar nuevo paciente.");
        }
      });
    } else {
      // Usar paciente existente con auto-selección si hay resultados de búsqueda pendientes
      let patient = this.selectedPatientForIngreso();
      if (!patient && this.patientsEncontrados().length > 0) {
        patient = this.patientsEncontrados()[0];
        this.seleccionarPacienteIngreso(patient);
      }

      if (!patient) {
        this.errorMessage.set("Por favor busque y seleccione un paciente o complete el formulario de nuevo registro.");
        return;
      }

      if (this.type() === 'Emergencia' && !this.omitirTriage()) {
        this.triageSelectedPatientId.set(patient.id);
        this.ingresoStep.set(2);
        window.scrollTo({ top: 0, behavior: 'smooth' });
      } else {
        this.isLoading.set(true);
        this.abrirCuentaParaPaciente(patient.id);
      }
    }
  }

  public omitirTriageYAbrirCuenta(): void {
    const pacienteId = this.triageSelectedPatientId() || this.selectedPatientForIngreso()?.id;
    if (!pacienteId) {
      this.errorMessage.set("Error: No se ha seleccionado un paciente válido.");
      return;
    }
    this.isLoading.set(true);
    this.abrirCuentaParaPaciente(pacienteId);
  }

  public procesarIngresoSinTriage(): void {
    this.omitirTriage.set(true);
    this.procesarIngreso();
  }

  private buildResponsablePayload(): ResponsableIngreso | null {
    if (!this.registrarResponsableIngreso()) return null;
    const nombres = this.responsableIngresoData.nombresApellidos.trim();
    const celular = this.responsableIngresoData.celular.trim();
    if (!nombres || !celular) return null;

    return {
      nombresApellidos: nombres,
      cedulaPasaporte: this.responsableIngresoData.cedulaPasaporte.trim() || 'S/C',
      parentesco: this.responsableIngresoData.parentesco.trim() || 'Familiar',
      telefonoPrincipal: `${this.responsableIngresoData.codigoCelular}-${celular}`,
      telefonoSecundario: this.responsableIngresoData.telefonoSecundario.trim() || undefined,
      direccionHabitacion: this.responsableIngresoData.direccionHabitacion.trim() || undefined,
      esGaranteFinanciero: this.responsableIngresoData.esGaranteFinanciero,
      esContactoEmergencia: this.responsableIngresoData.esContactoEmergencia
    };
  }

  private abrirCuentaParaPaciente(pacienteId: string) {
    const respPayload = this.buildResponsablePayload();
    const tipoIngresoEfectivo = this.effectiveAdmissionType();
    this.facturacionService.abrirCuenta(pacienteId, tipoIngresoEfectivo, this.convenioIngresoId(), this.selectedCamaId(), null, respPayload).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.showIngresoModal.set(false);
        this.actionMessage.set(`Paciente ingresado exitosamente a la sección de ${tipoIngresoEfectivo}.`);
        setTimeout(() => this.actionMessage.set(null), 5000);
        this.loadOpenAccounts(); // Refrescar lista de activos
      },
      error: (err: any) => {
        this.isLoading.set(false);
        this.errorMessage.set(err.error?.Error || err.error?.message || "Error al abrir la cuenta clínica.");
      }
    });
  }

  public procesarIngresoEmergenciaCompleto() {
    const pacienteId = this.triageSelectedPatientId();
    if (!pacienteId) {
      this.errorMessage.set("Error: No se ha seleccionado un paciente válido.");
      return;
    }

    if (!this.triageMotivoConsulta().trim()) {
      this.errorMessage.set("El Motivo de Consulta es obligatorio para el triage de Emergencia.");
      return;
    }

    this.isLoading.set(true);

    const respPayload = this.buildResponsablePayload();
    // 1. Abrir la cuenta clínica
    this.facturacionService.abrirCuenta(pacienteId, 'Emergencia', this.convenioIngresoId(), this.selectedCamaId(), null, respPayload).subscribe({
      next: (res: any) => {
        const cuentaId = res.cuentaId || res.id;
        if (!cuentaId) {
          this.isLoading.set(false);
          this.errorMessage.set("Error: No se pudo obtener el ID de la cuenta creada.");
          return;
        }

        // 2. Preparar el payload del triage
        const antecedenteParts: string[] = [];
        if (this.triageAntecedenteHTA()) antecedenteParts.push('HTA');
        if (this.triageAntecedenteDiabetes()) antecedenteParts.push('Diabetes');
        if (this.triageAntecedenteCardiopatia()) antecedenteParts.push('Cardiopatía');
        const antecedentes = antecedenteParts.join(', ') || 'Ninguno';

        const rawMotivo = this.triageMotivoConsulta().trim();
        const clasificacion = this.triageClasificacion();
        const motivoConTriaje = `[CLASIFICACIÓN TRIAJE: ${clasificacion.toUpperCase()}] ${rawMotivo}`;

        const currentUser = this.authService.currentUser();

        const triagePayload = {
          cuentaServicioId: cuentaId,
          motivoConsulta: motivoConTriaje,
          tensionArterial: this.triageTensionArterial().trim() || 'N/A',
          frecuenciaCardiaca: Number(this.triageFrecuenciaCardiaca()) || 0,
          frecuenciaRespiratoria: Number(this.triageFrecuenciaRespiratoria()) || 0,
          temperatura: Number(this.triageTemperatura()) || 37.0,
          saturacionO2: Number(this.triageSaturacionO2()) || 98,
          glicemiaCapilar: this.triageGlicemiaCapilar() ? Number(this.triageGlicemiaCapilar()) : null,
          estadoConciencia: this.triageEstadoConciencia(),
          glasgowOcular: Number(this.triageGlasgowOcular()) || 4,
          glasgowVerbal: Number(this.triageGlasgowVerbal()) || 5,
          glasgowMotor: Number(this.triageGlasgowMotor()) || 6,
          glasgowTotal: Number(this.triageGlasgowTotal()) || 15,
          viaAerea: this.triageViaAerea(),
          ventilacion: this.triageVentilacion(),
          pulso: this.triagePulso(),
          pielMucosas: this.triagePielMucosas().trim() || 'Normocoloreada',
          llenadoCapilar: this.triageLlenadoCapilar(),
          pupilas: this.triagePupilas(),
          alergias: this.triageAlergiasNinguna() ? 'Ninguna' : (this.triageAlergiasEspecificar().trim() || 'Ninguna'),
          accesosVenosos: this.triageAccesosVenososTrae() ? `Sí (${this.triageAccesosVenososLugar().trim() || 'No especificado'})` : 'No',
          pertenencias: this.triagePertenencias(),
          antecedentesMedicos: antecedentes,
          usuarioRegistro: currentUser?.username || 'admin',
          registrarConstantesVitales: true,
          registrarValoracionFisica: true,
          registrarAntecedentes: true,
          registrarEstadoActual: true,
          descripcionRapida: rawMotivo,
          descripcionDetallada: `Ingreso inicial por: ${rawMotivo}. Clasificación: ${clasificacion}`
        };

        // 3. Registrar el Triage y Valoración Física
        this.http.post(`${environment.apiUrl}/api/Enfermeria/Triage`, triagePayload).subscribe({
          next: () => {
            this.isLoading.set(false);
            this.showIngresoModal.set(false);
            this.actionMessage.set(`Paciente ingresado y triage registrado exitosamente en Emergencia.`);
            setTimeout(() => this.actionMessage.set(null), 5000);
            this.loadOpenAccounts(); // Refrescar lista de activos
          },
          error: (err: any) => {
            this.isLoading.set(false);
            // Mostramos éxito del ingreso pero advertimos sobre el triage
            this.showIngresoModal.set(false);
            this.actionMessage.set(`Paciente ingresado, pero hubo un error al registrar el triage: ${err.error?.Error || err.message}`);
            setTimeout(() => this.actionMessage.set(null), 8000);
            this.loadOpenAccounts();
          }
        });
      },
      error: (err: any) => {
        this.isLoading.set(false);
        this.errorMessage.set(err.error?.Error || err.error?.message || "Error al abrir la cuenta clínica.");
      }
    });
  }

  // --- Wizard: Fast Charge (shared logic with Enfermeria) ---
  public onToggleSoloConStock(value: boolean): void {
    this.soloConStock.set(value);
    this.loadCatalogForSede(this.selectedAreaClinicaId(), value);
  }

  public loadCatalogForSede(sedeId?: string | null, soloStock: boolean = this.soloConStock()): void {
    let url = `${environment.apiUrl}/api/Catalog/unified?soloConStock=${soloStock}&incluirInactivos=false`;
    if (sedeId) {
      url += `&sedeId=${encodeURIComponent(sedeId)}`;
    }
    this.http.get<any[]>(url).subscribe({
      next: (res) => {
        this.servicesCatalog.set(res);
        this.reapplySearchFilter();
      },
      error: (err) => console.error('[CIERRE-CUENTA] Error al cargar catálogo unificado:', err)
    });
  }

  public reapplySearchFilter(): void {
    const term = this.fastChargeSearchTerm().trim().toLowerCase();
    if (term.length >= 1) {
      const filtered = this.servicesCatalog().filter(s =>
        s['activo'] !== false && (
          (s.descripcion || '').toLowerCase().includes(term) ||
          (s.codigo || '').toLowerCase().includes(term)
        )
      ).map(s => {
        if (!s.esInventariable) return s;
        const inCart = this.cartItems()
          .filter(ci => String(ci.servicioId) === String(s.id))
          .reduce((acc, ci) => acc + ci.cantidad, 0);
        const effectiveStock = Math.max(0, (s.stockActual ?? 0) - inCart);
        return {
          ...s,
          stockActual: effectiveStock
        };
      });

      if (this.soloConStock()) {
        this.filteredServices.set(filtered.filter(s => !s.esInventariable || (s.stockActual ?? 0) > 0));
      } else {
        this.filteredServices.set(filtered);
      }
    } else {
      this.filteredServices.set([]);
    }
  }

  public onFastChargeSearchChange(val: string): void {
    this.fastChargeSearchTerm.set(val);
    this.reapplySearchFilter();
  }

  public selectCatalogService(service: ServicioCatalogo): void {
    this.selectedService.set(service);
    this.fastChargeSearchTerm.set(service.descripcion);
    this.filteredServices.set([]);
    this.fastChargeQuantity.set(1);
    this.selectedMedicoId.set(null);

    const classification = CatalogItemClassifier.classifyCatalogItem(service);
    const esEstudioImagen = !esServicioInforme(service) && (esEstudioTecnico(service.tipoServicioId, service['servicioInformeId']) || classification === ITEM_CLASSIFICATIONS.RX);

    this.customPrecio.set(service.precioUsd ?? 0);
    this.customHonorario.set(esEstudioImagen ? 0 : (service.honorarioBase ?? 0));
    this.activeStepperMode.set(this.mapClassificationToMode(classification));

    // Auto-asegurar área clínica seleccionada para evitar bloqueos
    if (!this.selectedAreaClinicaId()) {
      this.autoSelectAreaClinicaForAccount(this.selectedAccount());
    }

    const sugIds = [...(service.sugerenciasIds || service.SugerenciasIds || [])];
    const suggestions = this.servicesCatalog().filter(item => sugIds.includes(String(item.id)));

    if (esEstudioImagen) {
      const informeSvc = buscarServicioInformeCatalogo(service as any, this.servicesCatalog() as any) as ServicioCatalogo | undefined;
      if (informeSvc && !suggestions.some(s => String(s.id) === String(informeSvc.id))) {
        suggestions.push(informeSvc);
      }
    }

    this.activeSuggestions.set(suggestions);
    // Regla contable: el Informe Médico viene DESMARCADO por defecto para que el operador elija explícitamente por cada estudio
    const initialSelection: Record<string, boolean> = {};
    suggestions.forEach(s => {
      initialSelection[String(s.id)] = esServicioInforme(s) ? false : true;
    });
    this.selectedSuggestions.set(initialSelection);
    this.currentStep.set(2);
  }

  public mapClassificationToMode(c: ItemClassification): StepperMode {
    switch (c) {
      case ITEM_CLASSIFICATIONS.CONSULTA: return 'consulta';
      case ITEM_CLASSIFICATIONS.SERVICIO:
      case ITEM_CLASSIFICATIONS.PROCEDIMIENTO: return 'servicio';
      case ITEM_CLASSIFICATIONS.LABORATORIO:
      case ITEM_CLASSIFICATIONS.RX: return 'lab-rx';
      case ITEM_CLASSIFICATIONS.MEDICAMENTO: return 'medicamento';
      default: return 'servicio';
    }
  }

  public toggleSuggestionSelection(id: string): void {
    this.selectedSuggestions.update(prev => ({ ...prev, [id]: !prev[id] }));
  }

  public resetCurrentItemSelection(): void {
    this.selectedService.set(null);
    this.fastChargeSearchTerm.set('');
    this.fastChargeQuantity.set(1);
    this.selectedMedicoId.set(null);
    this.customPrecio.set(null);
    this.customHonorario.set(null);
    this.activeSuggestions.set([]);
    this.selectedSuggestions.set({});
    this.currentStep.set(1);
    this.activeStepperMode.set('catalog');
  }

  public onMedicoSelected(medicoId: string | null): void {
    const sanitized = (!medicoId || medicoId === 'null' || medicoId.trim() === '') ? null : medicoId;
    this.selectedMedicoId.set(sanitized);
    if (!sanitized) {
      // Sin médico: mantener el honorario base configurado del servicio o 0
      const service = this.selectedService();
      this.customHonorario.set(service?.honorarioBase ?? 0);
      return;
    }
    const doctor = this.medicos().find(m => m.id === sanitized);
    if (doctor) {
      const service = this.selectedService();
      const doctorHonorary = doctor.honorarioBase ?? (service?.honorarioBase ?? 0);
      this.customHonorario.set(doctorHonorary);
    }
  }

  public onAreaSelected(areaId: string | null): void {
    this.selectedAreaClinicaId.set(areaId);
    if (this.itemClassification() === 'RX' && this.getAreaClinicaNombre(areaId) === 'EMERGENCIA') {
      this.selectedMedicoId.set(null);
      this.customHonorario.set(null);
    }
    this.loadCatalogForSede(areaId, this.soloConStock());
  }

  public getMedicoNombre(medicoId: string | null): string {
    if (!medicoId) return '';
    const m = this.medicos().find(x => x.id === medicoId);
    return m ? m.nombre.toUpperCase() : 'DESCONOCIDO';
  }

  public getAreaClinicaNombre(areaId: string | null): string {
    if (!areaId) return '';
    const a = this.areasClinicas().find(x => x.id === areaId);
    return a ? a.nombre.toUpperCase() : 'DESCONOCIDA';
  }

  public obtenerNombreMedico(id: string | null): string {
    if (!id) {
      const acc = this.selectedAccount();
      if (acc?.medicoNombre) return acc.medicoNombre.toUpperCase();
      return 'NO ASIGNADO';
    }
    const medico = this.medicos().find(m => m.id === id);
    return medico ? medico.nombre.toUpperCase() : (this.selectedAccount()?.medicoNombre?.toUpperCase() || 'NO ASIGNADO');
  }

  public addCurrentItemToCart(): void {
    const active = this.selectedAccount();
    const service = this.selectedService();
    if (!active || !service) return;

    // Asegurar área clínica
    if (!this.selectedAreaClinicaId() && this.areasClinicas().length > 0) {
      this.autoSelectAreaClinicaForAccount(active);
    }

    const getUuid = () => {
      if (typeof crypto !== 'undefined') {
        if (crypto.randomUUID) return crypto.randomUUID();
        const array = new Uint32Array(1);
        crypto.getRandomValues(array);
        return 'id_' + array[0].toString(36) + Date.now().toString(36);
      }
      return 'id_' + Date.now().toString(36);
    };

    const classification = this.itemClassification();
    const isFixedQty = classification === ITEM_CLASSIFICATIONS.CONSULTA ||
      classification === ITEM_CLASSIFICATIONS.SERVICIO ||
      classification === ITEM_CLASSIFICATIONS.PROCEDIMIENTO ||
      classification === ITEM_CLASSIFICATIONS.LABORATORIO ||
      classification === ITEM_CLASSIFICATIONS.RX;
    let effectiveQty = isFixedQty ? 1 : Number(this.fastChargeQuantity());

    const unitStr = (service.unidadMedida || '').trim().toUpperCase();
    const isUnitItem = !service.permiteFraccionamiento || unitStr === 'UNIDAD' || unitStr === 'UND' || unitStr === 'UD' || unitStr === 'U' || unitStr === 'PZA' || unitStr === 'PIEZA' || unitStr === 'PIEZAS' || unitStr === 'CAJA' || unitStr === 'CAJAS' || unitStr === 'FRASCO' || unitStr === 'AMPOLLA' || unitStr === 'BLISTER';
    if (isUnitItem && !Number.isInteger(effectiveQty)) {
      effectiveQty = Math.max(1, Math.round(effectiveQty));
    }

    const requiresMedico = classification === ITEM_CLASSIFICATIONS.CONSULTA;

    if (requiresMedico && !this.selectedMedicoId()) {
      alert('Por favor, seleccione el médico tratante para la consulta.');
      return;
    }

    const esEstudioImagen = !esServicioInforme(service) && (esEstudioTecnico(service.tipoServicioId, service['servicioInformeId']) || classification === ITEM_CLASSIFICATIONS.RX);
    const activeSugs = this.activeSuggestions();
    const selSugs = this.selectedSuggestions();
    const informeMarcado = esEstudioImagen && activeSugs.some(sug => selSugs[String(sug.id)] && esServicioInforme(sug));

    const basePrice = this.customPrecio() !== null ? Number(this.customPrecio()) : (service.precioUsd ?? 0);
    const honoraryPrice = esEstudioImagen ? 0 : (this.customHonorario() !== null ? Number(this.customHonorario()) : (service.honorarioBase ?? 0));

    let tipoServicioRaw: string | undefined;
    if (esServicioInforme(service)) {
      tipoServicioRaw = 'INFORME';
    } else if (service.tipoServicioId === TipoServicioEnum.Tomo || (service.tipo || '').toUpperCase() === 'TOMO') {
      tipoServicioRaw = 'TOMO';
    } else if (service.tipoServicioId === TipoServicioEnum.RX || (service.tipo || '').toUpperCase() === 'RX') {
      tipoServicioRaw = 'RX';
    }

    const mainItem: CartItem = {
      id: getUuid(),
      servicioId: String(service.id),
      descripcion: service.descripcion,
      classification,
      precioBase: basePrice,
      honorario: honoraryPrice,
      cantidad: effectiveQty,
      medicoId: esEstudioImagen ? null : this.selectedMedicoId(),
      medicoNombre: esEstudioImagen ? null : this.getMedicoNombre(this.selectedMedicoId()),
      areaClinicaId: this.selectedAreaClinicaId(),
      areaClinicaNombre: this.getAreaClinicaNombre(this.selectedAreaClinicaId()),
      unidadMedida: service.unidadMedida || 'UD',
      requiereInforme: esEstudioImagen ? informeMarcado : undefined,
      tipoServicioRaw
    };

    const newItems: CartItem[] = [mainItem];

    // Sugerencias dinámicas seleccionadas
    for (const sug of activeSugs) {
      if (selSugs[String(sug.id)]) {
        const sugClass = CatalogItemClassifier.classifyCatalogItem(sug);
        const sugEsInforme = esServicioInforme(sug);
        newItems.push({
          id: getUuid(),
          servicioId: String(sug.id),
          descripcion: sugEsInforme ? `${sug.descripcion} - ${mainItem.descripcion}` : sug.descripcion,
          classification: sugClass,
          precioBase: sug.precioUsd ?? 0,
          honorario: sug.honorarioBase ?? 0,
          cantidad: 1,
          medicoId: null,
          medicoNombre: null,
          areaClinicaId: this.selectedAreaClinicaId(),
          areaClinicaNombre: this.getAreaClinicaNombre(this.selectedAreaClinicaId()),
          unidadMedida: sug.unidadMedida || 'UD',
          parentCartItemId: sugEsInforme && esEstudioImagen ? mainItem.id : undefined,
          requiereInforme: sugEsInforme ? true : undefined,
          tipoServicioRaw: sugEsInforme ? 'INFORME' : undefined
        });
      }
    }

    this.cartItems.update(prev => [...prev, ...newItems]);
    this.resetCurrentItemSelection();
    this.reapplySearchFilter();
  }

  public removeCartItem(itemId: string): void {
    const removed = this.cartItems().find(i => i.id === itemId);
    const parentId = removed?.parentCartItemId;
    this.cartItems.update(prev =>
      prev
        .filter(i => i.id !== itemId && i.parentCartItemId !== itemId)
        .map(i => (parentId && i.id === parentId ? { ...i, requiereInforme: false } : i))
    );
    this.reapplySearchFilter();
  }

  public editCartItem(itemId: string): void {
    const item = this.cartItems().find(i => i.id === itemId);
    if (!item) return;
    this.removeCartItem(itemId);
    const catalogItem = this.servicesCatalog().find(s => String(s.id) === item.servicioId);
    if (catalogItem) {
      this.selectedService.set(catalogItem);
      this.fastChargeSearchTerm.set(catalogItem.descripcion);
      this.fastChargeQuantity.set(item.cantidad);
      this.selectedMedicoId.set(item.medicoId);
      this.customPrecio.set(item.precioBase);
      this.customHonorario.set(item.honorario);
      this.selectedAreaClinicaId.set(item.areaClinicaId);
      const classification = CatalogItemClassifier.classifyCatalogItem(catalogItem);
      this.activeStepperMode.set(this.mapClassificationToMode(classification));
      this.currentStep.set(2);
    }
  }

  public submitAllCartItems(): void {
    const active = this.selectedAccount();
    const items = this.cartItems();
    if (!active || items.length === 0) return;

    this.isSavingFastCharge.set(true);
    this.errorMessage.set(null);

    const payload = {
      cuentaId: active.cuentaId,
      pacienteId: active.pacienteId,
      tipoIngreso: active.tipoIngreso,
      convenioId: active.convenioId,
      origenCarga: active.subAreaClinica || this.type(),
      items: items.map(item => ({
        clientItemId: item.id,
        parentClientItemId: item.parentCartItemId || null,
        servicioId: item.servicioId,
        descripcion: item.descripcion,
        precio: item.precioBase + item.honorario,
        honorario: item.honorario,
        cantidad: item.cantidad,
        tipoServicio: item.tipoServicioRaw || (item.classification === ITEM_CLASSIFICATIONS.CONSULTA ? 'Medico' : item.classification),
        medicoId: item.medicoId || null,
        horaCita: item.medicoId ? new Date().toISOString() : null,
        areaClinicaId: item.areaClinicaId || null,
        usuarioCarga: this.authService.currentUser()?.username || 'admin',
        requiereInforme: item.requiereInforme === true
      }))
    };

    this.http.post(`${environment.apiUrl}/api/Billing/CargarServiciosMasivo`, payload)
      .subscribe({
        next: () => {
          this.actionMessage.set(`${items.length} servicio(s) cargado(s) exitosamente a la cuenta.`);
          this.cartItems.set([]);
          this.resetCurrentItemSelection();
          this.isSavingFastCharge.set(false);
          this.loadOpenAccounts();
          this.loadCatalogForSede(this.selectedAreaClinicaId(), this.soloConStock());
          setTimeout(() => this.actionMessage.set(null), 4000);
        },
        error: (err: any) => {
          this.errorMessage.set('Error al cargar servicios: ' + (err.error?.Error || err.error?.message || err.message));
          this.isSavingFastCharge.set(false);
        }
      });
  }
}
