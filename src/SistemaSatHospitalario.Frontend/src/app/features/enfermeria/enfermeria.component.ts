import { Component, inject, OnInit, signal, computed, effect, HostListener, ElementRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { ActivatedRoute } from '@angular/router';
import { DynamicStepperComponent } from './components/dynamic-stepper/dynamic-stepper.component';
import { NursingCartComponent } from './components/nursing-cart/nursing-cart.component';
import { StepCatalogSearchComponent } from './components/step-panels/step-catalog-search.component';
import { StepDoctorSelectComponent } from './components/step-panels/step-doctor-select.component';
import { StepLabRxPriceComponent } from './components/step-panels/step-lab-rx-price.component';
import { StepQuantityComponent } from './components/step-panels/step-quantity.component';
import { StepConfirmComponent } from './components/step-panels/step-confirm.component';
import { TrasladosDestinoComponent } from './components/traslados-destino/traslados-destino.component';
import { PedidosInterSedeComponent } from '../admin/inventory/pedidos-inter-sede.component';
import { StockLocalAreaComponent } from './components/stock-local-area/stock-local-area.component';
import { ActionToastComponent } from '../../shared/components/action-toast/action-toast.component';
import { ModalAltaMedicaComponent } from './components/modal-alta-medica/modal-alta-medica.component';
import { AuthService } from '../../core/services/auth.service';
import { environment } from '../../../environments/environment';
import { MedicoService, Medico } from '../../core/services/medico.service';
import { MultiSedeService, SedeDto, AreaClinica } from '../../core/services/multi-sede.service';
import { PatientService, PatientRecord } from '../../core/services/patient.service';
import { FacturacionService, ResponsableIngreso } from '../../core/services/facturacion.service';
import { generateSecureUuid } from '../../core/utils/secure-id';
import { TIPO_INGRESO, TipoIngresoType, matchTipoIngreso, normalizeTipoIngreso } from '../../core/constants/tipo-ingreso.constants';
import { TipoServicioEnum } from '../../core/models/tipo-servicio.enum';
import { buscarServicioInformeCatalogo, esEstudioTecnico, esServicioInforme } from '../../core/utils/servicio-informe.resolver';
import {
  LucideAngularModule,
  Search, RefreshCcw, Check, CheckCircle, X, ChevronRight, ChevronDown,
  AlertCircle, AlertTriangle, Info, Calendar, User, Plus, Stethoscope,
  LogOut, Activity, FileText, Heart, Clipboard, Thermometer, Droplet,
  Shuffle, Edit, UserPlus, Building2, UserCheck, Phone
} from 'lucide-angular';

export interface CuentaAdministrativa {
  cuentaId: string;
  pacienteId: string;
  pacienteNombre: string;
  pacienteCedula: string;
  tipoIngreso: string;
  convenioId: number | null;
  seguroNombre?: string;
  fechaCarga?: string | Date;
  fechaIngreso?: string | Date;
  fechaApertura?: string | Date;
  total?: number;
  totalPagado?: number;
  areaClinicaId?: string;
  areaClinicaNombre?: string;
  sedeId?: string | null;
  sedeNombre?: string | null;
  subAreaClinica?: string;
  medicoTratanteNombre?: string;
  medicoTratante?: string;
  medicoNombre?: string;
  detalles?: any[];
  [key: string]: any;
}

export interface ServicioCatalogo {
  id: string | number;
  codigo: string;
  descripcion: string;
  precioUsd?: number;
  honorarioBase?: number;
  categoryId?: number;
  tipo?: string;
  editorType?: string;
  unidadMedida?: string;
  isConsultation?: boolean;
  honorariumCategory?: string;
  permiteFraccionamiento?: boolean;
  requiereMedico?: boolean;
  esInventariable?: boolean;
  activo?: boolean;
  stockActual?: number;
  stockDisponible?: number;
  enCarrito?: number;
  tipoServicioId?: number;
  sugerenciasIds?: string[];
  SugerenciasIds?: string[];
  [key: string]: any;
}

export type StepperMode = 'catalog' | 'consulta' | 'servicio' | 'lab-rx' | 'medicamento' | 'procedimiento';

export interface CartItem {
  id: string;
  servicioId: string;
  descripcion: string;
  classification: ItemClassification;
  precioBase: number;
  honorario: number;
  cantidad: number;
  medicoId: string | null;
  medicoNombre: string | null;
  areaClinicaId: string | null;
  areaClinicaNombre: string | null;
  sedeId?: string | null;
  sedeNombre?: string | null;
  unidadMedida: string;
  parentCartItemId?: string;
  requiereInforme?: boolean;
  tipoServicioRaw?: string;
}

export interface Convenio {
  id: number;
  nombre: string;
  [key: string]: any;
}

export interface TriageRecord {
  triageId?: string;
  valoracionId?: string;
  clasificacion?: string;
  motivoConsulta?: string;
  tensionArterial?: string;
  frecuenciaCardiaca?: number;
  frecuenciaRespiratoria?: number;
  temperatura?: number;
  saturacionO2?: number;
  glicemiaCapilar?: number | null;
  estadoConciencia?: string;
  glasgowOcular?: number;
  glasgowVerbal?: number;
  glasgowMotor?: number;
  glasgowTotal?: number;
  viaAerea?: string;
  ventilacion?: string;
  pulso?: string;
  pielMucosas?: string;
  llenadoCapilar?: string;
  pupilas?: string;
  alergias?: string;
  accesosVenosos?: string;
  pertenencias?: string;
  antecedentesMedicos?: string;
  registrarConstantesVitales?: boolean;
  registrarValoracionFisica?: boolean;
  registrarAntecedentes?: boolean;
  registrarEstadoActual?: boolean;
  descripcionRapida?: string;
  descripcionDetallada?: string;
  fechaRegistro?: string;
  usuarioRegistro?: string;
  diagnosticoPresuntivo?: string;
  [key: string]: any;
}

export const ITEM_CLASSIFICATIONS = {
  CONSULTA: 'Consulta',
  SERVICIO: 'Servicio',
  LABORATORIO: 'Laboratorio',
  RX: 'RX',
  MEDICAMENTO: 'Medicamento',
  PROCEDIMIENTO: 'Procedimiento',
} as const;

export type ItemClassification = (typeof ITEM_CLASSIFICATIONS)[keyof typeof ITEM_CLASSIFICATIONS];

export function classifyService(service: ServicioCatalogo | null | undefined): ItemClassification {
  if (!service) return ITEM_CLASSIFICATIONS.SERVICIO;

  if (service.requiereMedico) return ITEM_CLASSIFICATIONS.CONSULTA;
  if (service.permiteFraccionamiento || service.esInventariable) return ITEM_CLASSIFICATIONS.MEDICAMENTO;

  const tipo = (service.tipo || service.editorType || '').toUpperCase();
  if (tipo.includes('MEDICAM') || tipo.includes('INSUMO') || tipo.includes('FARMACIA') || tipo.includes('MATERIAL')) {
    return ITEM_CLASSIFICATIONS.MEDICAMENTO;
  }
  if (tipo.includes('CONSULT') || tipo.includes('MEDICO') || tipo.includes('CITA')) {
    return ITEM_CLASSIFICATIONS.CONSULTA;
  }
  if (tipo.includes('LAB')) {
    return ITEM_CLASSIFICATIONS.LABORATORIO;
  }
  if (tipo.includes('RX') || tipo.includes('TOMO') || tipo.includes('IMAGEN')) {
    return ITEM_CLASSIFICATIONS.RX;
  }
  if (tipo.includes('PROCED')) {
    return ITEM_CLASSIFICATIONS.PROCEDIMIENTO;
  }

  const tipoId = service.tipoServicioId;
  if (tipoId === 5 || tipoId === 500) return ITEM_CLASSIFICATIONS.MEDICAMENTO;
  if (tipoId === 3 || tipoId === 300 || tipoId === 4 || tipoId === 400) return ITEM_CLASSIFICATIONS.RX;
  if (tipoId === 2 || tipoId === 200) return ITEM_CLASSIFICATIONS.LABORATORIO;
  if (tipoId === 1 || tipoId === 100) return ITEM_CLASSIFICATIONS.CONSULTA;

  return ITEM_CLASSIFICATIONS.SERVICIO;
}

export const DEFAULT_TRIAGE = {
  CLASIFICACION: 'Nivel III (Amarillo)',
  ESTADO_CONCIENCIA: 'Alerta',
  VIA_AEREA: 'Permeable',
  VENTILACION: 'Normal',
  PULSO: 'Rítmico',
  PIEL_MUCOSAS: 'Normocoloreada',
  LLENADO_CAPILAR: '< 2 segundos',
  PUPILAS: 'Isocóricas',
  PERTENENCIAS: 'Entregadas a familiar',
  TIPO_CORREO: '@gmail.com',
  CODIGO_CELULAR: '0414',
  CODIGO_TELEFONO: '0274'
} as const;

@Component({
  selector: 'app-enfermeria',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    LucideAngularModule,
    DynamicStepperComponent,
    NursingCartComponent,
    StepCatalogSearchComponent,
    StepDoctorSelectComponent,
    StepLabRxPriceComponent,
    StepQuantityComponent,
    StepConfirmComponent,
    TrasladosDestinoComponent,
    PedidosInterSedeComponent,
    StockLocalAreaComponent,
    ActionToastComponent,
    ModalAltaMedicaComponent
  ],
  templateUrl: './enfermeria.component.html',
  styleUrls: ['./enfermeria.component.css']
})
export class EnfermeriaComponent implements OnInit {
  public readonly TIPO_INGRESO = TIPO_INGRESO;
  private readonly http = inject(HttpClient);
  private readonly authService = inject(AuthService);
  public readonly canViewMonetaryValues = this.authService.canViewMonetaryValues;
  private readonly medicoService = inject(MedicoService);
  public readonly multiSedeService = inject(MultiSedeService);
  private readonly patientService = inject(PatientService);
  private readonly facturacionService = inject(FacturacionService);
  private readonly elementRef = inject(ElementRef);
  private readonly route = inject(ActivatedRoute);

  readonly icons = {
    Search, RefreshCcw, Check, CheckCircle, X, ChevronRight, ChevronDown,
    AlertCircle, AlertTriangle, Info, Calendar, User, Plus, Stethoscope,
    LogOut, Activity, FileText, Heart, Clipboard, Thermometer, Droplet,
    Shuffle, Edit, UserPlus, Building2
  };

  // Flow State
  public moduleTab = signal<'triage' | 'pedidos' | 'stock'>('triage');
  public showIngresoModal = signal<boolean>(false);
  public showAltaDropdown = signal<boolean>(false);
  public ingresoStep = signal<number>(1);
  public omitirTriage = signal<boolean>(false);
  public showNewPatientForm = signal<boolean>(false);
  public searchIngresoTerm = signal<string>('');
  public isSearchingPatient = signal<boolean>(false);
  public patientsEncontrados = signal<PatientRecord[]>([]);
  public selectedPatientForIngreso = signal<PatientRecord | null>(null);
  public convenioIngresoId = signal<number | null>(null);
  public selectedCamaId = signal<string | null>(null);
  public medicoTratanteIngresoId = signal<string | null>(null);

  public esMedicoTratanteRequerido = computed(() => {
    const tipo = this.type();
    return tipo === TIPO_INGRESO.HOSPITALIZACION || tipo === TIPO_INGRESO.UCI;
  });
  public camasDisponibles = signal<any[]>([]);
  public errorMessage = signal<string | null>(null);
  public codigosCelular = ['0416', '0426', '0414', '0424', '0412', '0422'];
  public codigosTelefonoCombinados = ['0274', '0273', '0251', '0212', '0281', '0241', '0416', '0426', '0414', '0424', '0412', '0422'];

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
    cedula: '', nombre: '', apellidos: '', correo: '', celular: '', telefono: '', direccion: '',
    fechaNacimiento: new Date().toISOString().split('T')[0], sexo: 'ND',
    tipoCorreo: DEFAULT_TRIAGE.TIPO_CORREO, codigoCelular: DEFAULT_TRIAGE.CODIGO_CELULAR, codigoTelefono: DEFAULT_TRIAGE.CODIGO_TELEFONO
  };

  // Triage Signals
  public triageSelectedPatientId = signal<string | null>(null);
  public triageMotivoConsulta = signal<string>('');
  public triageTensionArterial = signal<string>('');
  public triageFrecuenciaCardiaca = signal<number>(80);
  public triageFrecuenciaRespiratoria = signal<number>(18);
  public triageTemperatura = signal<number>(37.0);
  public triageSaturacionO2 = signal<number>(98);
  public triageGlicemiaCapilar = signal<number | null>(null);
  public nivelesTriage = signal<any[]>([]);
  public triageClasificacion = signal<string>('Nivel III (Amarillo)');
  public triageEstadoConciencia = signal<string>(DEFAULT_TRIAGE.ESTADO_CONCIENCIA);
  public triageGlasgowOcular = signal<number>(4);
  public triageGlasgowVerbal = signal<number>(5);
  public triageGlasgowMotor = signal<number>(6);
  public triageGlasgowTotal = computed(() => this.triageGlasgowOcular() + this.triageGlasgowVerbal() + this.triageGlasgowMotor());
  public triageViaAerea = signal<string>(DEFAULT_TRIAGE.VIA_AEREA);
  public triageVentilacion = signal<string>(DEFAULT_TRIAGE.VENTILACION);
  public triagePulso = signal<string>(DEFAULT_TRIAGE.PULSO);
  public triagePielMucosas = signal<string>(DEFAULT_TRIAGE.PIEL_MUCOSAS);
  public triageLlenadoCapilar = signal<string>(DEFAULT_TRIAGE.LLENADO_CAPILAR);
  public triagePupilas = signal<string>(DEFAULT_TRIAGE.PUPILAS);
  public triageAlergiasNinguna = signal<boolean>(true);
  public triageAlergiasEspecificar = signal<string>('');
  public triageAccesosVenososTrae = signal<boolean>(false);
  public triageAccesosVenososLugar = signal<string>('');
  public triagePertenencias = signal<string>(DEFAULT_TRIAGE.PERTENENCIAS);
  public triageAntecedenteHTA = signal<boolean>(false);
  public triageAntecedenteDiabetes = signal<boolean>(false);
  public triageAntecedenteCardiopatia = signal<boolean>(false);

  public selectedFiltroSedeId = signal<string>('TODAS');

  public sedes = signal<SedeDto[]>([]);
  public selectedSedeId = signal<string | null>(null);

  public sedesClinicasActivas = computed(() =>
    this.sedes().filter(s => {
      if (s.activo === false || s.esPrincipal) return false;
      const cod = (s.codigo || '').toUpperCase();
      return Boolean(s.esAreaAtencion || s.tipoIngresoId != null || (cod !== 'CIRUGIA' && cod !== 'SEDE-CIRUGIA'));
    })
  );

  public type = computed<TipoIngresoType>(() => {
    const raw = this.nursingAreaFilter() as string;
    if (raw && raw !== 'TODAS') {
      return this.nursingAreaFilter();
    }
    const filtroId = this.selectedFiltroSedeId();
    const targetSede =
      (filtroId !== 'TODAS' ? this.sedesClinicasActivas().find(s => s.id === filtroId) : null) ||
      (this.selectedSedeId() ? this.sedesClinicasActivas().find(s => s.id === this.selectedSedeId()) : null);
    return targetSede ? this.resolverTipoIngresoDesdeSede(targetSede) : TIPO_INGRESO.HOSPITALIZACION;
  });

  public sedesOperativas = computed(() => {
    const allClinicas = this.sedesClinicasActivas();
    const filtroSede = this.selectedFiltroSedeId();
    if (filtroSede && filtroSede !== 'TODAS') {
      const exact = allClinicas.filter(s => s.id === filtroSede);
      if (exact.length > 0) return exact;
    }

    const currentTabRaw = this.nursingAreaFilter() as string;
    if (!currentTabRaw || currentTabRaw === 'TODAS') {
      return allClinicas.length > 0 ? allClinicas : this.sedes();
    }

    const currentTab = normalizeTipoIngreso(currentTabRaw);
    const sedeFiltrada = allClinicas.filter(s => {
      const tipoNorm = normalizeTipoIngreso(s.tipoIngresoNombre || s.tipoIngresoCodigo || '');
      const nameNorm = normalizeTipoIngreso(s.nombre || '');
      const codeNorm = normalizeTipoIngreso(s.codigo || '');
      return (tipoNorm && tipoNorm === currentTab) ||
        nameNorm.includes(currentTab) ||
        currentTab.includes(nameNorm) ||
        codeNorm === currentTab;
    });

    return sedeFiltrada.length > 0 ? sedeFiltrada : (allClinicas.length > 0 ? allClinicas : this.sedes());
  });

  private resolverTipoIngresoDesdeSede(sede: SedeDto | null | undefined): TipoIngresoType {
    const code = (sede?.tipoIngresoCodigo || sede?.tipoIngresoNombre || '').toUpperCase();
    if (code.includes('EMERG')) return TIPO_INGRESO.EMERGENCIA;
    if (code.includes('UCI')) return TIPO_INGRESO.UCI;
    if (code.includes('HOSP')) return TIPO_INGRESO.HOSPITALIZACION;
    const nombreNorm = normalizeTipoIngreso(sede?.nombre || '');
    if (nombreNorm.includes('EMERG')) return TIPO_INGRESO.EMERGENCIA;
    if (nombreNorm.includes('UCI')) return TIPO_INGRESO.UCI;
    return TIPO_INGRESO.HOSPITALIZACION;
  }

  public onFiltroSedeComboboxChange(sedeIdOrTodas: string): void {
    const value = sedeIdOrTodas || 'TODAS';
    this.selectedFiltroSedeId.set(value);
    this.currentPage.set(1);

    if (value === 'TODAS') {
      this.nursingAreaFilter.set('TODAS' as unknown as TipoIngresoType);
    } else {
      const sede = this.sedesClinicasActivas().find(s => s.id === value);
      this.nursingAreaFilter.set(this.resolverTipoIngresoDesdeSede(sede));
      this.selectedSedeId.set(value);
      this.loadCatalogForSede(value);
    }
    this.refreshAccounts();
  }

  public currentAreaSedeId = computed<string>(() => {
    const activeId = this.selectedSedeId();
    if (activeId) return activeId;

    const list = this.sedesOperativas();
    return list[0]?.id || '';
  });

  // State Lists
  public activeAccounts = signal<CuentaAdministrativa[]>([]);
  public convenios = signal<Convenio[]>([]);
  public servicesCatalog = signal<ServicioCatalogo[]>([]);
  public medicos = signal<Medico[]>([]);
  public areasClinicas = signal<AreaClinica[]>([]);

  // Selected Patient
  public selectedAccount = signal<CuentaAdministrativa | null>(null);
  public isAccountSolvent = computed<boolean>(() => {
    const active = this.selectedAccount();
    if (!active) return true;
    const total = active.total || 0;
    const pagado = active['totalPagado'] || 0;
    const saldo = active['saldoPendiente'] !== undefined ? active['saldoPendiente'] : Math.max(0, total - pagado);
    return saldo <= 0;
  });
  public nursingHistory = signal<TriageRecord[]>([]);

  // Tab / Filter UI
  public activeTab = signal<'fast-charge' | 'triage' | 'transfer' | 'history'>('fast-charge');
  public searchTerm = signal<string>('');
  public isLoading = signal<boolean>(false);
  public actionMessage = signal<string | null>(null);

  // Vital Signs
  public registrarConstantesVitales = true;
  public registrarValoracionFisica = true;
  public registrarAntecedentes = true;
  public registrarEstadoActual = true;
  public descripcionRapida = '';
  public descripcionDetallada = '';
  public motivoConsulta = '';
  public tensionArterial = '';
  public frecuenciaCardiaca = 0;
  public frecuenciaRespiratoria = 0;
  public temperatura = 37;
  public saturacionO2 = 98;
  public glicemiaCapilar: number | null = null;

  public estadoConciencia = 'Alerta';
  public glasgowOcular = 4;
  public glasgowVerbal = 5;
  public glasgowMotor = 6;
  public glasgowTotal = 15;
  public viaAerea = 'Permeable';
  public ventilacion = 'Normal';
  public pulso = 'Rítmico';
  public pielMucosas = 'Normocoloreada';
  public llenadoCapilar = '< 2 segundos';
  public pupilas = 'Isocóricas';
  public alergias = '';
  public accesosVenosos = '';
  public pertenencias = '';
  public antecedentesMedicos = '';

  public showTriageForm = false;
  public isEditingTriage = false;
  public editingTriageId: string | null = null;
  public editingValoracionId: string | null = null;

  // Fast Charge Stepper Signals
  public fastChargeSearchTerm = signal<string>('');
  public filteredServices = signal<ServicioCatalogo[]>([]);
  public selectedService = signal<ServicioCatalogo | null>(null);
  public selectedMedicoId = signal<string | null>(null);

  // ** Signal reactivo para cantidad en Carga Rápida **
  public fastChargeQuantity = signal<number>(1);
  public isSavingFastCharge = signal<boolean>(false);

  public currentStep = signal<number>(1);
  public activeStepperMode = signal<StepperMode>('catalog');
  public cartItems = signal<CartItem[]>([]);
  public activeSuggestions = signal<ServicioCatalogo[]>([]);
  public selectedSuggestions = signal<Record<string, boolean>>({});

  public cartTotalUSD = computed(() =>
    this.cartItems().reduce((acc, item) => acc + (item.precioBase + item.honorario) * item.cantidad, 0)
  );

  public cartItemCount = computed(() => this.cartItems().length);
  public nursingAreaFilter = signal<TipoIngresoType>(TIPO_INGRESO.EMERGENCIA);
  public customPrecio = signal<number | null>(null);
  public customHonorario = signal<number | null>(null);

  // ** Control reactivo de existencias por sede y filtro de disponibilidad **
  public soloConStock = signal<boolean>(true);

  public selectedServiceStockDisponible = computed<number>(() => {
    const service = this.selectedService();
    if (!service) return 0;
    if (!service.esInventariable) return 999999;
    const baseStock = service.stockActual ?? 0;
    const inCart = this.cartItems()
      .filter(item => item.servicioId === String(service.id))
      .reduce((sum, item) => sum + item.cantidad, 0);
    return Math.max(0, baseStock - inCart);
  });

  public isQuantityExceedingStock = computed<boolean>(() => {
    const service = this.selectedService();
    if (!service?.esInventariable) return false;
    const stock = this.selectedServiceStockDisponible();
    return this.fastChargeQuantity() > stock;
  });

  public itemClassification = computed<ItemClassification>(() => classifyService(this.selectedService()));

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

  // ** Computado reactivo que multiplica el precio base por fastChargeQuantity() **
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

    const qty = this.fastChargeQuantity() || 1;
    return basePrice * qty;
  });

  public incrementQuantity(): void {
    this.fastChargeQuantity.update(v => (Number(v) || 1) + 1);
  }

  public decrementQuantity(): void {
    this.fastChargeQuantity.update(v => v > 1 ? v - 1 : 1);
  }

  // Transfer Area Form
  public nuevoTipoIngreso = signal<string>(TIPO_INGRESO.HOSPITALIZACION);
  public nuevoConvenioId: number | null = null;
  public esEgreso = false;
  public isSavingTransfer = signal<boolean>(false);
  public fechaHoraEgresoEfectiva: string | null = null;
  public montoSobrescrito: number | null = null;

  public camasDisponiblesIngreso = computed(() => {
    const camas = this.camasDisponibles();
    const targetSedeId = this.currentAreaSedeId();
    const filtered = targetSedeId ? camas.filter(c => c.sedeId === targetSedeId) : camas;
    return (filtered && filtered.length > 0) ? filtered : camas;
  });

  // Filtro de fecha + paginación (estilo app móvil)
  public dateFilter = signal<'todos' | 'hoy' | 'ayer' | '7dias' | 'rango'>('todos');
  public fechaDesde = signal<string>('');
  public fechaHasta = signal<string>('');
  public currentPage = signal<number>(1);
  public readonly pageSize = 8;

  private matchesDateFilter(acc: CuentaAdministrativa): boolean {
    const filter = this.dateFilter();
    if (filter === 'todos') return true;

    const raw = acc.fechaCarga || acc.fechaIngreso || acc.fechaApertura;
    if (!raw) return false;
    const d = new Date(raw);
    if (Number.isNaN(d.getTime())) return false;

    const startOfDay = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate());
    const now = new Date();

    switch (filter) {
      case 'hoy':
        return d >= startOfDay(now);
      case 'ayer': {
        const yesterday = new Date(now);
        yesterday.setDate(yesterday.getDate() - 1);
        return d >= startOfDay(yesterday) && d < startOfDay(now);
      }
      case '7dias': {
        const week = new Date(now);
        week.setDate(week.getDate() - 7);
        return d >= startOfDay(week);
      }
      case 'rango': {
        const desde = this.fechaDesde() ? new Date(this.fechaDesde() + 'T00:00:00') : null;
        const hasta = this.fechaHasta() ? new Date(this.fechaHasta() + 'T23:59:59') : null;
        if (desde && d < desde) return false;
        if (hasta && d > hasta) return false;
        return true;
      }
      default:
        return true;
    }
  }

  public setDateFilter(filter: 'todos' | 'hoy' | 'ayer' | '7dias' | 'rango'): void {
    this.dateFilter.set(filter);
    this.currentPage.set(1);
  }

  public onSearchTermChange(term: string): void {
    this.searchTerm.set(term);
    this.currentPage.set(1);
  }

  public filteredAccounts = computed(() => {
    const list = this.activeAccounts();
    const term = this.searchTerm().trim();
    const filtroSede = this.selectedFiltroSedeId();
    const currentTab = this.nursingAreaFilter() as string;
    const clinicalSedes = this.sedesClinicasActivas();
    const activeClinicalIds = new Set(clinicalSedes.map(s => (s.id || '').toLowerCase()));

    const areaFiltered = list.filter(acc => {
      if (!this.matchesDateFilter(acc)) return false;

      if (filtroSede && filtroSede !== 'TODAS') {
        if (acc.sedeId) return acc.sedeId.toLowerCase() === filtroSede.toLowerCase();
        return matchTipoIngreso(acc.tipoIngreso, currentTab);
      }

      if (!currentTab || currentTab === 'TODAS') {
        const tipoNorm = normalizeTipoIngreso(acc.tipoIngreso || '');
        const isClinicalType = !tipoNorm || (tipoNorm !== 'PARTICULAR' && tipoNorm !== 'SEGURO');
        const isActiveSede = !acc.sedeId || activeClinicalIds.size === 0 || activeClinicalIds.has(acc.sedeId.toLowerCase());
        return isClinicalType && isActiveSede;
      }

      return matchTipoIngreso(acc.tipoIngreso, currentTab);
    });

    let result = areaFiltered;
    if (term) {
      const termNorm = normalizeTipoIngreso(term);
      result = areaFiltered.filter(acc =>
        normalizeTipoIngreso(acc.pacienteNombre).includes(termNorm) ||
        normalizeTipoIngreso(acc.pacienteCedula).includes(termNorm) ||
        normalizeTipoIngreso(acc.tipoIngreso).includes(termNorm)
      );
    }

    // Ordenar de más reciente a más antiguo (descendente por fecha)
    return result.slice().sort((a, b) => {
      const rawA = a.fechaCarga || a.fechaIngreso || a.fechaApertura;
      const rawB = b.fechaCarga || b.fechaIngreso || b.fechaApertura;
      const timeA = rawA ? new Date(rawA).getTime() : 0;
      const timeB = rawB ? new Date(rawB).getTime() : 0;
      const validA = !Number.isNaN(timeA) ? timeA : 0;
      const validB = !Number.isNaN(timeB) ? timeB : 0;
      return (validB - validA) || (b.cuentaId || '').localeCompare(a.cuentaId || '');
    });
  });

  public pagedAccounts = computed(() =>
    this.filteredAccounts().slice(0, this.currentPage() * this.pageSize)
  );

  public hasMoreAccounts = computed(() =>
    this.filteredAccounts().length > this.pagedAccounts().length
  );

  public loadMoreAccounts(): void {
    this.currentPage.update(p => p + 1);
  }

  public estadoActualPaciente = computed(() => {
    const history = this.nursingHistory();
    if (!history || history.length === 0) return null;
    const latestWithState = history.find(h => h.descripcionRapida || h.descripcionDetallada);
    return latestWithState || history[0];
  });

  constructor() {
    effect(() => {
      const list = this.sedesOperativas();
      if (list.length > 0 && !this.selectedSedeId()) {
        const defaultId = list[0].id;
        this.selectedSedeId.set(defaultId);
        this.loadCatalogForSede(defaultId);
      }
    });
  }

  ngOnInit(): void {
    this.http.get<any[]>(`${environment.apiUrl}/api/Triage/niveles`).subscribe({
      next: (niveles) => {
        this.nivelesTriage.set(niveles || []);
        if (niveles && niveles.length > 0) {
          this.triageClasificacion.set(niveles[0].nombre || niveles[0].descripcion);
        }
      },
      error: () => {
        this.nivelesTriage.set([
          { id: '1', nombre: 'Nivel I (Rojo) - Reanimación' },
          { id: '2', nombre: 'Nivel II (Naranja) - Emergencia' },
          { id: '3', nombre: 'Nivel III (Amarillo) - Urgencia' },
          { id: '4', nombre: 'Nivel IV (Verde) - Menor' }
        ]);
      }
    });

    this.refreshAccounts();
    this.loadCatalogAndConvenios();
    this.loadCamasDisponibles();

    this.route.queryParams.subscribe(params => {
      if (params['tab'] === 'stock' || params['action'] === 'stock') {
        this.moduleTab.set('stock');
      } else if (params['tab'] === 'pedidos' || params['action'] === 'pedidos') {
        this.moduleTab.set('pedidos');
      } else {
        this.moduleTab.set('triage');
      }
    });
  }

  public autoSelectSedeForPatient(account: CuentaAdministrativa | null): void {
    const list = this.sedesOperativas();
    if (!list || list.length === 0) return;

    let match = account?.sedeId ? list.find(s => s.id === account.sedeId) : undefined;
    if (!match) {
      const targetRaw = account?.subAreaClinica || account?.areaClinicaNombre || account?.tipoIngreso || this.type();
      const targetNorm = normalizeTipoIngreso(targetRaw || '');

      match = list.find(s => {
        const nameNorm = normalizeTipoIngreso(s.nombre || '');
        const codeNorm = normalizeTipoIngreso(s.codigo || '');
        return nameNorm.includes(targetNorm) || targetNorm.includes(nameNorm) || codeNorm === targetNorm;
      });
    }

    const targetSedeId = match ? match.id : list[0].id;
    if (this.selectedSedeId() !== targetSedeId) {
      this.selectedSedeId.set(targetSedeId);
      this.loadCatalogForSede(targetSedeId);
    }
  }

  public loadCamasDisponibles() {
    this.http.get<any[]>(`${environment.apiUrl}/api/AreaClinica/monitoreo`).subscribe({
      next: (res) => {
        const libres = res.filter((c: any) => c.estado === 'Disponible');
        this.camasDisponibles.set(libres);
      },
      error: (err) => console.error('[ENFERMERIA] Error al cargar áreas clínicas/camas:', err)
    });
  }

  public refreshAccounts(): void {
    this.isLoading.set(true);
    this.currentPage.set(1);
    this.http.get<CuentaAdministrativa[]>(`${environment.apiUrl}/api/Billing/cuentas-administrativas?estado=Abierta`)
      .subscribe({
        next: (res) => {
          this.activeAccounts.set(res);
          this.isLoading.set(false);
          const currentSelected = this.selectedAccount();
          if (currentSelected) {
            const updated = res.find(c => c.cuentaId === currentSelected.cuentaId);
            if (updated) {
              this.selectedAccount.set(updated);
            }
          }
        },
        error: (err) => {
          console.error('[ENFERMERIA] Error loading accounts:', err);
          this.isLoading.set(false);
        }
      });
  }

  public onTransferOrDischargeCompleted(msg?: any): void {
    const messageStr = typeof msg === 'string' ? msg : 'Operación de traslado / alta procesada exitosamente.';
    this.actionMessage.set(messageStr);
    this.refreshAccounts();
    this.loadCamasDisponibles();
    setTimeout(() => this.actionMessage.set(null), 4000);
  }

  public handleActionErrorMessage(msg: any): void {
    const errorStr = typeof msg === 'string' ? msg : (msg?.detail || msg?.message || 'Error en la operación');
    this.actionMessage.set(errorStr);
  }

  public loadCatalogForSede(sedeId: string | null, soloStock: boolean = this.soloConStock()): void {
    let url = `${environment.apiUrl}/api/Catalog/unified`;
    const params: string[] = ['incluirInactivos=false'];
    if (sedeId) params.push(`sedeId=${sedeId}`);
    if (soloStock) params.push(`soloConStock=true`);
    url += `?${params.join('&')}`;

    this.http.get<ServicioCatalogo[]>(url)
      .subscribe({
        next: (res) => {
          this.servicesCatalog.set(res || []);
          this.reapplySearchFilter();
        },
        error: (err) => console.error('[ENFERMERIA] Error loading catalog:', err)
      });
  }

  private loadCatalogAndConvenios(): void {
    const currentSede = this.selectedSedeId() || this.currentAreaSedeId();
    if (currentSede) {
      this.loadCatalogForSede(currentSede);
    }

    this.http.get<Convenio[]>(`${environment.apiUrl}/api/Convenios`)
      .subscribe({
        next: (res) => this.convenios.set(res),
        error: (err) => console.error('[ENFERMERIA] Error loading convenios:', err)
      });

    this.medicoService.getAll().subscribe({
      next: (res) => this.medicos.set(res.filter(m => m.activo)),
      error: (err) => console.error('[ENFERMERIA] Error loading medicos:', err)
    });

    this.http.get<SedeDto[]>(`${environment.apiUrl}/api/Sede`).subscribe({
      next: (res) => {
        const activeSedes = res.filter(s => s.activo);
        this.sedes.set(activeSedes);
        const list = this.sedesOperativas();
        const initialSedeId = this.selectedSedeId() || (list.length > 0 ? list[0].id : null);
        if (initialSedeId) {
          this.selectedSedeId.set(initialSedeId);
          this.loadCatalogForSede(initialSedeId);
        }
      },
      error: (err) => console.error('[ENFERMERIA] Error loading sedes:', err)
    });

    this.multiSedeService.getAreasClinicas().subscribe({
      next: (areas) => this.areasClinicas.set(areas.filter(a => a.activo !== false)),
      error: (err) => console.error('[ENFERMERIA] Error loading areas clinicas:', err)
    });
  }

  public selectAccount(account: CuentaAdministrativa): void {
    this.selectedAccount.set(account);
    this.loadTriageHistory(account.cuentaId);
    this.resetTriageForm();
    this.activeTab.set('fast-charge');

    this.nuevoConvenioId = account.convenioId;
    this.nuevoTipoIngreso.set(account.tipoIngreso);
    this.esEgreso = false;

    this.autoSelectSedeForPatient(account);
    const targetSede = this.selectedSedeId() || this.currentAreaSedeId();
    if (targetSede) {
      this.loadCatalogForSede(targetSede);
    }
  }

  public loadTriageHistory(cuentaId: string): void {
    this.http.get<TriageRecord[]>(`${environment.apiUrl}/api/Enfermeria/triageHistorial/${cuentaId}`)
      .subscribe({
        next: (res) => {
          this.nursingHistory.set(res);
          this.showTriageForm = res.length === 0;
        },
        error: (err) => console.error('[ENFERMERIA] Error loading history:', err)
      });
  }

  public updateGlasgowTotal(): void {
    this.glasgowTotal = (Number(this.glasgowOcular) || 0) +
      (Number(this.glasgowVerbal) || 0) +
      (Number(this.glasgowMotor) || 0);
  }

  public resetTriageForm(): void {
    this.motivoConsulta = '';
    this.tensionArterial = '';
    this.frecuenciaCardiaca = 0;
    this.frecuenciaRespiratoria = 0;
    this.temperatura = 37;
    this.saturacionO2 = 98;
    this.glicemiaCapilar = null;

    this.estadoConciencia = DEFAULT_TRIAGE.ESTADO_CONCIENCIA;
    this.glasgowOcular = 4;
    this.glasgowVerbal = 5;
    this.glasgowMotor = 6;
    this.glasgowTotal = 15;
    this.viaAerea = DEFAULT_TRIAGE.VIA_AEREA;
    this.ventilacion = DEFAULT_TRIAGE.VENTILACION;
    this.pulso = DEFAULT_TRIAGE.PULSO;
    this.pielMucosas = DEFAULT_TRIAGE.PIEL_MUCOSAS;
    this.llenadoCapilar = DEFAULT_TRIAGE.LLENADO_CAPILAR;
    this.pupilas = DEFAULT_TRIAGE.PUPILAS;
    this.alergias = '';
    this.accesosVenosos = '';
    this.pertenencias = '';
    this.antecedentesMedicos = '';

    this.registrarConstantesVitales = true;
    this.registrarValoracionFisica = true;
    this.registrarAntecedentes = true;
    this.registrarEstadoActual = true;
    this.descripcionRapida = '';
    this.descripcionDetallada = '';

    this.isEditingTriage = false;
    this.editingTriageId = null;
    this.editingValoracionId = null;

    this.showTriageForm = this.nursingHistory().length === 0;
  }

  private buildTriagePayload(cuentaId?: string): Record<string, any> {
    return {
      ...(cuentaId ? { cuentaServicioId: cuentaId } : { triageId: this.editingTriageId, valoracionId: this.editingValoracionId }),
      motivoConsulta: this.motivoConsulta,
      tensionArterial: this.tensionArterial,
      frecuenciaCardiaca: Number(this.frecuenciaCardiaca),
      frecuenciaRespiratoria: Number(this.frecuenciaRespiratoria),
      temperatura: Number(this.temperatura),
      saturacionO2: Number(this.saturacionO2),
      glicemiaCapilar: this.glicemiaCapilar ? Number(this.glicemiaCapilar) : null,
      estadoConciencia: this.estadoConciencia,
      glasgowOcular: Number(this.glasgowOcular),
      glasgowVerbal: Number(this.glasgowVerbal),
      glasgowMotor: Number(this.glasgowMotor),
      glasgowTotal: Number(this.glasgowTotal),
      viaAerea: this.viaAerea,
      ventilacion: this.ventilacion,
      pulso: this.pulso,
      pielMucosas: this.pielMucosas,
      llenadoCapilar: this.llenadoCapilar,
      pupilas: this.pupilas,
      alergias: this.alergias,
      accesosVenosos: this.accesosVenosos,
      pertenencias: this.pertenencias,
      antecedentesMedicos: this.antecedentesMedicos,
      registrarConstantesVitales: this.registrarConstantesVitales,
      registrarValoracionFisica: this.registrarValoracionFisica,
      registrarAntecedentes: this.registrarAntecedentes,
      registrarEstadoActual: this.registrarEstadoActual,
      descripcionRapida: this.descripcionRapida,
      descripcionDetallada: this.descripcionDetallada
    };
  }

  public submitTriage(): void {
    const active = this.selectedAccount();
    if (!active) return;

    this.isLoading.set(true);

    if (this.isEditingTriage) {
      const payload = this.buildTriagePayload();
      this.http.put(`${environment.apiUrl}/api/Enfermeria/Triage`, payload)
        .subscribe({
          next: () => {
            this.showSuccess('Medición del historial corregida exitosamente.');
            this.resetTriageForm();
            this.loadTriageHistory(active.cuentaId);
            this.isLoading.set(false);
          },
          error: (err) => {
            alert('Error al modificar triage: ' + (err.error?.Error || err.message));
            this.isLoading.set(false);
          }
        });
    } else {
      const payload = this.buildTriagePayload(active.cuentaId);
      this.http.post(`${environment.apiUrl}/api/Enfermeria/Triage`, payload)
        .subscribe({
          next: () => {
            this.showSuccess('Signos vitales registrados en el historial correctamente.');
            this.resetTriageForm();
            this.loadTriageHistory(active.cuentaId);
            this.isLoading.set(false);
          },
          error: (err) => {
            alert('Error al registrar triage: ' + (err.error?.Error || err.message));
            this.isLoading.set(false);
          }
        });
    }
  }

  public onEditTriageClick(item: TriageRecord): void {
    this.motivoConsulta = item.motivoConsulta || '';
    this.tensionArterial = item.tensionArterial || '';
    this.frecuenciaCardiaca = item.frecuenciaCardiaca || 0;
    this.frecuenciaRespiratoria = item.frecuenciaRespiratoria || 0;
    this.temperatura = item.temperatura || 37;
    this.saturacionO2 = item.saturacionO2 || 98;
    this.glicemiaCapilar = item.glicemiaCapilar ?? null;

    this.estadoConciencia = item.estadoConciencia || 'Alerta';
    this.glasgowOcular = item.glasgowOcular || 4;
    this.glasgowVerbal = item.glasgowVerbal || 5;
    this.glasgowMotor = item.glasgowMotor || 6;
    this.glasgowTotal = item.glasgowTotal || 15;
    this.viaAerea = item.viaAerea || 'Permeable';
    this.ventilacion = item.ventilacion || 'Normal';
    this.pulso = item.pulso || 'Rítmico';
    this.pielMucosas = item.pielMucosas || 'Normocoloreada';
    this.llenadoCapilar = item.llenadoCapilar || '< 2 segundos';
    this.pupilas = item.pupilas || 'Isocóricas';
    this.alergias = item.alergias || '';
    this.accesosVenosos = item.accesosVenosos || '';
    this.pertenencias = item.pertenencias || '';
    this.antecedentesMedicos = item.antecedentesMedicos || '';

    this.registrarConstantesVitales = true;
    this.registrarValoracionFisica = true;
    this.registrarAntecedentes = true;
    this.registrarEstadoActual = true;
    this.descripcionRapida = item.descripcionRapida || '';
    this.descripcionDetallada = item.descripcionDetallada || '';

    this.isEditingTriage = true;
    this.editingTriageId = item.triageId || null;
    this.editingValoracionId = item.valoracionId || null;
    this.showTriageForm = true;

    setTimeout(() => {
      const formElement = document.getElementById('nursingForm');
      if (formElement) {
        formElement.scrollIntoView({ behavior: 'smooth' });
      }
    }, 50);
  }

  public onFastChargeSearchChange(val: string): void {
    this.fastChargeSearchTerm.set(val);
    this.reapplySearchFilter();
  }

  public onToggleSoloConStock(val: boolean): void {
    this.soloConStock.set(val);
    const targetSede = this.selectedSedeId() || this.currentAreaSedeId();
    this.loadCatalogForSede(targetSede, val);
  }

  public reapplySearchFilter(): void {
    const term = this.fastChargeSearchTerm().trim().toLowerCase();
    if (term.length >= 1) {
      const cartMap = new Map<string, number>();
      this.cartItems().forEach(ci => {
        const curr = cartMap.get(ci.servicioId) || 0;
        cartMap.set(ci.servicioId, curr + ci.cantidad);
      });

      const filtered = this.servicesCatalog()
        .map(s => {
          const inCart = cartMap.get(String(s.id)) || 0;
          const effectiveStock = s.esInventariable ? Math.max(0, (s.stockActual ?? 0) - inCart) : (s.stockActual ?? 0);
          return {
            ...s,
            stockDisponible: effectiveStock,
            enCarrito: inCart
          };
        })
        .filter(s => {
          if (s.activo === false) return false;
          const match = (s.descripcion || '').toLowerCase().includes(term) ||
                        (s.codigo || '').toLowerCase().includes(term);
          if (!match) return false;
          if (this.soloConStock() && s.esInventariable && (s.stockDisponible ?? 0) <= 0) {
            return false;
          }
          return true;
        });
      this.filteredServices.set(filtered);
    } else {
      this.filteredServices.set([]);
    }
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

  public selectCatalogService(service: ServicioCatalogo): void {
    this.selectedService.set(service);
    this.fastChargeSearchTerm.set(service.descripcion);
    this.filteredServices.set([]);
    this.fastChargeQuantity.set(1);
    this.selectedMedicoId.set(null);

    const classification = classifyService(service);
    const esEstudioImagen = !esServicioInforme(service) && (esEstudioTecnico(service.tipoServicioId, service['servicioInformeId']) || classification === ITEM_CLASSIFICATIONS.RX);

    this.customPrecio.set(service.precioUsd ?? 0);
    this.customHonorario.set(esEstudioImagen ? 0 : (service.honorarioBase ?? 0));

    this.activeStepperMode.set(this.mapClassificationToMode(classification));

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

  public toggleSuggestionSelection(id: string): void {
    this.selectedSuggestions.update(prev => ({
      ...prev,
      [id]: !prev[id]
    }));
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

  public addCurrentItemToCart(): void {
    const active = this.selectedAccount();
    const service = this.selectedService();
    if (!active || !service) return;

    const getUuid = generateSecureUuid;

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
      classification: classification,
      precioBase: basePrice,
      honorario: honoraryPrice,
      cantidad: effectiveQty,
      medicoId: esEstudioImagen ? null : this.selectedMedicoId(),
      medicoNombre: esEstudioImagen ? null : this.getMedicoNombre(this.selectedMedicoId()),
      areaClinicaId: this.selectedSedeId(),
      areaClinicaNombre: this.getSedeNombre(this.selectedSedeId()),
      sedeId: this.selectedSedeId(),
      sedeNombre: this.getSedeNombre(this.selectedSedeId()),
      unidadMedida: service.unidadMedida || 'UD',
      requiereInforme: esEstudioImagen ? informeMarcado : undefined,
      tipoServicioRaw
    };

    const newItems: CartItem[] = [mainItem];

    for (const sug of activeSugs) {
      if (selSugs[String(sug.id)]) {
        const sugClass = classifyService(sug);
        const sugEsInforme = esServicioInforme(sug);
        const sugDefaultHonorary = sug.honorarioBase ?? 0;
        const sugPureBasePrice = sug.precioUsd ?? 0;
        newItems.push({
          id: getUuid(),
          servicioId: String(sug.id),
          descripcion: sugEsInforme ? `${sug.descripcion} - ${mainItem.descripcion}` : sug.descripcion,
          classification: sugClass,
          precioBase: sugPureBasePrice,
          honorario: sugDefaultHonorary,
          cantidad: 1,
          medicoId: null,
          medicoNombre: null,
          areaClinicaId: this.selectedSedeId(),
          areaClinicaNombre: this.getSedeNombre(this.selectedSedeId()),
          sedeId: this.selectedSedeId(),
          sedeNombre: this.getSedeNombre(this.selectedSedeId()),
          unidadMedida: sug.unidadMedida || 'UD',
          parentCartItemId: sugEsInforme && esEstudioImagen ? mainItem.id : undefined,
          requiereInforme: sugEsInforme ? true : undefined,
          tipoServicioRaw: sugEsInforme ? 'INFORME' : undefined
        });
      }
    }

    this.cartItems.update(prev => [...prev, ...newItems]);
    this.resetCurrentItemSelection();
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
      if (item.sedeId) {
        this.selectedSedeId.set(item.sedeId);
      } else if (item.areaClinicaId) {
        this.selectedSedeId.set(item.areaClinicaId);
      }

      const classification = classifyService(catalogItem);
      this.activeStepperMode.set(this.mapClassificationToMode(classification));
      this.currentStep.set(2);
    }
  }

  // **VERIFICACIÓN DEL FLUJO DE CARGA MASIVA Y ACTUALIZACIÓN DE CUENTA**
  public submitAllCartItems(): void {
    const active = this.selectedAccount();
    const items = this.cartItems();
    if (!active || items.length === 0) return;

    this.isSavingFastCharge.set(true);

    const targetSedeId = this.selectedSedeId() || this.currentAreaSedeId();

    const payload = {
      cuentaId: active.cuentaId || null, // Vinculación directa con la cuenta abierta
      pacienteId: active.pacienteId,
      tipoIngreso: active.tipoIngreso,
      convenioId: active.convenioId || null,
      origenCarga: active.subAreaClinica || active.tipoIngreso,
      sedeId: targetSedeId || null,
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
        sedeId: item.sedeId || targetSedeId || null,
        requiereInforme: item.requiereInforme === true
      }))
    };

    this.http.post(`${environment.apiUrl}/api/Billing/CargarServiciosMasivo`, payload)
      .subscribe({
        next: () => {
          this.showSuccess(`${items.length} servicio(s) cargado(s) a la cuenta del paciente.`);
          this.cartItems.set([]);
          this.resetCurrentItemSelection();
          this.isSavingFastCharge.set(false);
          this.refreshAccounts();
          this.loadCatalogForSede(this.selectedSedeId());
        },
        error: (err: any) => {
          let errorMsg = 'Error al procesar la solicitud.';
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
          alert('Error al cargar servicios: ' + errorMsg);
          this.isSavingFastCharge.set(false);
        }
      });
  }

  public getSedeNombre(sedeId: string | null): string {
    if (!sedeId) return '';
    const s = this.sedes().find(x => x.id === sedeId);
    return s ? s.nombre.toUpperCase() : 'DESCONOCIDA';
  }

  public onSedeSelected(sedeId: string | null): void {
    this.selectedSedeId.set(sedeId);
    this.loadCatalogForSede(sedeId);
  }

  public submitTransfer(): void {
    const active = this.selectedAccount();
    if (!active) return;

    this.isSavingTransfer.set(true);

    const payload = {
      pacienteId: active.pacienteId,
      nuevoTipoIngreso: this.esEgreso ? 'Particular' : this.nuevoTipoIngreso(),
      nuevoConvenioId: this.esEgreso ? null : this.nuevoConvenioId,
      usuarioTraslado: '',
      esEgreso: this.esEgreso,
      nuevaAreaClinicaId: this.esEgreso ? null : this.selectedCamaId(),
      fechaHoraEgresoEfectiva: this.fechaHoraEgresoEfectiva ? new Date(this.fechaHoraEgresoEfectiva).toISOString() : null,
      montoSobrescrito: this.montoSobrescrito || null
    };

    this.http.post(`${environment.apiUrl}/api/Enfermeria/Traslado`, payload)
      .subscribe({
        next: () => {
          if (this.esEgreso) {
            this.showSuccess('Paciente dado de alta administrativamente. La cuenta actual ha sido cerrada.');
          } else {
            this.showSuccess(`Paciente trasladado exitosamente a la ubicación: ${this.nuevoTipoIngreso()}.`);
          }
          this.selectedAccount.set(null);
          this.nursingHistory.set([]);
          this.fechaHoraEgresoEfectiva = null;
          this.montoSobrescrito = null;
          this.refreshAccounts();
          this.isSavingTransfer.set(false);
        },
        error: (err) => {
          alert('Error al procesar traslado: ' + (err.error?.Error || err.message));
          this.isSavingTransfer.set(false);
        }
      });
  }

  // Alta Médica Handlers
  public isAltaDropdownOpen = signal<boolean>(false);
  public showAltaModal = signal<boolean>(false);
  public showSolvenciaModal = signal<boolean>(false);
  public tipoAltaSeleccionada = signal<number>(0);
  public observacionesAlta = signal<string>('');
  public confirmadoEnfermeriaSinSolvencia = signal<boolean>(false);
  public isProcessingAlta = signal<boolean>(false);

  @HostListener('document:click', ['$event'])
  public onDocumentClick(event: MouseEvent): void {
    if (this.isAltaDropdownOpen()) {
      const target = event.target as HTMLElement;
      if (this.elementRef?.nativeElement && !this.elementRef.nativeElement.querySelector('.alta-dropdown-container')?.contains(target)) {
        this.isAltaDropdownOpen.set(false);
      }
    }
  }

  public toggleAltaDropdown(event?: Event): void {
    event?.stopPropagation();
    this.isAltaDropdownOpen.update(prev => !prev);
  }

  public closeAltaDropdown(): void {
    this.isAltaDropdownOpen.set(false);
  }

  public iniciarAltaMedica(tipo: number): void {
    this.isAltaDropdownOpen.set(false);
    const active = this.selectedAccount();
    if (!active) {
      alert('Debe seleccionar un paciente de la lista.');
      return;
    }
    this.tipoAltaSeleccionada.set(tipo);
    this.observacionesAlta.set('');
    this.confirmadoEnfermeriaSinSolvencia.set(false);

    const total = active.total || 0;
    const pagado = active['totalPagado'] || 0;
    const saldo = active['saldoPendiente'] !== undefined ? active['saldoPendiente'] : Math.max(0, total - pagado);

    if (saldo > 0) {
      this.showSolvenciaModal.set(true);
    } else {
      this.showAltaModal.set(true);
    }
  }

  public continuarAltaSinSolvencia(): void {
    this.confirmadoEnfermeriaSinSolvencia.set(true);
    this.showSolvenciaModal.set(false);
    this.showAltaModal.set(true);
  }

  public onConfirmarAltaPaciente(datos: { tipo: number; observaciones: string }): void {
    this.tipoAltaSeleccionada.set(datos.tipo);
    this.observacionesAlta.set(datos.observaciones);
    this.procesarAltaPaciente();
  }

  public procesarAltaPaciente(): void {
    const active = this.selectedAccount();
    if (!active) return;

    this.isProcessingAlta.set(true);
    const payload = {
      pacienteId: active.pacienteId,
      admisionId: active.cuentaId,
      tipoAlta: this.tipoAltaSeleccionada(),
      observaciones: this.observacionesAlta(),
      confirmadoPorEnfermeriaSinSolvencia: this.confirmadoEnfermeriaSinSolvencia()
    };

    this.http.post(`${environment.apiUrl}/api/Enfermeria/Alta`, payload).subscribe({
      next: (res: any) => {
        this.isProcessingAlta.set(false);
        this.showAltaModal.set(false);
        this.showSuccess(res?.mensaje || 'Alta médica registrada exitosamente.');
        this.refreshAccounts();
      },
      error: (err: any) => {
        this.isProcessingAlta.set(false);
        const rawBody = err.error;
        const errorMsg =
          (typeof rawBody === 'string' ? rawBody : null) ||
          rawBody?.error ||
          rawBody?.Error ||
          rawBody?.message ||
          rawBody?.Message ||
          err.message ||
          'Error al registrar el alta médica.';

        if (errorMsg.toLowerCase().includes('saldo pendiente') || errorMsg.toLowerCase().includes('solvencia')) {
          this.showAltaModal.set(false);
          this.showSolvenciaModal.set(true);
        } else {
          alert('Error al registrar el alta médica: ' + errorMsg);
        }
      }
    });
  }

  public onTransferError(err: string): void {
    alert(err);
  }

  private showSuccess(msg: string): void {
    this.actionMessage.set(msg);
    setTimeout(() => this.actionMessage.set(null), 6000);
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

  public getMedicoNombre(medicoId: string | null): string {
    if (!medicoId) return '';
    const m = this.medicos().find(x => x.id === medicoId);
    return m ? m.nombre.toUpperCase() : 'DESCONOCIDO';
  }

  public getMedicoEspecialidad(medicoId: string | null): string {
    if (!medicoId) return '';
    const m = this.medicos().find(x => x.id === medicoId);
    return m ? (m.especialidad?.toUpperCase() || 'GENERAL') : 'GENERAL';
  }

  public abrirModalIngreso() {
    this.searchIngresoTerm.set('');
    this.patientsEncontrados.set([]);
    this.selectedPatientForIngreso.set(null);
    this.convenioIngresoId.set(null);
    this.showNewPatientForm.set(false);
    this.selectedCamaId.set(null);
    this.medicoTratanteIngresoId.set(null);
    this.loadCamasDisponibles();
    this.newPatientData = {
      cedula: '', nombre: '', apellidos: '', correo: '', celular: '', telefono: '', direccion: '',
      fechaNacimiento: new Date().toISOString().split('T')[0], sexo: 'ND',
      tipoCorreo: DEFAULT_TRIAGE.TIPO_CORREO, codigoCelular: DEFAULT_TRIAGE.CODIGO_CELULAR, codigoTelefono: DEFAULT_TRIAGE.CODIGO_TELEFONO
    };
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
    this.errorMessage.set(null);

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
    this.triageClasificacion.set(DEFAULT_TRIAGE.CLASIFICACION);
    this.triageEstadoConciencia.set(DEFAULT_TRIAGE.ESTADO_CONCIENCIA);
    this.triageGlasgowOcular.set(4);
    this.triageGlasgowVerbal.set(5);
    this.triageGlasgowMotor.set(6);
    this.triageViaAerea.set(DEFAULT_TRIAGE.VIA_AEREA);
    this.triageVentilacion.set(DEFAULT_TRIAGE.VENTILACION);
    this.triagePulso.set(DEFAULT_TRIAGE.PULSO);
    this.triagePielMucosas.set(DEFAULT_TRIAGE.PIEL_MUCOSAS);
    this.triageLlenadoCapilar.set(DEFAULT_TRIAGE.LLENADO_CAPILAR);
    this.triagePupilas.set(DEFAULT_TRIAGE.PUPILAS);
    this.triageAlergiasNinguna.set(true);
    this.triageAlergiasEspecificar.set('');
    this.triageAccesosVenososTrae.set(false);
    this.triageAccesosVenososLugar.set('');
    this.triagePertenencias.set(DEFAULT_TRIAGE.PERTENENCIAS);
    this.triageAntecedenteHTA.set(false);
    this.triageAntecedenteDiabetes.set(false);
    this.triageAntecedenteCardiopatia.set(false);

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

  private procesarIngresoNuevoPaciente(): void {
    if (!this.newPatientData.cedula?.trim() || !this.newPatientData.nombre?.trim()) {
      this.errorMessage.set("La Cédula y los Nombres son campos obligatorios.");
      return;
    }

    this.newPatientData.apellidos = (this.newPatientData.apellidos || '').trim();
    this.newPatientData.celular = (this.newPatientData.celular || '').trim();

    this.isLoading.set(true);
    this.patientService.createPatient(this.newPatientData).subscribe({
      next: (p: PatientRecord) => {
        if (this.type() === TIPO_INGRESO.EMERGENCIA && !this.omitirTriage()) {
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
  }

  private procesarIngresoPacienteExistente(): void {
    let patient = this.selectedPatientForIngreso();
    if (!patient && this.patientsEncontrados().length > 0) {
      patient = this.patientsEncontrados()[0];
      this.seleccionarPacienteIngreso(patient);
    }

    if (!patient) {
      this.errorMessage.set("Por favor busque y seleccione un paciente o complete el formulario de nuevo registro.");
      return;
    }

    if (this.type() === TIPO_INGRESO.EMERGENCIA && !this.omitirTriage()) {
      this.triageSelectedPatientId.set(patient.id);
      this.ingresoStep.set(2);
      window.scrollTo({ top: 0, behavior: 'smooth' });
    } else {
      this.isLoading.set(true);
      this.abrirCuentaParaPaciente(patient.id);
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

  public procesarIngreso() {
    this.errorMessage.set(null);

    if (this.esMedicoTratanteRequerido() && !this.medicoTratanteIngresoId()) {
      this.errorMessage.set('Debe seleccionar un Médico Tratante para ingreso a ' + this.type() + '.');
      return;
    }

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

    if (this.fechaNacimientoFormatted?.length === 10) {
      const parts = this.fechaNacimientoFormatted.split('-');
      if (parts.length === 3) {
        this.newPatientData.fechaNacimiento = `${parts[2]}-${parts[1]}-${parts[0]}`;
      }
    }

    if (this.showNewPatientForm()) {
      this.procesarIngresoNuevoPaciente();
    } else {
      this.procesarIngresoPacienteExistente();
    }
  }

  private abrirCuentaParaPaciente(pacienteId: string) {
    const targetType = this.type();
    const respPayload = this.buildResponsablePayload();
    this.facturacionService.abrirCuenta(pacienteId, targetType, this.convenioIngresoId(), this.selectedCamaId(), this.medicoTratanteIngresoId(), respPayload || undefined).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.showIngresoModal.set(false);
        this.actionMessage.set(`Paciente ingresado exitosamente a la sección de ${targetType}.`);
        setTimeout(() => this.actionMessage.set(null), 5000);
        if (targetType === TIPO_INGRESO.EMERGENCIA || targetType === TIPO_INGRESO.HOSPITALIZACION || targetType === TIPO_INGRESO.UCI) {
          this.nursingAreaFilter.set(targetType as TipoIngresoType);
        }
        this.refreshAccounts();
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
    this.facturacionService.abrirCuenta(pacienteId, 'Emergencia', this.convenioIngresoId(), this.selectedCamaId(), this.medicoTratanteIngresoId(), respPayload || undefined).subscribe({
      next: (res: any) => {
        const cuentaId = res?.cuentaId || res?.CuentaId || res?.id || (typeof res === 'string' ? res : null);
        if (!cuentaId) {
          this.isLoading.set(false);
          this.errorMessage.set("Error: No se pudo obtener el ID de la cuenta creada.");
          return;
        }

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

        this.http.post(`${environment.apiUrl}/api/Enfermeria/Triage`, triagePayload).subscribe({
          next: () => {
            this.isLoading.set(false);
            this.showIngresoModal.set(false);
            this.actionMessage.set(`Paciente ingresado y triage registrado exitosamente en Emergencia.`);
            setTimeout(() => this.actionMessage.set(null), 5000);
            this.nursingAreaFilter.set('Emergencia');
            this.refreshAccounts();
          },
          error: (err: any) => {
            this.isLoading.set(false);
            this.showIngresoModal.set(false);
            this.actionMessage.set(`Paciente ingresado, pero hubo un error al registrar el triage: ${err.error?.Error || err.message}`);
            setTimeout(() => this.actionMessage.set(null), 8000);
            this.refreshAccounts();
          }
        });
      },
      error: (err: any) => {
        this.isLoading.set(false);
        this.errorMessage.set(err.error?.Error || err.error?.message || "Error al abrir la cuenta clínica.");
      }
    });
  }

  public get fechaNacimientoFormatted(): string {
    if (!this.newPatientData.fechaNacimiento) return '';
    const parts = this.newPatientData.fechaNacimiento.split('-');
    if (parts.length === 3) {
      return `${parts[2]}-${parts[1]}-${parts[0]}`;
    }
    return this.newPatientData.fechaNacimiento;
  }
  public set fechaNacimientoFormatted(val: string) {
    if (val && val.length === 10) {
      const parts = val.split('-');
      if (parts.length === 3) {
        this.newPatientData.fechaNacimiento = `${parts[2]}-${parts[1]}-${parts[0]}`;
      }
    }
  }

  logout(): void {
    this.authService.logout();
  }
}