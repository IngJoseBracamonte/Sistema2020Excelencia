/**
 * Convierte un monto en Dólares (USD) a Bolívares (Bs.) según la tasa oficial del día.
 */
export function convertUsdToBs(usd: number | null | undefined, tasa: number | null | undefined): number {
  const sanitizedUsd = (usd !== null && usd !== undefined && Number.isFinite(usd)) ? usd : 0;
  const sanitizedTasa = (tasa !== null && tasa !== undefined && Number.isFinite(tasa) && tasa > 0) ? tasa : 1;
  return Number((sanitizedUsd * sanitizedTasa).toFixed(2));
}

/**
 * Convierte un monto en Bolívares (Bs.) a Dólares (USD) según la tasa oficial del día.
 */
export function convertBsToUsd(bs: number | null | undefined, tasa: number | null | undefined): number {
  const sanitizedBs = (bs !== null && bs !== undefined && Number.isFinite(bs)) ? bs : 0;
  const sanitizedTasa = (tasa !== null && tasa !== undefined && Number.isFinite(tasa) && tasa > 0) ? tasa : 1;
  return Number((sanitizedBs / sanitizedTasa).toFixed(2));
}

/**
 * Formatea un valor numérico a moneda Bolívares venezolanos (es-VE: 1.234,56).
 */
export function formatPriceBs(montoBs: number | null | undefined): string {
  const val = (montoBs !== null && montoBs !== undefined && Number.isFinite(montoBs)) ? montoBs : 0;
  return val.toLocaleString('es-VE', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
  });
}

/**
 * Formatea un valor numérico a formato USD (en-US: 1,234.56).
 */
export function formatPriceUsd(montoUsd: number | null | undefined): string {
  const val = (montoUsd !== null && montoUsd !== undefined && Number.isFinite(montoUsd)) ? montoUsd : 0;
  return val.toLocaleString('en-US', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2
  });
}

/**
 * Resuelve el precio en Bs de un ítem priorizando su precio en USD convertido a la tasa actual.
 */
export function resolveItemPriceBs(
  item: { precioUsd?: number; PrecioUsd?: number; precioBs?: number; PrecioBs?: number; precio?: number } | null | undefined,
  tasa: number
): string {
  if (!item) return '0,00';
  const usd = item.precioUsd ?? item.PrecioUsd ?? 0;
  const rawBs = usd > 0 ? convertUsdToBs(usd, tasa) : (item.precioBs ?? item.PrecioBs ?? item.precio ?? 0);
  return formatPriceBs(rawBs);
}

/**
 * Resuelve el precio en USD a string con número fijo de decimales.
 */
export function resolveItemPriceUsd(
  item: { precioUsd?: number; PrecioUsd?: number } | null | undefined,
  decimals: number = 2
): string {
  if (!item) return (0).toFixed(decimals);
  const usd = item.precioUsd ?? item.PrecioUsd ?? 0;
  return Number.isFinite(usd) ? usd.toFixed(decimals) : (0).toFixed(decimals);
}

/**
 * Sanitiza y parsea un valor numérico tolerante a comas o puntos decimales.
 */
export function parseNumeric(value: any, defaultValue: number = 0): number {
  if (value === null || value === undefined) return defaultValue;
  if (typeof value === 'number') return Number.isNaN(value) ? defaultValue : value;
  const str = String(value).trim().replace(',', '.');
  const parsed = Number.parseFloat(str);
  return Number.isNaN(parsed) ? defaultValue : parsed;
}
