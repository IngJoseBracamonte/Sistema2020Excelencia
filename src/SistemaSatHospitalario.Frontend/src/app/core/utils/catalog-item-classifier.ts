import { TipoServicioEnum } from '../models/tipo-servicio.enum';

export type CatalogItemClassification =
  | 'Consulta'
  | 'Servicio'
  | 'Laboratorio'
  | 'RX'
  | 'Medicamento'
  | 'Procedimiento';

type CatalogLike = any;

const CONSULTATION_TYPES = new Set(['CONSULTA', 'CITAS', 'EVALUACION']);
const NON_CONSULTATION_TYPES = new Set([
  'SERVICIO', 'SERVICIO_GENERAL', 'PROCEDIMIENTO', 'PROCEDIMIENTOS',
  'CIRUGIA', 'QUIRURGICO', 'HOSPITALARIO', 'HOSPITALIZACION',
  'INSUMO', 'LABORATORIO', 'RX', 'TOMO', 'INFORME',
  'EMERGENCIA', 'UCI', 'TRASLADO'
]);

function normalize(value: unknown): string {
  return String(value ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim()
    .toUpperCase();
}

/** Devuelve la primera receta BOM no vacía en cualquiera de los contratos conocidos. */
export function extractBomRecipe(raw: any): any[] {
  if (!raw) return [];
  const candidates = [
    raw.recetaInsumos, raw.RecetaInsumos,
    raw.receta, raw.Receta,
    raw.insumosReceta, raw.InsumosReceta
  ];
  return candidates.find(value => Array.isArray(value) && value.length > 0) ?? [];
}

/**
 * Los artículos de inventario directos exponen una receta autorreferenciada de una unidad.
 * Esa fila no debe convertir un insumo individual en un combo; una BOM explícita sí prevalece.
 */
export function isBomComboItem(item: CatalogLike): boolean {
  if (!item) return false;
  const explicitFlag = item.esComboBom ?? item.EsComboBom;
  if (Boolean(explicitFlag)) return true;

  const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
  const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
  if (typeId === TipoServicioEnum.Insumo || categoryId === 4) return false;

  return extractBomRecipe(item).length > 0;
}

export function requiresInventoryDeduction(item: CatalogLike): boolean {
  if (!item) return false;
  return Boolean(
    item.requiereInventario
    || item.RequiereInventario
    || item.esInventariable
    || item.EsInventariable
  ) || isBomComboItem(item);
}

export function isConsultationCatalogItem(item: CatalogLike): boolean {
  if (!item) return false;

  // 1. BOM e inventario siempre impiden clasificar el elemento como consulta.
  if (isBomComboItem(item) || requiresInventoryDeduction(item)) return false;

  const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
  const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);

  // 2. Insumos y farmacia no son consultas.
  if (typeId === TipoServicioEnum.Insumo || categoryId === 4) return false;

  // 3. Estudios técnicos e informes no son consultas, incluso si comparten una categoría heredada.
  const tipo = normalize(item.tipo ?? item.Tipo ?? item.editorType ?? '');
  if (
    Boolean(item.esServicioInforme ?? item.EsServicioInforme)
    || typeId === TipoServicioEnum.Laboratorio
    || typeId === TipoServicioEnum.RX
    || typeId === TipoServicioEnum.Tomo
    || typeId === TipoServicioEnum.Informe
    || ['RX', 'TOMO', 'LABORATORIO'].includes(tipo)
  ) {
    return false;
  }

  // 4. Respetar un false explícito del backend o un false explícito recibido en JSON.
  const hasOwnLowerCaseValue = Object.prototype.hasOwnProperty.call(item, 'isConsultation');
  if (
    item.IsConsultation === false
    || (hasOwnLowerCaseValue && item.isConsultation === false)
    || item.isConsultationBackend === false
  ) {
    return false;
  }

  // 5. La categoría canónica tiene prioridad sobre etiquetas textuales heredadas.
  if (categoryId === 1) return true;

  // 6-7. Determinar por la naturaleza textual del ítem.
  if (CONSULTATION_TYPES.has(tipo)) return true;
  if (NON_CONSULTATION_TYPES.has(tipo)) return false;

  // 8. Fallback exclusivamente para registros legados sin tipo explícito.
  return tipo.length === 0 && typeId === TipoServicioEnum.Medico;
}

export class CatalogItemClassifier {
  static isBomCombo(item: CatalogLike): boolean {
    return isBomComboItem(item);
  }

  static isImagingStudy(item: CatalogLike): boolean {
    if (!item) return false;
    const type = normalize(item.editorType || item.EditorType || item.tipo || item.Tipo);
    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    return Boolean(item.servicioInformeId ?? item.ServicioInformeId)
      || typeId === TipoServicioEnum.RX
      || typeId === TipoServicioEnum.Tomo
      || [3, 6].includes(categoryId)
      || ['RX', 'RAYOS X', 'TOMO', 'TOMOGRAFIA', 'RADIOLOGIA', 'IMAGENOLOGIA'].includes(type);
  }

  static isConsultationItem(item: CatalogLike): boolean {
    return isConsultationCatalogItem(item);
  }

  static classifyCatalogItem(item: CatalogLike): CatalogItemClassification {
    if (!item) return 'Servicio';
    if (isBomComboItem(item)) return 'Servicio';

    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    const type = normalize(item.editorType || item.EditorType || item.tipo || item.Tipo);

    if (
      requiresInventoryDeduction(item)
      || typeId === TipoServicioEnum.Insumo
      || categoryId === 4
      || ['MEDICAMENTO', 'MEDICINA', 'INSUMO', 'FARMACIA', 'MATERIAL'].includes(type)
    ) {
      return 'Medicamento';
    }

    if (this.isImagingStudy(item)) return 'RX';
    if (this.isConsultationItem(item)) return 'Consulta';
    if (typeId === TipoServicioEnum.Laboratorio || categoryId === 2 || type.includes('LAB')) return 'Laboratorio';
    if (['PROCEDIMIENTO', 'PROCEDIMIENTOS'].includes(type)) return 'Procedimiento';

    return 'Servicio';
  }
}