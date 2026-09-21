import { AUDITING_TABS, HOSPITALIZACION_TABS } from './module-tabs.constants';

describe('Module Tabs Constants (TDD First)', () => {
  it('debe definir las pestañas del módulo de auditoría', () => {
    expect(AUDITING_TABS.CUENTAS).toBe('cuentas');
    expect(AUDITING_TABS.ORDENES_DIRECTAS).toBe('ordenes-directas');
    expect(AUDITING_TABS.CARGAS_ENFERMERIA).toBe('cargas-enfermeria');
  });

  it('debe definir las pestañas del módulo de hospitalización', () => {
    expect(HOSPITALIZACION_TABS.CAMAS).toBe('camas');
    expect(HOSPITALIZACION_TABS.QUIROFANOS).toBe('quirofanos');
  });
});
