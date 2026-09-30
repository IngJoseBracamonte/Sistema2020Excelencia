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
export function esServicioInforme(s: { tipoServicioId?: number; esServicioInforme?: boolean; codigo?: string; descripcion?: string }): boolean {
  if (!s) return false;
  return !!s.esServicioInforme ||
    s.tipoServicioId === TipoServicioEnum.Informe ||
    s.codigo === 'S006' ||
    (s.descripcion ? s.descripcion.toUpperCase().includes('INFORME') : false);
}

/**
 * Regla de Negocio: En ingresos ambulatorios/particulares, ningún servicio se repite
 * EXCEPTO el Informe Médico Especializado (que debe poder cargarse una vez por cada estudio técnico).
 */
export function permiteRepeticionEnCarrito(s: { tipoServicioId?: number; esServicioInforme?: boolean; codigo?: string; descripcion?: string }): boolean {
  return esServicioInforme(s);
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
 */
export function resolverDetallesInformeServicio(
  s: ServicioInformeResoluble,
  medicoSeleccionadoId?: string | null
): { isImaging: boolean; reqInforme: boolean | undefined; interprete: string | undefined } {
  const isImaging = esEstudioTecnico(s.tipoServicioId, s.servicioInformeId);
  const esInforme = s.tipoServicioId === TipoServicioEnum.Informe || !!s.esServicioInforme;

  let reqInforme = s.requiereInforme;
  if (reqInforme === undefined && (isImaging || s.servicioInformeId || esInforme)) {
    reqInforme = true;
  }

  let interprete = s.medicoInterpreteId;
  if (!interprete && esInforme && medicoSeleccionadoId) {
    interprete = medicoSeleccionadoId;
  }

  return { isImaging, reqInforme, interprete };
}
