import { CLASIFICACION_AREA_IDS } from './clasificacion-area.constants';

describe('Clasificacion Area Constants (TDD First)', () => {
  it('debe contener los GUIDs canónicos alineados 1:1 con SeedConstants del backend', () => {
    expect(CLASIFICACION_AREA_IDS.CAMA).toBe('60000000-0000-0000-0000-000000000001');
    expect(CLASIFICACION_AREA_IDS.QUIROFANO).toBe('60000000-0000-0000-0000-000000000002');
    expect(CLASIFICACION_AREA_IDS.SALA_PARTO).toBe('60000000-0000-0000-0000-000000000003');
  });

  it('debe contener las clasificaciones quirúrgicas correspondientes', () => {
    expect(CLASIFICACION_AREA_IDS.AREAS_QUIRURGICAS).toContain(CLASIFICACION_AREA_IDS.QUIROFANO);
    expect(CLASIFICACION_AREA_IDS.AREAS_QUIRURGICAS).toContain(CLASIFICACION_AREA_IDS.SALA_PARTO);
    expect((CLASIFICACION_AREA_IDS.AREAS_QUIRURGICAS as readonly string[])).not.toContain(CLASIFICACION_AREA_IDS.CAMA);
  });
});
