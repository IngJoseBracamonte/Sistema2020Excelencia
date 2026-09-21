import { BasePricedItem, CatalogItem, isConsultationItem } from './priced-item.model';
import { TipoServicioEnum } from './tipo-servicio.enum';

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
});
