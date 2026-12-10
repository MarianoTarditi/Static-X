import { describe, expect, it } from 'vitest';
import { formatCount, formatDate, formatMillions, formatMoney, formatPercent, formatPhone, formatTime, initials, joinList } from '@/lib/format';

describe('formatters (es-AR)', () => {
  it('formats ARS amounts from cents without decimals', () => {
    expect(formatMoney(4_200_000)).toBe('$ 42.000');
    expect(formatMoney(0)).toBe('$ 0');
    expect(formatMoney(123_456_789)).toBe('$ 1.234.568');
  });

  it('formats counts, millions and percentages', () => {
    expect(formatCount(1248)).toBe('1.248');
    expect(formatMillions(8_040_000)).toBe('8,04 M');
    expect(formatPercent(6.2)).toBe('6,2 %');
    expect(formatPercent(-6.2)).toBe('−6,2 %');
  });

  it('formats dates as DD/MM/AAAA and DD/MM within the current year', () => {
    const now = new Date(2026, 11, 9);
    expect(formatDate('2026-12-03')).toBe('03/12/2026');
    expect(formatDate('2026-12-05', { short: true, now })).toBe('05/12');
    expect(formatDate('2025-12-05', { short: true, now })).toBe('05/12/2025');
    expect(formatDate('not a date')).toBe('—');
  });

  it('formats 24-hour times and phone numbers', () => {
    expect(formatTime(new Date(2026, 0, 1, 22, 5))).toBe('22:05');
    expect(formatPhone('3415550142')).toBe('341 555-0142');
  });

  it('builds initials and Spanish lists', () => {
    expect(initials('Agustina Ríos')).toBe('AR');
    expect(initials('lucia.fernandez@gmail.com')).toBe('LF');
    expect(joinList(['efectivo', 'transferencia', 'tarjeta'])).toBe('efectivo, transferencia y tarjeta');
  });
});
