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
