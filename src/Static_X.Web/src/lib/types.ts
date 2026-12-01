export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number }
export interface Gym { id: number; nombre: string; isEnabled: boolean }
export interface Administrator { accountId: string; gymId: number; email: string; emailConfirmed: boolean; isAccepted: boolean; isEnabled: boolean; isBlocked: boolean }
export type SubscriptionStatus = 'Pending' | 'Operational' | 'Suspended';
export interface SubscriptionEntry {
  id: string; kind: string; amountCents: number; debtCents: number; periodSequence: number | null;
  recordedAt: string; periodStart: string | null; periodEnd: string | null; receivedAt: string | null; actorId: string;
}
export interface Subscription extends Page<SubscriptionEntry> {
  gymId: number; status: SubscriptionStatus; monthlyPriceCents: number; debtCents: number; effectivePeriodEnd: string | null;
}
export type SubscriptionAction = 'Price' | 'Enable' | 'Suspend' | 'Resume' | 'Payment';
export interface SubscriptionOperation { action: SubscriptionAction; key: string; amountCents: number; receivedAt?: string }
