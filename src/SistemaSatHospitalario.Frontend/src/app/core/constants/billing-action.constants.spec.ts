import { ACCIONES_CIERRE } from './billing-action.constants';

describe('Billing Action Constants (TDD First)', () => {
  it('debe definir las tres acciones de cierre de facturación estándar', () => {
    expect(ACCIONES_CIERRE.COMPROBANTE).toBe('comprobante');
    expect(ACCIONES_CIERRE.COMPROMISO).toBe('compromiso');
    expect(ACCIONES_CIERRE.OMITIR).toBe('omitir');
  });

  it('debe contener únicamente valores inmutables predefinidos', () => {
    const keys = Object.keys(ACCIONES_CIERRE);
    expect(keys).toEqual(['COMPROBANTE', 'COMPROMISO', 'OMITIR']);
  });
});
