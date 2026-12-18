export interface Breakdown { amountCents: number; baseAmountCents: number; enrollmentFeeCents: number; cashDiscountCents: number }

/** True when a historical receipt recorded an enrollment fee or cash discount (no longer applied to new payments). */
export const hasAdjustments = (value: Breakdown) => value.enrollmentFeeCents > 0 || value.cashDiscountCents > 0;
