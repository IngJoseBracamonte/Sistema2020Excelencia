export const DIAS_SEMANA = [
  'Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado'
] as const;

/**
 * Obtiene el índice de día de la semana (0 = Domingo, ..., 6 = Sábado)
 * asegurando hora local sin desfasaje UTC.
 */
export function getDayFromDate(dateStr: string | null | undefined): number {
  if (!dateStr) return 0;
  const d = new Date(dateStr + 'T00:00:00');
  return Number.isNaN(d.getTime()) ? 0 : d.getDay();
}

/**
 * Retorna el nombre en español latinoamericano del día de la semana.
 */
export function getDayName(day: number): string {
  return DIAS_SEMANA[day] || '';
}

/**
 * Genera el rango legible de horario (ej: "08:00 - 08:30") a partir de una hora ISO o "HH:mm".
 */
export function formatHoraRango(hora: string | null | undefined, duracionMinutos: number = 30): string {
  if (!hora) return '--:--';

  let timePart = hora.trim();
  if (timePart.includes('T')) {
    timePart = timePart.split('T')[1].substring(0, 5);
  } else if (timePart.length > 5 && timePart.includes(':')) {
    timePart = timePart.substring(0, 5);
  }

  if (!timePart.includes(':')) return timePart;

  const [h, m] = timePart.split(':').map(Number);
  if (Number.isNaN(h) || Number.isNaN(m)) return timePart;

  const totalMinutes = h * 60 + m + duracionMinutos;
  const endH = Math.floor(totalMinutes / 60) % 24;
  const endM = totalMinutes % 60;

  const endStr = `${String(endH).padStart(2, '0')}:${String(endM).padStart(2, '0')}`;
  return `${timePart} - ${endStr}`;
}

/**
 * Normaliza una fecha y hora al formato ISO local "YYYY-MM-DDTHH:mm:ss"
 * garantizando cero desfase por zona horaria o UTC en navegadores.
 */
export function normalizarFechaHoraLocal(hora: string | Date | null | undefined): string {
  if (!hora) return '';
  if (typeof hora === 'string' && (hora.includes('T') || hora.includes(' '))) {
    const separator = hora.includes('T') ? 'T' : ' ';
    const [datePart, timeRaw] = hora.split(separator);
    const timePart = timeRaw.substring(0, 5);
    return `${datePart}T${timePart}:00`;
  }
  const d = typeof hora === 'string' ? new Date(hora) : hora;
  if (Number.isNaN(d.getTime())) return '';
  const y = d.getFullYear();
  const m = String(d.getMonth() + 1).padStart(2, '0');
  const dia = String(d.getDate()).padStart(2, '0');
  const hh = String(d.getHours()).padStart(2, '0');
  const mm = String(d.getMinutes()).padStart(2, '0');
  return `${y}-${m}-${dia}T${hh}:${mm}:00`;
}
