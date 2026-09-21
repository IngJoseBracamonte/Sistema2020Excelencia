/**
 * Constantes estandarizadas de Tipos de Ingreso Clínico
 * Alineadas 1:1 con EstadoConstants de .NET (SistemaSatHospitalario.Core.Domain)
 */
export const TIPO_INGRESO = {
  EMERGENCIA: 'Emergencia',
  HOSPITALIZACION: 'Hospitalizacion',
  UCI: 'UCI',
  ENFERMERIA: 'Enfermeria',
  PARTICULAR: 'Particular',
  SEGURO: 'Seguro'
} as const;

export type TipoIngresoType = typeof TIPO_INGRESO[keyof typeof TIPO_INGRESO];

/**
 * Función utilitaria pura para normalización defensiva de TipoIngreso (ignora mayúsculas, minúsculas y tildes).
 */
export function normalizeTipoIngreso(tipo: string | null | undefined): string {
  if (!tipo) return '';
  return tipo
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim()
    .toLowerCase();
}

// 1. Constantes normalizadas una sola vez como referencias inmutables (DRY)
const NORM_HOSPITALIZACION = normalizeTipoIngreso(TIPO_INGRESO.HOSPITALIZACION);
const NORM_EMERGENCIA = normalizeTipoIngreso(TIPO_INGRESO.EMERGENCIA);
const NORM_UCI = normalizeTipoIngreso(TIPO_INGRESO.UCI);
const NORM_ENFERMERIA = normalizeTipoIngreso(TIPO_INGRESO.ENFERMERIA);

// 2. ÚNICA lista de tipos acumulativos de atención clínica continua
const TIPOS_ACUMULATIVOS = new Set<string>([
  NORM_HOSPITALIZACION,
  NORM_EMERGENCIA,
  NORM_UCI,
  NORM_ENFERMERIA
]);

/**
 * Determina si el tipo de ingreso es acumulativo (Hospitalización, Emergencia, UCI, Enfermería).
 * En ingresos acumulativos se permite la carga iterativa y repetida de insumos/servicios clínicos.
 */
export function esTipoIngresoAcumulativo(tipo: string | null | undefined): boolean {
  const norm = normalizeTipoIngreso(tipo);
  return norm ? TIPOS_ACUMULATIVOS.has(norm) : false;
}

/**
 * Verifica si dos tipos de ingreso coinciden o son equivalentes en vistas clínicas (Enfermería = Hospitalización).
 */
export function matchTipoIngreso(tipo: string | null | undefined, target: string | null | undefined): boolean {
  const normTipo = normalizeTipoIngreso(tipo);
  const normTarget = normalizeTipoIngreso(target);
  if (!normTipo || !normTarget) return false;

  if (normTarget === NORM_HOSPITALIZACION && normTipo === NORM_ENFERMERIA) {
    return true;
  }
  return normTipo === normTarget;
}
