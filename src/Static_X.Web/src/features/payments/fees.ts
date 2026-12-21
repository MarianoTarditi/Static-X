import { FeeStatus } from '@/components/ui/Badge';
import type { IconName } from '@/components/ui/Icon';
import { addDays, daysBetween } from '@/lib/dates';
import { formatDate } from '@/lib/format';

/**
 * PaymentMethod values as serialized by the API (machine contract): Cash=1, Transfer=2, Card=3.
 * Card is retired: it is only read from historical ledger rows and never offered for new payments.
 */
export const PaymentMethod = { Cash: 1, Transfer: 2, Card: 3 } as const;
export type PaymentMethod = (typeof PaymentMethod)[keyof typeof PaymentMethod];
/** Methods accepted for new payments, filters and breakdowns. */
export const PAYMENT_METHODS: PaymentMethod[] = [PaymentMethod.Cash, PaymentMethod.Transfer];

export const isPaymentMethod = (value: unknown): value is PaymentMethod => value === 1 || value === 2 || value === 3;
export const isFeeStatus = (value: unknown): value is FeeStatus => value === 0 || value === 1 || value === 2 || value === 3;

const METHOD: Record<PaymentMethod, { label: string; icon: IconName; hint: string }> = {
  [PaymentMethod.Cash]: { label: 'Efectivo', icon: 'cash', hint: 'En recepción' },
  [PaymentMethod.Transfer]: { label: 'Transferencia', icon: 'transfer', hint: 'Alias o CBU' },
  [PaymentMethod.Card]: { label: 'Tarjeta (histórico)', icon: 'card', hint: 'Ya no se acepta' },
};
/** Neutral fallback so an unexpected or legacy value never breaks a screen. */
const UNKNOWN_METHOD = { label: 'Otro medio', icon: 'card' as IconName, hint: '' };
const methodInfo = (method: PaymentMethod) => METHOD[method] ?? UNKNOWN_METHOD;

export const methodLabel = (method: PaymentMethod) => methodInfo(method).label;
export const methodIcon = (method: PaymentMethod) => methodInfo(method).icon;
export const methodHint = (method: PaymentMethod) => methodInfo(method).hint;

/** Last day of the ExpiringSoon window: the API marks 0–7 remaining days (exclusive end up to today + 8). */
const EXPIRING_WINDOW_DAYS = 8;

/**
 * Derives the cuota state from the latest valid payment's exclusive coverage end, mirroring the API rules:
 * no valid payment → Sin pagos; today on/after the end → Vencida; end within today + 8 → Por vencer; otherwise Al día.
 */
export function deriveFeeStatus(coverageEndExclusive: string | null, today: string): FeeStatus {
  if (!coverageEndExclusive) return FeeStatus.NoPayments;
  if (daysBetween(today, coverageEndExclusive) <= 0) return FeeStatus.Expired;
  if (daysBetween(today, coverageEndExclusive) <= EXPIRING_WINDOW_DAYS) return FeeStatus.ExpiringSoon;
  return FeeStatus.Current;
}

/** Last covered day (inclusive) from the exclusive end. */
export const paidThroughFrom = (coverageEndExclusive: string) => addDays(coverageEndExclusive, -1);

const plural = (count: number, one: string, many: string) => `${count} ${count === 1 ? one : many}`;

/** One-line Spanish context for a cuota state: "Venció el 28/11/2026, hace 5 días". */
export function feeContext(status: FeeStatus, paidThrough: string | null, today: string): string {
  if (status === FeeStatus.NoPayments || !paidThrough) return 'Todavía no registró pagos';
  const days = daysBetween(today, paidThrough);
  if (status === FeeStatus.Expired) {
    const ago = -days;
    return `Venció el ${formatDate(paidThrough)}${ago > 0 ? `, hace ${plural(ago, 'día', 'días')}` : ', hoy'}`;
  }
  if (days === 0) return `Vence hoy, ${formatDate(paidThrough)}`;
  return `Cubierto hasta el ${formatDate(paidThrough)}, ${days === 1 ? 'queda 1 día' : `quedan ${days} días`}`;
}
