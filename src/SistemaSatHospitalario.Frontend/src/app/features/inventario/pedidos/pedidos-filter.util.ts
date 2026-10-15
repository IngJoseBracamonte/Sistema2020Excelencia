import { PedidoInterSede, Sede } from '../../../core/services/multi-sede.service';

export interface PedidoFilterOptions {
  query?: string;
  selectedAreaIds?: string[];
  sedes?: Sede[];
  fechaDesde?: string;
  fechaHasta?: string;
}

export function filterPedidoInterSede(p: PedidoInterSede, options: PedidoFilterOptions): boolean {
  const query = (options.query || '').toLowerCase().trim();
  if (query) {
    const matchCorrelativo = (p.correlativo || '').toLowerCase().includes(query);
    const matchSede = (p.sedeSolicitanteNombre || '').toLowerCase().includes(query);
    const matchInsumo = p.detalles?.some(d => (d.insumoNombre || '').toLowerCase().includes(query));
    const matchEstado = (p.estado || '').toLowerCase().includes(query);
    if (!matchCorrelativo && !matchSede && !matchInsumo && !matchEstado) {
      return false;
    }
  }

  const selectedAreas = options.selectedAreaIds || [];
  if (selectedAreas.length > 0) {
    const matchArea = selectedAreas.some(sId => {
      if (p.sedeSolicitanteId === sId) return true;
      const s = (options.sedes || []).find(x => x.id === sId);
      return s && (p.sedeSolicitanteNombre || '').toLowerCase().includes(s.nombre.toLowerCase());
    });
    if (!matchArea) return false;
  }

  if (options.fechaDesde) {
    const fDesde = new Date(options.fechaDesde + 'T00:00:00');
    const pFecha = new Date(p.fechaCreacion);
    if (pFecha < fDesde) return false;
  }

  if (options.fechaHasta) {
    const fHasta = new Date(options.fechaHasta + 'T23:59:59');
    const pFecha = new Date(p.fechaCreacion);
    if (pFecha > fHasta) return false;
  }

  return true;
}

export function initPedidosMaps(list: PedidoInterSede[]): {
  cantMap: Record<string, Record<string, number>>;
  obsMap: Record<string, Record<string, string>>;
} {
  const cantMap: Record<string, Record<string, number>> = {};
  const obsMap: Record<string, Record<string, string>> = {};

  list.forEach(p => {
    cantMap[p.id] = {};
    obsMap[p.id] = {};
    p.detalles.forEach(d => {
      cantMap[p.id][d.id] = d.cantidadDespachada > 0 ? d.cantidadDespachada : d.cantidadSolicitada;
      obsMap[p.id][d.id] = d.observacionesSupervisor || '';
    });
  });

  return { cantMap, obsMap };
}
