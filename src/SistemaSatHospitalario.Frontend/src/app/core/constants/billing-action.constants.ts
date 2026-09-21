/**
 * Constantes estandarizadas de Acciones de Cierre de Facturación
 * Centraliza las operaciones posibles en el combobox de cobro/cierre financiero.
 */
export const ACCIONES_CIERRE = {
  COMPROBANTE: 'comprobante',
  COMPROMISO: 'compromiso',
  OMITIR: 'omitir'
} as const;

export type AccionCierreType = typeof ACCIONES_CIERRE[keyof typeof ACCIONES_CIERRE];
