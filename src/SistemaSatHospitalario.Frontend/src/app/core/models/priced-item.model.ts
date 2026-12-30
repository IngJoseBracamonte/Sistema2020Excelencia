import {
  CatalogItemClassifier,
  extractBomRecipe,
  isBomComboItem,
  requiresInventoryDeduction,
  isConsultationCatalogItem
} from '../utils/catalog-item-classifier';

export abstract class BasePricedItem {
  id: string;
  codigo: string;
  descripcion: string;
  precio: number; // Bs para compatibilidad
  precioBs?: number;
  precioUsd?: number;
  honorarioUsd?: number;
  tipo: string;
  tipoServicioId?: number;
  honorariumCategory?: string;
  editorType?: string;
  categoryId: number; // V5.2 structural classification
  esLegacy: boolean;
  activo?: boolean;
  honorarioBase?: number;
  requiereInventario?: boolean;
  esInventariable?: boolean;
  esComboBom?: boolean;
  /** Preserve an explicit false returned by the API without colliding with the computed getter. */
  isConsultationBackend?: boolean;
  servicioInformeId?: string;
  esServicioInforme?: boolean;
  requiereInforme?: boolean;
  medicoInterpreteId?: string;
  sugerenciasIds?: string[];
  honorariosMedicos?: { medicoId: string; medicoNombre?: string; honorario: number }[];
  recetaInsumos?: { insumoId: string; cantidad: number; unidadMedidaConsumo: string }[];
  mostrarEnCompromiso?: boolean;

  // Campos generales de precio base
  precioBaseUsd?: number;

  // Campos quirúrgicos (CIRUGIA)
  complejidad?: string;
  duracionEstimadaMinutos?: number;
  requiereAnestesia?: boolean;
  tipoAnestesia?: string;
  clasificacionRiesgo?: string;
  notasPreoperatorias?: string;
  notasPostoperatorias?: string;
  protocoloQuirurgico?: string;
  indicaciones?: string;
  contraindicaciones?: string;
  equipoQuirurgico?: { id: string; nombre: string; codigo: string; cantidad: number }[];
  honorariosEquipo?: { rol: string; honorarioUsd: number }[];

  // Campos de Tomografía (TOMOGRAFIA)
  requiereContraste?: boolean;
  protocoloTecnico?: string;

  // Datos para Citas y Sincronización
  medicoId?: string;
  medicoNombre?: string;
  horaCita?: string;
  comentario?: string;
  detalleId?: string;
  detallePadreId?: string;
  clientItemId?: string;
  parentClientItemId?: string;
  hora?: string;
  especialidadId?: string;

  // Getters delegados para compatibilidad de migración (PascalCase -> camelCase)
  get SugerenciasIds(): string[] | undefined { return this.sugerenciasIds; }
  get PrecioBs(): number | undefined { return this.precioBs; }
  get PrecioUsd(): number | undefined { return this.precioUsd; }
  get HonorarioUsd(): number | undefined { return this.honorarioUsd; }
  get HonorarioBase(): number | undefined { return this.honorarioBase; }
  get RequiereInventario(): boolean | undefined { return this.requiereInventario; }
  get EsInventariable(): boolean | undefined { return this.esInventariable; }
  get EsComboBom(): boolean | undefined { return this.esComboBom; }
  get ServicioInformeId(): string | undefined { return this.servicioInformeId; }
  get EsServicioInforme(): boolean | undefined { return this.esServicioInforme; }
  get PrecioBaseUsd(): number | undefined { return this.precioBaseUsd; }
  get Complejidad(): string | undefined { return this.complejidad; }
  get DuracionEstimadaMinutos(): number | undefined { return this.duracionEstimadaMinutos; }
  get RequiereAnestesia(): boolean | undefined { return this.requiereAnestesia; }
  get TipoAnestesia(): string | undefined { return this.tipoAnestesia; }
  get ClasificacionRiesgo(): string | undefined { return this.clasificacionRiesgo; }
  get NotasPreoperatorias(): string | undefined { return this.notasPreoperatorias; }
  get NotasPostoperatorias(): string | undefined { return this.notasPostoperatorias; }
  get ProtocoloQuirurgico(): string | undefined { return this.protocoloQuirurgico; }
  get Indicaciones(): string | undefined { return this.indicaciones; }
  get Contraindicaciones(): string | undefined { return this.contraindicaciones; }
  get EquipoQuirurgico(): any[] | undefined { return this.equipoQuirurgico; }
  get HonorariosEquipo(): any[] | undefined { return this.honorariosEquipo; }
  get RequiereContraste(): boolean | undefined { return this.requiereContraste; }
  get ProtocoloTecnico(): string | undefined { return this.protocoloTecnico; }
  get RequiereInforme(): boolean | undefined { return this.requiereInforme; }
  get MedicoInterpreteId(): string | undefined { return this.medicoInterpreteId; }
  get MostrarEnCompromiso(): boolean | undefined { return this.mostrarEnCompromiso; }

  constructor(data: any) {
    if (!data) data = {};
    this.id = data.id || data.Id || '';
    this.codigo = data.codigo || data.Codigo || '';
    this.descripcion = data.descripcion || data.Descripcion || '';
    this.precio = data.precio ?? data.Precio ?? 0;
    this.precioBs = data.precioBs ?? data.PrecioBs;
    this.precioUsd = data.precioUsd ?? data.PrecioUsd;
    this.tipo = data.tipo || data.Tipo || '';
    this.tipoServicioId = data.tipoServicioId ?? data.TipoServicioId;
    this.editorType = data.editorType || data.EditorType || data.tipo || data.Tipo || 'SERVICIO';
    this.categoryId = data.categoryId ?? data.CategoryId ?? 0;
    this.esLegacy = data.esLegacy ?? data.EsLegacy ?? false;
    this.activo = data.activo ?? data.Activo ?? true;
    this.mostrarEnCompromiso = data.mostrarEnCompromiso ?? data.MostrarEnCompromiso ?? false;
    this.honorarioBase = data.honorarioBase ?? data.HonorarioBase ?? 0;
    this.recetaInsumos = extractBomRecipe(data) as any[];
    this.esComboBom = isBomComboItem({ ...data, recetaInsumos: this.recetaInsumos });
    this.requiereInventario = requiresInventoryDeduction({
      ...data,
      esComboBom: this.esComboBom,
      recetaInsumos: this.recetaInsumos
    });
    this.esInventariable = Boolean(data.esInventariable || data.EsInventariable || this.requiereInventario);
    const explicitConsultation = data.IsConsultation
      ?? (Object.prototype.hasOwnProperty.call(data, 'isConsultation') ? data.isConsultation : undefined);
    this.isConsultationBackend = explicitConsultation === false ? false : undefined;
    this.servicioInformeId = data.servicioInformeId ?? data.ServicioInformeId;
    this.esServicioInforme = data.esServicioInforme ?? data.EsServicioInforme ?? false;
    this.sugerenciasIds = data.sugerenciasIds ?? data.SugerenciasIds ?? [];
    this.honorariosMedicos = data.honorariosMedicos || data.HonorariosMedicos || [];

    // Precio base USD (campo específico de servicios con precio base distinto al honorario)
    this.precioBaseUsd = data.precioBaseUsd ?? data.PrecioBaseUsd;

    // Campos quirúrgicos
    this.complejidad = data.complejidad ?? data.Complejidad;
    this.duracionEstimadaMinutos = data.duracionEstimadaMinutos ?? data.DuracionEstimadaMinutos;
    this.requiereAnestesia = data.requiereAnestesia ?? data.RequiereAnestesia;
    this.tipoAnestesia = data.tipoAnestesia ?? data.TipoAnestesia;
    this.clasificacionRiesgo = data.clasificacionRiesgo ?? data.ClasificacionRiesgo;
    this.notasPreoperatorias = data.notasPreoperatorias ?? data.NotasPreoperatorias;
    this.notasPostoperatorias = data.notasPostoperatorias ?? data.NotasPostoperatorias;
    this.protocoloQuirurgico = data.protocoloQuirurgico ?? data.ProtocoloQuirurgico;
    this.indicaciones = data.indicaciones ?? data.Indicaciones;
    this.contraindicaciones = data.contraindicaciones ?? data.Contraindicaciones;
    this.equipoQuirurgico = data.equipoQuirurgico ?? data.EquipoQuirurgico ?? [];
    this.honorariosEquipo = data.honorariosEquipo ?? data.HonorariosEquipo ?? [];

    // Campos de tomografía
    this.requiereContraste = data.requiereContraste ?? data.RequiereContraste;
    this.protocoloTecnico = data.protocoloTecnico ?? data.ProtocoloTecnico;

    this.medicoId = data.medicoId ?? data.MedicoId;
    this.medicoNombre = data.medicoNombre ?? data.MedicoNombre;
    this.horaCita = data.horaCita ?? data.HoraCita;
    this.comentario = data.comentario ?? data.Comentario;
    this.detalleId = data.detalleId ?? data.DetalleId;
    this.detallePadreId = data.detallePadreId ?? data.DetallePadreId;
    this.clientItemId = data.clientItemId ?? data.ClientItemId;
    this.parentClientItemId = data.parentClientItemId ?? data.ParentClientItemId;
    this.hora = data.hora ?? data.Hora;
    this.especialidadId = data.especialidadId ?? data.EspecialidadId;
    this.requiereInforme = data.requiereInforme ?? data.RequiereInforme;
    this.medicoInterpreteId = data.medicoInterpreteId ?? data.MedicoInterpreteId;

    // Preservar precioUsd tal cual llega del backend (PrecioBase); no sumar honorarioBase sobre el ítem base del catálogo.
    if (data.honorarioUsd !== undefined && data.honorarioUsd !== null) {
      this.honorarioUsd = data.honorarioUsd;
    } else if (data.HonorarioUsd !== undefined && data.HonorarioUsd !== null) {
      this.honorarioUsd = data.HonorarioUsd;
    } else {
      this.honorarioUsd = this.honorarioBase ?? 0;
    }
  }

  getFormattedBs(tasa: number): string {
    const val = (this.precioUsd ?? 0) * tasa;
    const finalVal = val > 0 ? val : (this.precioBs ?? this.precio);
    return finalVal.toLocaleString('es-VE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  getRawBs(tasa: number): number {
    const val = (this.precioUsd ?? 0) * tasa;
    return val > 0 ? val : (this.precioBs ?? this.precio);
  }

  get displayPriceBs(): string {
    const val = this.precioBs ?? this.precio;
    return val.toLocaleString('es-VE', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  get displayPriceUsd(): string {
    const val = this.precioUsd ?? 0;
    return val.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  }

  isConsultationItem(): boolean {
    return isConsultationCatalogItem(this);
  }

  get isConsultation(): boolean {
    return this.isConsultationItem();
  }

  get isImagingStudy(): boolean {
    return CatalogItemClassifier.isImagingStudy(this);
  }
}

export class CatalogItem extends BasePricedItem {}

/**
 * Clasifica de forma canónica y declarativa si un ítem corresponde a una Consulta / Atención Médica.
 * Elimina la búsqueda ambigua por prefijos ('CONS', 'MEDI', etc.) respetando principios DB-Driven.
 */
export function isConsultationItem(item: any): boolean {
  return isConsultationCatalogItem(item);
}