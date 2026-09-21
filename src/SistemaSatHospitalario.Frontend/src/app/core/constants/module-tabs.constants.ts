/**
 * Constantes estandarizadas para las pestañas de navegación de Auditoría.
 */
export const AUDITING_TABS = {
  CUENTAS: 'cuentas',
  ORDENES_DIRECTAS: 'ordenes-directas',
  CARGAS_ENFERMERIA: 'cargas-enfermeria'
} as const;

export type AuditingTabType = typeof AUDITING_TABS[keyof typeof AUDITING_TABS];

/**
 * Constantes estandarizadas para las pestañas de navegación de Hospitalización.
 */
export const HOSPITALIZACION_TABS = {
  CAMAS: 'camas',
  QUIROFANOS: 'quirofanos'
} as const;

export type HospitalizacionTabType = typeof HOSPITALIZACION_TABS[keyof typeof HOSPITALIZACION_TABS];
