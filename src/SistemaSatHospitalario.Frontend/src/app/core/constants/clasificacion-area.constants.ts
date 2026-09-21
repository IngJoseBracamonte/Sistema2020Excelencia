/**
 * Constantes estandarizadas de Clasificación de Área Clínica (Camas, Quirófanos, Salas de Parto).
 * Alineadas 1:1 con SeedConstants.cs (SistemaSatHospitalario.Core.Domain.Constants).
 */
export const CLASIFICACION_AREA_IDS = {
  CAMA: '60000000-0000-0000-0000-000000000001',
  QUIROFANO: '60000000-0000-0000-0000-000000000002',
  SALA_PARTO: '60000000-0000-0000-0000-000000000003',
  AREAS_QUIRURGICAS: [
    '60000000-0000-0000-0000-000000000002', // Quirófano
    '60000000-0000-0000-0000-000000000003'  // Sala de Parto
  ] as const
} as const;

export type ClasificacionAreaIdType = typeof CLASIFICACION_AREA_IDS[keyof Omit<typeof CLASIFICACION_AREA_IDS, 'AREAS_QUIRURGICAS'>];
