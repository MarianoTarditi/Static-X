import { keepPreviousData, useInfiniteQuery, useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import type { FeeStatus } from '@/components/ui/Badge';
import { isIsoDate } from '@/lib/dates';
import { isFeeStatus, isPaymentMethod, type PaymentMethod } from './fees';

/* Contracts from BLL/DTOs/Payments. Money is always integer ARS cents; dates are yyyy-MM-dd business dates. */

export interface PaymentSummary {
  businessDate: string; activeStudents: number; noValidPayment: number; expired: number; dueSoon: number; current: number;
  estimatedRenewalCount: number; estimatedRenewalCents: number | null;
}
export interface CollectionMethod { method: PaymentMethod; validCount: number; validCents: number; voidCount: number; voidCents: number }
export interface Collections {
  businessDate: string; from: string; to: string; methods: CollectionMethod[];
  validCount: number; validCents: number; voidCount: number; voidCents: number;
}
export interface PaymentTransaction {
  id: number; studentId: number; studentName: string; paidOn: string; registeredAt: string; method: PaymentMethod; amountCents: number; isVoid: boolean;
}
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number }
export interface PaymentAudit { actorId: string; createdAt: string; voidedBy: string | null; voidedAt: string | null; voidReason: string | null }
export interface Payment {
  id: number; sequence: number; amountCents: number; paidOn: string; method: PaymentMethod; extensionStart: string;
  coverageStart: string; coverageEndExclusive: string; isVoid: boolean; registeredAt: string | null; audit: PaymentAudit | null;
}
export interface Coverage {
  studentId: number; fullName: string; active: boolean; pricePer30DaysCents: number | null; lastPayment: Payment | null;
  businessDate: string; paidThrough: string | null; coverageEndExclusive: string | null; status: FeeStatus;
}
export interface PassPrice { id: number; amountCents: number; effectiveFrom: string }
export interface PaymentPreview {
  revision: number; amountCents: number; extensionStart: string; coverageStart: string; coverageEndExclusive: string; previewToken: string;
}
export type VoidState = 'all' | 'valid' | 'voided';

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const count = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) < 0) throw new Error('Invalid count'); return value as number; };
const cents = (value: unknown) => { if (!Number.isSafeInteger(value)) throw new Error('Invalid amount'); return value as number; };
const id = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) <= 0) throw new Error('Invalid id'); return value as number; };
const date = (value: unknown) => { if (!isIsoDate(value)) throw new Error('Invalid date'); return value; };
const optionalDate = (value: unknown) => (value === null || value === undefined ? null : date(value));
const timestamp = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
const method = (value: unknown) => { if (!isPaymentMethod(value)) throw new Error('Invalid method'); return value; };
const text = (value: unknown) => { if (typeof value !== 'string') throw new Error('Invalid text'); return value; };
const optionalText = (value: unknown) => (value === null || value === undefined ? null : text(value));

export function parseSummary(value: unknown): PaymentSummary {
  const s = record(value);
  return {
    businessDate: date(s.businessDate), activeStudents: count(s.activeStudents), noValidPayment: count(s.noValidPayment),
    expired: count(s.expired), dueSoon: count(s.dueSoon), current: count(s.current), estimatedRenewalCount: count(s.estimatedRenewalCount),
    estimatedRenewalCents: s.estimatedRenewalCents === null ? null : cents(s.estimatedRenewalCents),
  };
}

export function parseCollections(value: unknown): Collections {
  const c = record(value);
  if (!Array.isArray(c.methods)) throw new Error('Invalid collections');
  const methods = c.methods.map((item: unknown) => {
    const m = record(item);
    return { method: method(m.method), validCount: count(m.validCount), validCents: cents(m.validCents), voidCount: count(m.voidCount), voidCents: cents(m.voidCents) };
  });
  return {
    businessDate: date(c.businessDate), from: date(c.from), to: date(c.to), methods,
    validCount: count(c.validCount), validCents: cents(c.validCents), voidCount: count(c.voidCount), voidCents: cents(c.voidCents),
  };
}

function parsePage<T>(value: unknown, item: (value: unknown) => T): Page<T> {
  const p = record(value);
  if (!Array.isArray(p.items) || !Number.isSafeInteger(p.page) || !Number.isSafeInteger(p.pageSize) || (p.pageSize as number) < 1) throw new Error('Invalid page');
  return { items: p.items.map(item), page: p.page as number, pageSize: p.pageSize as number, totalCount: count(p.totalCount) };
}

export function parseTransaction(value: unknown): PaymentTransaction {
  const t = record(value);
  return {
    id: id(t.id), studentId: id(t.studentId), studentName: text(t.studentName), paidOn: date(t.paidOn), registeredAt: timestamp(t.registeredAt),
    method: method(t.method), amountCents: cents(t.amountCents), isVoid: t.isVoid === true,
  };
}

export function parsePayment(value: unknown): Payment {
  const p = record(value);
  if (typeof p.isVoid !== 'boolean') throw new Error('Invalid payment');
  const audit = p.audit === undefined || p.audit === null ? null : (() => {
    const a = record(p.audit);
    return {
      actorId: text(a.actorId), createdAt: timestamp(a.createdAt), voidedBy: optionalText(a.voidedBy),
      voidedAt: a.voidedAt === null || a.voidedAt === undefined ? null : timestamp(a.voidedAt), voidReason: optionalText(a.voidReason),
    };
  })();
  return {
    id: id(p.id), sequence: count(p.sequence), amountCents: cents(p.amountCents), paidOn: date(p.paidOn), method: method(p.method),
    extensionStart: date(p.extensionStart), coverageStart: date(p.coverageStart), coverageEndExclusive: date(p.coverageEndExclusive),
    isVoid: p.isVoid, registeredAt: p.registeredAt === undefined || p.registeredAt === null ? null : timestamp(p.registeredAt), audit,
  };
}

export function parseCoverage(value: unknown): Coverage {
  const c = record(value);
  if (typeof c.active !== 'boolean' || !isFeeStatus(c.status)) throw new Error('Invalid coverage');
  return {
    studentId: id(c.studentId), fullName: text(c.fullName), active: c.active,
    pricePer30DaysCents: c.pricePer30DaysCents === null || c.pricePer30DaysCents === undefined ? null : cents(c.pricePer30DaysCents),
    lastPayment: c.lastPayment === null || c.lastPayment === undefined ? null : parsePayment(c.lastPayment),
    businessDate: date(c.businessDate), paidThrough: optionalDate(c.paidThrough), coverageEndExclusive: optionalDate(c.coverageEndExclusive), status: c.status,
  };
}

export function parsePrice(value: unknown): PassPrice {
  const p = record(value);
  return { id: id(p.id), amountCents: cents(p.amountCents), effectiveFrom: date(p.effectiveFrom) };
}

export function parsePreview(value: unknown): PaymentPreview {
  const p = record(value);
  if (typeof p.previewToken !== 'string' || !p.previewToken) throw new Error('Invalid preview');
  return {
    revision: count(p.revision), amountCents: cents(p.amountCents), extensionStart: date(p.extensionStart), coverageStart: date(p.coverageStart),
    coverageEndExclusive: date(p.coverageEndExclusive), previewToken: p.previewToken,
  };
}

/** Builds GET /api/payments/transactions query strings. */
export function transactionsPath(options: {
  from: string; to: string; voidState?: VoidState; method?: PaymentMethod | null; studentName?: string; paymentId?: number | null; page?: number; pageSize?: number;
}) {
  const params = new URLSearchParams({ from: options.from, to: options.to });
  if (options.voidState && options.voidState !== 'all') params.set('voidState', options.voidState);
  if (options.method) params.set('method', String(options.method));
  const name = options.studentName?.trim();
  if (name) params.set('studentName', name);
  if (options.paymentId) params.set('paymentId', String(options.paymentId));
  params.set('page', String(options.page ?? 1));
  params.set('pageSize', String(options.pageSize ?? 20));
  return `/payments/transactions?${params.toString()}`;
}

/** Builds GET /api/payments (coverage table) query strings. */
export function coveragePath(options: { page?: number; pageSize?: number; search?: string; status?: FeeStatus | null }) {
  const params = new URLSearchParams({ page: String(options.page ?? 1), pageSize: String(options.pageSize ?? 20) });
  const search = options.search?.trim();
  if (search) params.set('search', search);
  if (options.status !== null && options.status !== undefined) params.set('status', String(options.status));
  return `/payments?${params.toString()}`;
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

export function usePaymentSummary(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'summary', ...identity],
    queryFn: async ({ signal }) => parseSummary(await session.privateGet('/payments/summary', signal)),
    enabled,
  });
}

const collectionsQuery = (session: ReturnType<typeof useSession>['session'], identity: unknown[], from: string, to: string) => ({
  queryKey: ['payments', 'collections', ...identity, from, to],
  queryFn: async ({ signal }: { signal: AbortSignal }) => parseCollections(await session.privateGet(`/payments/collections?from=${from}&to=${to}`, signal)),
});

/** GymAdmin-only collections for an inclusive paid-on range. */
export function useCollections(from: string, to: string, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({ ...collectionsQuery(session, identity, from, to), enabled });
}

/** Several collection ranges at once (one request per month for the chart). */
export function useCollectionRanges(ranges: Array<{ from: string; to: string }>, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({ queries: ranges.map((range) => ({ ...collectionsQuery(session, identity, range.from, range.to), enabled })) });
}

export function useTransactions(options: Parameters<typeof transactionsPath>[0], enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const path = transactionsPath(options);
  return useQuery({
    queryKey: ['payments', 'transactions', ...identity, path],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(path, signal), parseTransaction),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export function useCoverageList(options: Parameters<typeof coveragePath>[0], enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const path = coveragePath(options);
  return useQuery({
    queryKey: ['payments', 'coverage', ...identity, path],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(path, signal), parseCoverage),
    placeholderData: keepPreviousData,
    enabled,
  });
}

/** Tariff history sorted by effective date (oldest first), including tomorrow's scheduled price. */
export function usePrices() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'prices', ...identity],
    queryFn: async ({ signal }) => {
      const value = await session.privateGet('/payments/prices', signal);
      if (!Array.isArray(value)) throw new Error('Invalid prices');
      return value.map(parsePrice).sort((a, b) => a.effectiveFrom.localeCompare(b.effectiveFrom));
    },
  });
}

/** Applicable tariff on `day` and the next scheduled one, if any. */
export function tariffOn(prices: PassPrice[], day: string) {
  const current = [...prices].reverse().find((price) => price.effectiveFrom <= day) ?? null;
  const next = prices.find((price) => price.effectiveFrom > day) ?? null;
  return { current, next };
}

export const HISTORY_PAGE_SIZE = 20;

/** Student ledger, newest first, including voided entries and the staff audit. */
export function useStudentHistory(studentId: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['payments', 'history', ...identity, studentId],
    initialPageParam: 1,
    queryFn: async ({ pageParam, signal }) => {
      const value = await session.privateGet(`/payments/students/${studentId}?page=${pageParam}&pageSize=${HISTORY_PAGE_SIZE}`, signal);
      if (!Array.isArray(value)) throw new Error('Invalid history');
      return value.map(parsePayment);
    },
    getNextPageParam: (last, pages) => (last.length === HISTORY_PAGE_SIZE ? pages.length + 1 : undefined),
    enabled: enabled && Number.isSafeInteger(studentId) && studentId > 0,
  });
}

/** Latest valid payment in a newest-first ledger. */
export const latestValid = (history: Payment[]) => history.find((payment) => !payment.isVoid) ?? null;

export interface RegisterInput { paidOn: string; method: PaymentMethod; previewToken: string; idempotencyKey: string }

/** Preview, register, void and tariff writes; successes refresh every payment query. */
export function usePaymentMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['payments'] });
  const preview = useMutation({
    mutationFn: async ({ studentId, paidOn, method }: { studentId: number; paidOn: string; method: PaymentMethod }) =>
      parsePreview(await session.privatePost(`/payments/students/${studentId}/preview`, { paidOn, method })),
  });
  const register = useMutation({
    mutationFn: async ({ studentId, input }: { studentId: number; input: RegisterInput }) =>
      parsePayment(await session.privatePost(`/payments/students/${studentId}`, input)),
    onSuccess: refresh,
  });
  const voidPayment = useMutation({
    mutationFn: async ({ studentId, paymentId, reason }: { studentId: number; paymentId: number; reason: string }) => {
      await session.privatePost(`/payments/students/${studentId}/${paymentId}/void`, { reason });
    },
    onSuccess: refresh,
  });
  const setPrice = useMutation({
    mutationFn: async (input: { amountCents: number; initialEffectiveFrom?: string }) =>
      parsePrice(await session.privatePost('/payments/prices', input)),
    onSuccess: refresh,
  });
  return { preview, register, voidPayment, setPrice };
}
