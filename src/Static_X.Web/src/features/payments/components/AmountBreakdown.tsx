import { formatMoney } from '@/lib/format';

export interface Breakdown { amountCents: number; baseAmountCents: number; enrollmentFeeCents: number; cashDiscountCents: number }

/** True when the total differs from the base tariff (enrollment fee or cash discount applied). */
export const hasAdjustments = (value: Breakdown) => value.enrollmentFeeCents > 0 || value.cashDiscountCents > 0;

/**
 * Summary rows (dt/dd pairs for an sx-summary list) for the base tariff, the enrollment fee and the cash discount.
 * Zero adjustments are omitted; the caller renders the total.
 */
export function BreakdownRows({ value, baseLabel = 'Tarifa vigente' }: { value: Breakdown; baseLabel?: string }) {
  return (
    <>
      <dt>{baseLabel}</dt><dd>{formatMoney(value.baseAmountCents)}</dd>
      {value.enrollmentFeeCents > 0 ? <><dt>Inscripción</dt><dd>{formatMoney(value.enrollmentFeeCents)}</dd></> : null}
      {value.cashDiscountCents > 0 ? <><dt>Descuento por efectivo</dt><dd>{formatMoney(-value.cashDiscountCents)}</dd></> : null}
    </>
  );
}
