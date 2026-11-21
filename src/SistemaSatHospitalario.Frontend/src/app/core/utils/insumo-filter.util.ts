import { Insumo } from '../models/inventory.model';

/**
 * Función universal para filtrado dinámico de insumos por nombre, código y principios activos.
 * Utilizada en Catálogo, Compras y Descarte.
 */
export function filterInsumo(item: Insumo, rawTerm: string): boolean {
  if (!rawTerm) return true;
  const term = rawTerm.toLowerCase().trim();
  if (term.length === 0) return true;

  const nombreMatches = (item.nombre || '').toLowerCase().includes(term);
  const codigoMatches = (item.codigo || '').toLowerCase().includes(term);
  const servicioCodigoMatches = (item.servicioClinicoCodigo || '').toLowerCase().includes(term);
  const categoriaMatches = (item.categoria || '').toLowerCase().includes(term);
  const paMatches = item.principiosActivos?.some(pa => (pa.nombre || '').toLowerCase().includes(term)) ?? false;

  return nombreMatches || codigoMatches || servicioCodigoMatches || categoriaMatches || paMatches;
}
