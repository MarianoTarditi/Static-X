import { describe, expect, it } from 'vitest';
import { FeeStatus } from '@/components/ui/Badge';
import { deriveFeeStatus, feeContext, paidThroughFrom } from '@/features/payments/fees';
import { changeText, monthRanges, previousStretch } from '@/features/payments/periods';
import { addDays, businessToday, daysBetween, monthEnd, monthStart } from '@/lib/dates';
import { centsToPesosInput, formatMoney, pesosToCents } from '@/lib/format';

describe('ARS cents conversion', () => {
  it('parses typed pesos into exact integer cents', () => {
    expect(pesosToCents('42000')).toBe(4_200_000);
    expect(pesosToCents('42.000')).toBe(4_200_000);
    expect(pesosToCents('$ 42.000')).toBe(4_200_000);
    expect(pesosToCents('1.000,99')).toBe(100_099);
    expect(pesosToCents('1000,5')).toBe(100_050);
    expect(pesosToCents('0')).toBe(0);
  });

  it('rejects ambiguous or malformed amounts instead of guessing', () => {
    for (const bad of ['', 'abc', '42,000.00', '4.20', '42.0000', '-100', '1,234', '12.34.5']) expect(pesosToCents(bad)).toBeNull();
  });

  it('round-trips cents through the editable text', () => {
    for (const cents of [1, 99, 4_200_000, 100_099, 10_000_000_000]) expect(pesosToCents(centsToPesosInput(cents))).toBe(cents);
    expect(centsToPesosInput(4_200_000)).toBe('42.000');
    expect(centsToPesosInput(100_099)).toBe('1.000,99');
  });

  it('displays whole pesos without decimals', () => {
    expect(formatMoney(100_099)).toBe('$ 1.001');
    expect(formatMoney(-4_200_000)).toBe('−$ 42.000');
  });
});

describe('cuota state derivation (mirrors the API)', () => {
  const today = '2026-12-03';

  it('is Sin pagos without a valid payment', () => {
    expect(deriveFeeStatus(null, today)).toBe(FeeStatus.NoPayments);
  });

  it('is Vencida on and after the exclusive end', () => {
    expect(deriveFeeStatus('2026-12-03', today)).toBe(FeeStatus.Expired);
    expect(deriveFeeStatus('2026-11-28', today)).toBe(FeeStatus.Expired);
  });

  it('is Por vencer while the exclusive end is within today + 8 (0–7 days left)', () => {
    expect(deriveFeeStatus('2026-12-04', today)).toBe(FeeStatus.ExpiringSoon);
    expect(deriveFeeStatus('2026-12-11', today)).toBe(FeeStatus.ExpiringSoon);
  });

  it('is Al día after that window', () => {
    expect(deriveFeeStatus('2026-12-12', today)).toBe(FeeStatus.Current);
    expect(deriveFeeStatus('2027-01-02', today)).toBe(FeeStatus.Current);
  });

  it('describes the state in Spanish with inclusive dates', () => {
    expect(paidThroughFrom('2026-12-15')).toBe('2026-12-14');
    expect(feeContext(FeeStatus.Expired, '2026-11-28', today)).toBe('Venció el 28/11/2026, hace 5 días');
    expect(feeContext(FeeStatus.ExpiringSoon, '2026-12-03', today)).toBe('Vence hoy, 03/12/2026');
    expect(feeContext(FeeStatus.Current, '2026-12-27', today)).toBe('Cubierto hasta el 27/12/2026, quedan 24 días');
    expect(feeContext(FeeStatus.NoPayments, null, today)).toBe('Todavía no registró pagos');
  });
});

describe('business calendar', () => {
  it('uses the Buenos Aires date, not the device date', () => {
    expect(businessToday(new Date('2026-12-04T02:30:00Z'))).toBe('2026-12-03');
    expect(businessToday(new Date('2026-12-04T03:00:00Z'))).toBe('2026-12-04');
  });

  it('does calendar arithmetic on date-only values', () => {
    expect(addDays('2026-11-15', 30)).toBe('2026-12-15');
    expect(daysBetween('2026-12-03', '2027-01-02')).toBe(30);
    expect(monthStart('2026-03-31', -1)).toBe('2026-02-01');
    expect(monthEnd('2028-02-10')).toBe('2028-02-29');
  });

  it('compares the same stretch of the previous month', () => {
    expect(previousStretch('2026-12-03')).toEqual({ from: '2026-11-01', to: '2026-11-03' });
    expect(previousStretch('2026-03-31')).toEqual({ from: '2026-02-01', to: '2026-02-28' });
    expect(changeText(1_134_000_00, 1_067_800_00)?.text).toBe('6\u00a0% arriba del');
    expect(changeText(95_000, 100_000)).toEqual({ text: '5\u00a0% abajo del', delta: 'down' });
    expect(changeText(100_400, 100_000)?.text).toBe('igual que el');
    expect(changeText(100, 0)).toBeNull();
    expect(monthRanges('2026-12-03', 2)).toEqual([{ from: '2026-11-01', to: '2026-11-30' }, { from: '2026-12-01', to: '2026-12-03' }]);
  });
});
