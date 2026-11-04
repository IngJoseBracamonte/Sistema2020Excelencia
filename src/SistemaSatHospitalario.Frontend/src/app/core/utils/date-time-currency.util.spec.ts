import { getDayFromDate, getDayName, formatHoraRango, normalizarFechaHoraLocal } from './date-time.util';
import { convertUsdToBs, formatPriceBs, formatPriceUsd, resolveItemPriceBs, resolveItemPriceUsd } from './currency.util';

describe('DateTime & Currency Utils (TDD First)', () => {
  describe('DateTime Utils', () => {
    it('debe obtener el día de la semana correcto desde dateStr YYYY-MM-DD', () => {
      // 2026-09-20 es Domingo (0), 2026-09-21 es Lunes (1)
      expect(getDayFromDate('2026-09-20')).toBe(0);
      expect(getDayFromDate('2026-09-21')).toBe(1);
    });

    it('debe retornar el nombre del día en español latinoamericano', () => {
      expect(getDayName(0)).toBe('Domingo');
      expect(getDayName(1)).toBe('Lunes');
      expect(getDayName(5)).toBe('Viernes');
      expect(getDayName(6)).toBe('Sábado');
    });

    it('debe formatear rango horario de 30 minutos a partir de string de hora estándar o ISO', () => {
      expect(formatHoraRango('08:00')).toBe('08:00 - 08:30');
      expect(formatHoraRango('08:30')).toBe('08:30 - 09:00');
      expect(formatHoraRango('08:00:00')).toBe('08:00 - 08:30');
      expect(formatHoraRango('2026-09-20T10:15:00')).toBe('10:15 - 10:45');
      expect(formatHoraRango('2026-11-02T08:00:00.000Z')).toBe('08:00 - 08:30');
      expect(formatHoraRango('')).toBe('--:--');
    });

    it('debe normalizar fecha y hora local en formato ISO YYYY-MM-DDTHH:mm:00 sin desfase UTC', () => {
      expect(normalizarFechaHoraLocal('2026-11-02T08:30:00')).toBe('2026-11-02T08:30:00');
      expect(normalizarFechaHoraLocal('2026-11-02 08:30:00')).toBe('2026-11-02T08:30:00');
      expect(normalizarFechaHoraLocal('2026-11-02T08:30')).toBe('2026-11-02T08:30:00');
      expect(normalizarFechaHoraLocal(null)).toBe('');
    });
  });

  describe('Currency Utils', () => {
    it('debe convertir USD a Bs multiplicando por la tasa del día con 2 decimales', () => {
      expect(convertUsdToBs(10, 36.5)).toBe(365);
      expect(convertUsdToBs(12.5, 36.5)).toBe(456.25);
    });

    it('debe formatear números a formato de moneda venezolana (es-VE) y estadounidense (en-US)', () => {
      const formattedBs = formatPriceBs(1234.56);
      expect(formattedBs).toContain('1.234,56');

      const formattedUsd = formatPriceUsd(1234.56);
      expect(formattedUsd).toContain('1,234.56');
    });

    it('debe resolver el precio en Bs de un ítem con prioridad a precioUsd * tasa', () => {
      const itemWithUsd = { precioUsd: 10, precio: 100 };
      expect(resolveItemPriceBs(itemWithUsd, 36.5)).toContain('365,00');

      const legacyItem = { precio: 50 };
      expect(resolveItemPriceBs(legacyItem, 36.5)).toContain('50,00');
    });

    it('debe resolver el precio en USD de un ítem a string con 2 decimales', () => {
      const item = { precioUsd: 15.5 };
      expect(resolveItemPriceUsd(item)).toBe('15.50');
    });
  });
});
