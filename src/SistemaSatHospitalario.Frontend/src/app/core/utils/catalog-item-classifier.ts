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
  'EMERGENCIA', 'UCI', 'TRASLADO', 'INFORME'
]);

function normalize(value: unknown): string {
  return String(value ?? '')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim()
    .toUpperCase();
}

function recipesOf(item: CatalogLike): any[] {
  if (!item) return [];
  const candidates = [
    item.recetaInsumos, item.RecetaInsumos,
    item.receta, item.Receta,
    item.insumosReceta, item.InsumosReceta
  ];
  const populated = candidates.find(value => Array.isArray(value) && value.length > 0);
  if (Array.isArray(populated)) return populated;
  return candidates.find(Array.isArray) ?? [];
}

export class CatalogItemClassifier {
  static isBomCombo(item: CatalogLike): boolean {
    if (!item) return false;
    const explicitFlag = item.esComboBom ?? item.EsComboBom;
    if (explicitFlag !== undefined && explicitFlag !== null) return Boolean(explicitFlag);

    // Los insumos directos también exponen una receta propia para representar su unidad;
    // esa fila no equivale a un combo BOM vendible.
    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    if (typeId === 5 || categoryId === 4) return false;

    return recipesOf(item).length > 0;
  }

  static isImagingStudy(item: CatalogLike): boolean {
    if (!item) return false;
    const type = normalize(item.editorType || item.EditorType || item.tipo || item.Tipo);
    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    return Boolean(item.servicioInformeId ?? item.ServicioInformeId)
      || [3, 4].includes(typeId)
      || [3, 6].includes(categoryId)
      || ['RX', 'RAYOS X', 'TOMO', 'TOMOGRAFIA', 'RADIOLOGIA', 'IMAGENOLOGIA'].includes(type);
  }

  static isConsultationItem(item: CatalogLike): boolean {
    if (!item || this.isBomCombo(item)) return false;

    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    const requiresInventory = Boolean(
      item.requiereInventario
      || item.RequiereInventario
      || item.esInventariable
      || item.EsInventariable
    );

    if (
      requiresInventory
      || typeId === 5
      || categoryId === 4
      || Boolean(item.esServicioInforme ?? item.EsServicioInforme)
      || this.isImagingStudy(item)
    ) {
      return false;
    }

    const editorType = normalize(item.editorType || item.EditorType);
    const tipo = normalize(item.tipo || item.Tipo);
    const honorariumCategory = normalize(item.honorariumCategory || item.HonorariumCategory);

    // La categoría relacional es una señal explícita y mantiene las consultas canónicas.
    if (categoryId === 1) return true;

    // Un EditorType definido como servicio/procedimiento/cirugía prevalece sobre aliases heredados.
    if (editorType && NON_CONSULTATION_TYPES.has(editorType)) return false;
    if (editorType && CONSULTATION_TYPES.has(editorType)) return true;

    // Si no hay editor explícito, usar el tipo canónico del DTO.
    if (!editorType && CONSULTATION_TYPES.has(tipo)) return true;
    if (!editorType && CONSULTATION_TYPES.has(honorariumCategory)) return true;

    // TipoServicioId=1 aislado nunca basta: procedimientos y servicios base también lo heredaron.
    return false;
  }

  static classifyCatalogItem(item: CatalogLike): CatalogItemClassification {
    if (!item) return 'Servicio';

    // Un combo BOM se vende como servicio compuesto, aunque use TipoServicioId de inventario.
    if (this.isBomCombo(item)) return 'Servicio';

    const typeId = Number(item.tipoServicioId ?? item.TipoServicioId ?? 0);
    const categoryId = Number(item.categoryId ?? item.CategoryId ?? 0);
    const type = normalize(item.editorType || item.EditorType || item.tipo || item.Tipo);

    if (
      Boolean(item.requiereInventario || item.RequiereInventario || item.esInventariable || item.EsInventariable)
      || typeId === 5
      || categoryId === 4
      || ['MEDICAMENTO', 'MEDICINA', 'INSUMO', 'FARMACIA', 'MATERIAL'].includes(type)
    ) {
      return 'Medicamento';
    }

    if (this.isImagingStudy(item)) return 'RX';
    if (this.isConsultationItem(item)) return 'Consulta';

    if ([2].includes(typeId) || categoryId === 2 || type.includes('LAB')) return 'Laboratorio';
    if (['PROCEDIMIENTO', 'PROCEDIMIENTOS'].includes(type)) return 'Procedimiento';

    return 'Servicio';
  }
}
