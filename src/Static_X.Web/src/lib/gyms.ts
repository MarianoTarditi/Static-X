import type { Session } from '@/auth/session';
import type { Administrator, Gym, Page, Subscription, SubscriptionEntry, SubscriptionOperation } from './types';

export const MAX_CENTS = 1_000_000_000_000;

export function parseCents(text: string): number {
  if (!/^\d{1,11}(?:\.\d{1,2})?$/.test(text.trim())) throw new Error('Ingrese un importe positivo en ARS con un máximo de dos decimales.');
  const [whole, fraction = ''] = text.trim().split('.');
  const cents = Number(whole) * 100 + Number(fraction.padEnd(2, '0'));
  if (!Number.isSafeInteger(cents) || cents <= 0 || cents > MAX_CENTS) throw new Error('El importe debe estar entre ARS 0,01 y ARS 10.000.000.000,00.');
  return cents;
}

export const money = (cents: number) => `ARS ${new Intl.NumberFormat('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(cents / 100)}`;
export const dateLabel = (value: string | null) => value === null ? 'Sin iniciar' : new Date(value).toLocaleString('es-AR');

function object(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
function text(value: unknown): string {
  if (typeof value !== 'string' || !value.trim()) throw new Error('Invalid text');
  return value;
}
function integer(value: unknown, minimum = 0): number {
  if (!Number.isSafeInteger(value) || (value as number) < minimum) throw new Error('Invalid number');
  return value as number;
}
function boolean(value: unknown): boolean {
  if (typeof value !== 'boolean') throw new Error('Invalid flag');
  return value;
}
function date(value: unknown): string {
  const result = text(value);
  if (!Number.isFinite(Date.parse(result))) throw new Error('Invalid date');
  return result;
}
const nullableDate = (value: unknown) => value === null ? null : date(value);

export function parsePage<T>(value: unknown, parse: (item: unknown) => T): Page<T> {
  const p = object(value);
  if (!Array.isArray(p.items)) throw new Error('Invalid page');
  const pageSize = integer(p.pageSize, 1);
  const totalCount = integer(p.totalCount);
  if (pageSize > 100 || p.items.length > pageSize || p.items.length > totalCount) throw new Error('Invalid page bounds');
  return { items: p.items.map(parse), page: integer(p.page, 1), pageSize, totalCount };
}
export function parseGym(value: unknown): Gym {
  const g = object(value);
  return { id: integer(g.id, 1), nombre: text(g.nombre), isEnabled: boolean(g.isEnabled) };
}
export function parseAdministrator(value: unknown): Administrator {
  const a = object(value);
  return { accountId: text(a.accountId), gymId: integer(a.gymId, 1), email: text(a.email), emailConfirmed: boolean(a.emailConfirmed),
    isAccepted: boolean(a.isAccepted), isEnabled: boolean(a.isEnabled), isBlocked: boolean(a.isBlocked) };
}
export function parseEntry(value: unknown): SubscriptionEntry {
  const e = object(value);
  return { id: text(e.id), kind: text(e.kind), amountCents: integer(e.amountCents), debtCents: integer(e.debtCents),
    periodSequence: e.periodSequence === null ? null : integer(e.periodSequence), recordedAt: date(e.recordedAt),
    periodStart: nullableDate(e.periodStart), periodEnd: nullableDate(e.periodEnd), receivedAt: nullableDate(e.receivedAt), actorId: text(e.actorId) };
}
export function parseSubscription(value: unknown): Subscription {
  const s = object(value);
  if (!['Pending', 'Operational', 'Suspended'].includes(s.status as string)) throw new Error('Invalid status');
  return { ...parsePage(s, parseEntry), gymId: integer(s.gymId, 1), status: s.status as Subscription['status'],
    monthlyPriceCents: integer(s.monthlyPriceCents), debtCents: integer(s.debtCents), effectivePeriodEnd: nullableDate(s.effectivePeriodEnd) };
}

// Keep an uncertain operation across panel navigation, but never across identity epochs.
const attempts = new WeakMap<Session, Map<number, { epoch: number; operation: SubscriptionOperation }>>();
export function pendingOperation(session: Session, gymId: number) {
  const attempt = attempts.get(session)?.get(gymId);
  return attempt?.epoch === session.getEpoch() ? attempt.operation : null;
}
export function rememberOperation(session: Session, gymId: number, operation: SubscriptionOperation | null) {
  let map = attempts.get(session);
  if (!map) { map = new Map(); attempts.set(session, map); }
  if (operation) map.set(gymId, { epoch: session.getEpoch(), operation });
  else map.delete(gymId);
}
