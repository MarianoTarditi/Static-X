import { describe, expect, it } from 'vitest';
import { formatCount, formatDate, formatMillions, formatMoney, formatPercent, formatPhone, formatTime, initials, joinList, wholePercent } from '@/lib/format';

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
    expect(formatTime('2026-01-02T01:05:00Z')).toBe('22:05');
    expect(formatPhone('3415550142')).toBe('341 555-0142');
  });

  it('reads instants in Buenos Aires time regardless of the device zone', () => {
    // 02:30 UTC on Jan 2 is still Jan 1 in Buenos Aires (UTC−3).
    expect(formatTime('2026-01-02T02:30:00Z')).toBe('23:30');
    expect(formatDate('2026-01-02T02:30:00Z')).toBe('01/01/2026');
    expect(formatTime(new Date(Date.UTC(2026, 0, 1, 3, 0)))).toBe('00:00');
    expect(formatDate('2027-01-01T01:00:00Z', { short: true, now: new Date('2026-12-31T12:00:00Z') })).toBe('31/12');
    expect(formatTime('nope')).toBe('—');
  });

  it('keeps date-only business dates stable', () => {
    expect(formatDate('2026-01-01')).toBe('01/01/2026');
    expect(formatDate('2026-12-31')).toBe('31/12/2026');
  });

  it('formats whole percentages', () => {
    expect(wholePercent(5.04)).toBe('5\u00a0%');
    expect(wholePercent(0.4)).toBe('0\u00a0%');
    expect(wholePercent(2.5, true)).toBe('+3\u00a0%');
    expect(wholePercent(-3.2, true)).toBe('−3\u00a0%');
    expect(wholePercent(0, true)).toBe('0\u00a0%');
  });

  it('builds initials and Spanish lists', () => {
    expect(initials('Agustina Ríos')).toBe('AR');
    expect(initials('lucia.fernandez@gmail.com')).toBe('LF');
    expect(joinList(['efectivo', 'transferencia', 'tarjeta'])).toBe('efectivo, transferencia y tarjeta');
  });
});
