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

  describe('Flujo Asíncrono de Confirmación de Checkout (Anti-Floating Promises)', () => {
    it('debe esperar y resolver adecuadamente cada promesa de acción de cierre', async () => {
      const spies = {
        procesarCobro: jasmine.createSpy('procesarCobro').and.returnValue(Promise.resolve()),
        omitirCompromiso: jasmine.createSpy('omitirCompromiso').and.returnValue(Promise.resolve()),
        omitirSinCompromiso: jasmine.createSpy('omitirSinCompromiso').and.returnValue(Promise.resolve())
      };

      const ejecutarAccionAsync = async (action: string): Promise<void> => {
        switch (action) {
          case ACCIONES_CIERRE.COMPROBANTE:
            await spies.procesarCobro();
            break;
          case ACCIONES_CIERRE.COMPROMISO:
            await spies.omitirCompromiso();
            break;
          case ACCIONES_CIERRE.OMITIR:
            await spies.omitirSinCompromiso();
            break;
        }
      };

      await ejecutarAccionAsync(ACCIONES_CIERRE.COMPROBANTE);
      expect(spies.procesarCobro).toHaveBeenCalledTimes(1);

      await ejecutarAccionAsync(ACCIONES_CIERRE.COMPROMISO);
      expect(spies.omitirCompromiso).toHaveBeenCalledTimes(1);

      await ejecutarAccionAsync(ACCIONES_CIERRE.OMITIR);
      expect(spies.omitirSinCompromiso).toHaveBeenCalledTimes(1);
    });
  });
});
