import { TipoServicioEnum } from '../models/tipo-servicio.enum';

/**
 * Determina si el servicio corresponde a un estudio técnico de imagenología (RX o TOMO)
 * que amerita informe técnico/desacoplado.
 * ECO y demás procedimientos médicos están excluidos (TipoServicioEnum.Medico = 1).
 */
export function esEstudioTecnico(tipoServicioId?: number, servicioInformeId?: string): boolean {
  if (servicioInformeId) return true;
  return tipoServicioId === TipoServicioEnum.RX || tipoServicioId === TipoServicioEnum.Tomo;
}

/**
 * Identifica si un servicio es el informe médico especializado/técnico.
 */
export function esServicioInforme(s: { tipoServicioId?: number; esServicioInforme?: boolean; tipo?: string; codigo?: string; descripcion?: string }): boolean {
  if (!s) return false;
  return !!s.esServicioInforme ||
    s.tipoServicioId === TipoServicioEnum.Informe ||
    (s.tipo ? s.tipo.toUpperCase() === 'INFORME' : false) ||
    s.codigo === 'S006' ||
    (s.descripcion ? s.descripcion.toUpperCase().includes('INFORME') : false);
}

/**
 * Regla de Negocio: En ingresos ambulatorios/particulares, ningún servicio se repite
 * EXCEPTO el Informe Médico Especializado (que debe poder cargarse una vez por cada estudio técnico).
 */
export function permiteRepeticionEnCarrito(s: { tipoServicioId?: number; esServicioInforme?: boolean; tipo?: string; codigo?: string; descripcion?: string }): boolean {
  return esServicioInforme(s);
}

/**
 * Cuenta cuántos servicios clasificados como Informe Médico Especializado existen en el conjunto.
 */
export function contarInformesEnCuenta(items?: Array<{ tipoServicioId?: number; esServicioInforme?: boolean; tipo?: string; codigo?: string; descripcion?: string }>): number {
  if (!items || items.length === 0) return 0;
  return items.filter(it => esServicioInforme(it)).length;
}

/**
 * Verifica si en un conjunto de servicios existe al menos uno clasificado como Informe Médico Especializado.
 */
export function hayInformeEnCuenta(items?: Array<{ tipoServicioId?: number; esServicioInforme?: boolean; tipo?: string; codigo?: string; descripcion?: string }>): boolean {
  return contarInformesEnCuenta(items) > 0;
}

/**
 * Verifica si existe algún Informe Médico Especializado libre (no vinculado aún a otro estudio técnico en la cuenta).
 */
export function hayInformeSinAsignarEnCuenta(
  items?: Array<{ tipoServicioId?: number; servicioInformeId?: string; esServicioInforme?: boolean; requiereInforme?: boolean; tipo?: string; codigo?: string; descripcion?: string }>
): boolean {
  if (!items || items.length === 0) return false;
  const informes = contarInformesEnCuenta(items);
  if (informes === 0) return false;
  const estudiosAsignados = items.filter(
    it => !esServicioInforme(it) && esEstudioTecnico(it.tipoServicioId, it.servicioInformeId) && it.requiereInforme === true
  ).length;
  return informes > estudiosAsignados;
}

export interface ServicioInformeResoluble {
  tipoServicioId?: number;
  servicioInformeId?: string;
  esServicioInforme?: boolean;
  requiereInforme?: boolean;
  medicoInterpreteId?: string;
}

/**
 * Resuelve los flags y parámetros de informe según la clasificación relacional TipoServicioEnum.
 * Regla Clínica: Los estudios de imagenología (RX/Tomo) SOLO requieren informe si se ingresa el Informe Médico Especializado a la cuenta.
 */
export function resolverDetallesInformeServicio(
  s: ServicioInformeResoluble,
  medicoSeleccionadoId?: string | null,
  tieneInformeEnCuenta: boolean = false
): { isImaging: boolean; reqInforme: boolean | undefined; interprete: string | undefined } {
  const isImaging = esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
  const esInforme = s.tipoServicioId === TipoServicioEnum.Informe || !!s.esServicioInforme;

  let reqInforme = s.requiereInforme;
  if (reqInforme === undefined) {
    if (esInforme) {
      reqInforme = true;
    } else if (isImaging) {
      reqInforme = tieneInformeEnCuenta;
    }
  }

  let interprete = s.medicoInterpreteId;
  if (!interprete && esInforme && medicoSeleccionadoId) {
    interprete = medicoSeleccionadoId;
  }

  return { isImaging, reqInforme, interprete };
}
