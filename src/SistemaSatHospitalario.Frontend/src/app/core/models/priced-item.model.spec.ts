import { BasePricedItem, CatalogItem, isConsultationItem } from './priced-item.model';
import { TipoServicioEnum } from './tipo-servicio.enum';
import { formatAndSanitizeCatalogItem } from '../../features/admin/catalog/models/catalog-edit.models';

describe('PricedItem Model & isConsultationItem (TDD First)', () => {
  it('debe clasificar como consulta cuando es instancia de BasePricedItem/CatalogItem con tipoServicioId Medico', () => {
    const item = new CatalogItem({
      id: 'S001',
      codigo: 'MED-01',
      descripcion: 'Consulta Médica General',
      precioUsd: 20,
      tipoServicioId: TipoServicioEnum.Medico,
      categoryId: 1
    });

    expect(item.isConsultation).toBe(true);
    expect(isConsultationItem(item)).toBe(true);
  });

  it('debe clasificar como consulta usando isConsultationItem para objetos planos DTO con categoryId o tipoServicioId', () => {
    const dto1 = { tipoServicioId: 1 };
    const dto2 = { categoryId: 1 };
    const dto3 = { TipoServicioId: 1 };

    expect(isConsultationItem(dto1)).toBe(true);
    expect(isConsultationItem(dto2)).toBe(true);
    expect(isConsultationItem(dto3)).toBe(true);
  });

  it('debe clasificar como consulta si tiene asignación de médico o especialidad sin requerir inventario', () => {
    const dtoConMedico = {
      descripcion: 'Atención Especializada',
      medicoId: 'DOC-123',
      honorarioBase: 30
    };

    expect(isConsultationItem(dtoConMedico)).toBe(true);
  });

  it('NO debe clasificar como consulta si es Insumo, Farmacia o requiere inventario', () => {
    const insumoDto = {
      tipoServicioId: TipoServicioEnum.Insumo,
      requiereInventario: true,
      descripcion: 'Jeringa 10ml'
    };

    const labDto = {
      tipoServicioId: TipoServicioEnum.Laboratorio,
      categoryId: 2,
      descripcion: 'Hematología Completa'
    };

    expect(isConsultationItem(insumoDto)).toBe(false);
    expect(isConsultationItem(labDto)).toBe(false);
  });

  it('debe retornar false si el item es nulo o indefinido', () => {
    expect(isConsultationItem(null)).toBe(false);
    expect(isConsultationItem(undefined)).toBe(false);
  });

  it('no debe producir recursión infinita (Maximum call stack size exceeded) al instanciar CatalogItem sin honorarioUsd', () => {
    expect(() => {
      const item = new CatalogItem({
        id: '123',
        codigo: 'MED-TEST',
        descripcion: 'Servicio Prueba',
        precioUsd: 15,
        tipo: 'SERVICIO',
        honorarioBase: 5
      });
      expect(item.id).toBe('123');
      expect(item.isConsultation).toBe(false);
    }).not.toThrow();
  });

  it('debe instanciar múltiples CatalogItems mapeados desde un catálogo unificado sin errores de stack', () => {
    const rawItems = [
      { id: '1', codigo: 'S1', descripcion: 'Consulta General', tipoServicioId: TipoServicioEnum.Medico, categoryId: 1, precioUsd: 25 },
      { id: '2', codigo: 'S2', descripcion: 'Insumo Gasa', tipoServicioId: TipoServicioEnum.Insumo, requiereInventario: true, precioUsd: 2 },
      { id: '3', codigo: 'S3', descripcion: 'Perfil 20', tipoServicioId: TipoServicioEnum.Laboratorio, categoryId: 2, precioUsd: 35 }
    ];

    expect(() => {
      const catalog = rawItems.map(raw => new CatalogItem(raw));
      expect(catalog).toHaveSize(3);
      expect(catalog[0].isConsultation).toBe(true);
      expect(catalog[1].isConsultation).toBe(false);
      expect(catalog[2].isConsultation).toBe(false);
    }).not.toThrow();
  });

  it('debe preservar precioUsd = 20 y honorarioBase = 20 en consultas sin sumarlos al instanciar desde DTO de catálogo', () => {
    const dto = {
      id: 'cons-20',
      codigo: 'CONS-001',
      descripcion: 'CONSULTA MEDICA',
      tipo: 'CONSULTA',
      tipoServicioId: TipoServicioEnum.Medico,
      categoryId: 1,
      precioUsd: 20,
      honorarioBase: 20
    };

    const item = new CatalogItem(dto);
    expect(item.precioUsd).toBe(20);
    expect(item.honorarioBase).toBe(20);
    expect(item.honorarioUsd).toBe(20);

    // Simular reapertura y guardado en editor de catálogo (BaseCatalogEditComponent.populateForm + formatAndSanitizeCatalogItem)
    const precioCargado = item.precioBaseUsd ?? item.precioUsd ?? 0;
    const honorarioCargado = item.honorarioBase || 0;
    const sanitized = formatAndSanitizeCatalogItem({
      nombre: item.descripcion,
      codigo: item.codigo,
      precioBaseUsd: precioCargado,
      honorarioBase: honorarioCargado,
      tipo: 'CONSULTA',
      activo: true
    }, 'CONSULTA');

    expect(sanitized.precioUsd).toBe(20);
    expect(sanitized.honorarioBase).toBe(20);
  });
});
