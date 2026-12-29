import { CatalogItemClassifier } from './catalog-item-classifier';

describe('CatalogItemClassifier', () => {
  it('clasifica un servicio base con BOM como combo y nunca como consulta, incluso con TipoServicioId 1', () => {
    const item = {
      tipo: 'SERVICIO',
      editorType: 'SERVICIO',
      tipoServicioId: 1,
      categoryId: 0,
      recetaInsumos: [{ insumoId: 'ins-1', cantidad: 2 }]
    };

    expect(CatalogItemClassifier.isBomCombo(item)).toBeTrue();
    expect(CatalogItemClassifier.isConsultationItem(item)).toBeFalse();
    expect(CatalogItemClassifier.classifyCatalogItem(item)).toBe('Servicio');
  });

  it('reconoce BOM en los nombres legacy del DTO', () => {
    const item = {
      Tipo: 'SERVICIO',
      TipoServicioId: 1,
      CategoryId: 0,
      RequiereInventario: true,
      InsumosReceta: [{ InsumoId: 'ins-1', Cantidad: 1 }]
    };

    expect(CatalogItemClassifier.isBomCombo(item)).toBeTrue();
    expect(CatalogItemClassifier.isConsultationItem(item)).toBeFalse();
  });

  it('mantiene una consulta canónica sin BOM ni inventario', () => {
    expect(CatalogItemClassifier.isConsultationItem({
      tipo: 'CONSULTA',
      tipoServicioId: 1,
      categoryId: 1,
      recetaInsumos: [],
      requiereInventario: false
    })).toBeTrue();
  });

  it('no transforma un procedimiento o cirugía con id médico en consulta', () => {
    for (const tipo of ['PROCEDIMIENTO', 'CIRUGIA', 'SERVICIO', 'HOSPITALARIO']) {
      expect(CatalogItemClassifier.isConsultationItem({
        tipo,
        editorType: tipo,
        tipoServicioId: 1,
        categoryId: 0,
        requiereInventario: false
      })).toBeFalse();
    }
  });

  it('no clasifica un insumo inventariable como consulta', () => {
    expect(CatalogItemClassifier.classifyCatalogItem({
      tipo: 'MEDICAMENTO',
      tipoServicioId: 5,
      categoryId: 4,
      requiereInventario: true
    })).toBe('Medicamento');
  });

  it('no clasifica TipoServicioId 5 como consulta aunque el flag de inventario esté desactivado', () => {
    const item = {
      tipo: 'SERVICIO',
      tipoServicioId: 5,
      categoryId: 0,
      requiereInventario: false
    };

    expect(CatalogItemClassifier.isConsultationItem(item)).toBeFalse();
    expect(CatalogItemClassifier.classifyCatalogItem(item)).toBe('Medicamento');
  });

  it('no confunde la receta interna de un insumo directo con un combo BOM', () => {
    const inventoryItem = {
      tipo: 'MEDICAMENTO',
      tipoServicioId: 5,
      categoryId: 4,
      requiereInventario: true,
      esComboBom: false,
      recetaInsumos: [{ insumoId: 'ins-1', cantidad: 1 }]
    };

    expect(CatalogItemClassifier.isBomCombo(inventoryItem)).toBeFalse();
    expect(CatalogItemClassifier.isConsultationItem(inventoryItem)).toBeFalse();
    expect(CatalogItemClassifier.classifyCatalogItem(inventoryItem)).toBe('Medicamento');
  });
});
