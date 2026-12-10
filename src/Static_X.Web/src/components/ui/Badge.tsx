import type { ReactNode } from 'react';

export type BadgeTone = 'success' | 'warning' | 'danger' | 'info' | 'neutral';

/** Status badge: always a word plus the dot, never color alone. */
export function Badge({ tone = 'neutral', children }: { tone?: BadgeTone; children: ReactNode }) {
  return <span className={tone === 'neutral' ? 'sx-badge' : `sx-badge sx-badge--${tone}`}>{children}</span>;
}

/** PaymentStatus values as serialized by the API (machine contract): NoPayments, Current, ExpiringSoon, Expired. */
export const FeeStatus = { NoPayments: 0, Current: 1, ExpiringSoon: 2, Expired: 3 } as const;
export type FeeStatus = (typeof FeeStatus)[keyof typeof FeeStatus];

const FEE: Record<FeeStatus, { tone: BadgeTone; label: string }> = {
  [FeeStatus.Current]: { tone: 'success', label: 'Al día' },
  [FeeStatus.ExpiringSoon]: { tone: 'warning', label: 'Por vencer' },
  [FeeStatus.Expired]: { tone: 'danger', label: 'Vencida' },
  [FeeStatus.NoPayments]: { tone: 'neutral', label: 'Sin pagos' },
};

/** Fixed fee-state badge with the four approved words. */
export function FeeBadge({ status }: { status: FeeStatus }) {
  const fee = FEE[status];
  return <Badge tone={fee.tone}>{fee.label}</Badge>;
}

/** Neutral tag (plan, discipline). */
export function Chip({ children }: { children: ReactNode }) {
  return <span className="sx-chip">{children}</span>;
}
