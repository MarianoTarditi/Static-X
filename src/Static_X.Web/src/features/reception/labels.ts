import type { BadgeTone } from '@/components/ui/Badge';
import { FeeStatus } from '@/components/ui/Badge';
import { addDays, BUSINESS_TIME_ZONE, daysBetween } from '@/lib/dates';
import { formatDate } from '@/lib/format';
import type { ReceptionHistoryItem, ReceptionReason } from './api';

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

/** Result column of the daily history: a fixed word per persisted reason (historical rules included). */
export function resultBadge(item: Pick<ReceptionHistoryItem, 'reason' | 'linkedPaymentId'>): { tone: BadgeTone; label: string } {
  if (item.linkedPaymentId !== null) return { tone: 'success', label: 'Pagó en la puerta' };
  switch (item.reason) {
    case 'PaidCoverage': return { tone: 'success', label: 'Entró' };
    case 'CoverageExpiringSoon': return { tone: 'warning', label: 'Entró con aviso' };
    case 'GracePeriod': return { tone: 'warning', label: 'Entró con gracia' };
    case 'AuthorizedException': return { tone: 'info', label: 'Excepción' };
    case 'DayPass': return { tone: 'info', label: 'Pase por día' };
    default: return { tone: 'danger', label: 'No entró' };
  }
}

const DETAIL: Record<ReceptionReason, string> = {
  PaidCoverage: 'Cuota al día',
  CoverageExpiringSoon: 'Cuota por vencer',
  CoverageExpired: 'Cuota vencida',
  NoPayment: 'Sin pagos registrados',
  CoverageNotStarted: 'La cuota todavía no empieza',
  InactiveStudent: 'Ficha inactiva',
  GracePeriod: 'Días de gracia, regla anterior',
  AuthorizedException: 'Excepción autorizada, regla anterior',
  DayPass: 'Pase por día, regla anterior',
};

/** Detail column of the daily history. */
export function resultDetail(item: Pick<ReceptionHistoryItem, 'reason' | 'linkedPaymentId'>): string {
  const base = DETAIL[item.reason];
  return item.linkedPaymentId !== null ? `${base}, pagó en el momento` : base;
}

export type CoverageTone = 'ok' | 'warn' | 'bad';

/** Pill and context line shared by the reception kiosk and the student pass ("Al día, 24 días"). */
export interface CoverageHeadline { tone: CoverageTone; title: string; detail: string; days: number | null; paidThrough?: string | null }

/**
 * Builds the cuota headline from the exclusive coverage end and today's business date, with the approved words:
 * Al día, Por vencer, Vencida and Sin pagos.
 */
export function coverageHeadline(status: FeeStatus, coverageEndExclusive: string | null, today: string): CoverageHeadline {
  if (status === FeeStatus.NoPayments || !coverageEndExclusive) {
    return { tone: 'bad', title: 'Sin pagos', detail: 'Todavía no hay pagos registrados.', days: null };
  }
  const paidThrough = addDays(coverageEndExclusive, -1);
  const remaining = daysBetween(today, coverageEndExclusive);
  if (status === FeeStatus.Expired || remaining <= 0) {
    const ago = daysBetween(paidThrough, today);
    return {
      tone: 'bad', title: ago > 0 ? `Vencida, hace ${plural(ago, 'día', 'días')}` : 'Vencida',
      detail: `Venció el ${formatDate(paidThrough)}.`, days: ago, paidThrough,
    };
  }
  if (status === FeeStatus.ExpiringSoon) {
    return { tone: 'warn', title: `Por vencer, ${plural(remaining, 'día', 'días')}`, detail: `Vence el ${formatDate(paidThrough)}.`, days: remaining, paidThrough };
  }
  return { tone: 'ok', title: `Al día, ${plural(remaining, 'día', 'días')}`, detail: `Cubierta hasta el ${formatDate(paidThrough)}.`, days: remaining, paidThrough };
}

/** Formats a timestamp's hour in Buenos Aires, matching the API's hourly report buckets. */
const businessHour = new Intl.DateTimeFormat('en-GB', { timeZone: BUSINESS_TIME_ZONE, hour: '2-digit', hourCycle: 'h23' });
export const currentBusinessHour = (now: Date = new Date()) => Number(businessHour.format(now));

export const kindLabel = (kind: 'Entry' | 'Exit') => (kind === 'Entry' ? 'Entrada' : 'Salida');
