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
/** Payment registered today (Buenos Aires), voided ones included; operatorDisplay is the entitled staff login name or null. */
export interface RecentPayment extends PaymentTransaction { operatorDisplay: string | null }
export interface RecentPayments extends Page<RecentPayment> { businessDate: string }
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
/** Trusted preview: total = base tariff (plan price at coverage start, or the general tariff) + enrollment fee − cash discount. */
export interface PaymentPreview {
  revision: number; amountCents: number; baseAmountCents: number; enrollmentFeeCents: number; cashDiscountCents: number;
  extensionStart: string; coverageStart: string; coverageEndExclusive: string; previewToken: string;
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
  const methods = parseMethods(c.methods);
  return {
    businessDate: date(c.businessDate), from: date(c.from), to: date(c.to), methods,
    validCount: count(c.validCount), validCents: cents(c.validCents), voidCount: count(c.voidCount), voidCents: cents(c.voidCents),
  };
}

function parseMethods(value: unknown): CollectionMethod[] {
  if (!Array.isArray(value)) throw new Error('Invalid methods');
  return value.map((item: unknown) => {
    const m = record(item);
    return { method: method(m.method), validCount: count(m.validCount), validCents: cents(m.validCents), voidCount: count(m.voidCount), voidCents: cents(m.voidCents) };
  });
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

export function parseRecentPayments(value: unknown): RecentPayments {
  const page = parsePage(value, (item): RecentPayment => {
    const r = record(item);
    if (typeof r.isVoid !== 'boolean') throw new Error('Invalid recent payment');
    return { ...parseTransaction(r), operatorDisplay: optionalText(r.operatorDisplay) };
  });
  return { ...page, businessDate: date(record(value).businessDate) };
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

/** Validates the amount breakdown shared by preview and receipt: total = base + enrollment fee − cash discount. */
function breakdown(source: Record<string, unknown>) {
  const amountCents = cents(source.amountCents);
  const baseAmountCents = count(source.baseAmountCents);
  const enrollmentFeeCents = count(source.enrollmentFeeCents);
  const cashDiscountCents = count(source.cashDiscountCents);
  if (baseAmountCents + enrollmentFeeCents - cashDiscountCents !== amountCents) throw new Error('Invalid breakdown');
  return { amountCents, baseAmountCents, enrollmentFeeCents, cashDiscountCents };
}

export function parsePreview(value: unknown): PaymentPreview {
  const p = record(value);
  if (typeof p.previewToken !== 'string' || !p.previewToken) throw new Error('Invalid preview');
  return {
    revision: count(p.revision), ...breakdown(p), extensionStart: date(p.extensionStart), coverageStart: date(p.coverageStart),
    coverageEndExclusive: date(p.coverageEndExclusive), previewToken: p.previewToken,
  };
}

/**
 * Printable receipt (staff or own Student); the receipt number is the payment ID. Internal audit is never included.
 * extensionStart is the first day paid by this payment; coverageStart is the start of the contiguous coverage it extends.
 */
export interface PaymentReceipt {
  id: number; gymName: string; studentName: string; paidOn: string; registeredAt: string; method: PaymentMethod;
  amountCents: number; baseAmountCents: number; enrollmentFeeCents: number; cashDiscountCents: number;
  extensionStart: string; coverageStart: string; coverageEndExclusive: string; isVoid: boolean;
}

export function parseReceipt(value: unknown): PaymentReceipt {
  const r = record(value);
  if (typeof r.isVoid !== 'boolean') throw new Error('Invalid receipt');
  const coverageStart = date(r.coverageStart);
  return {
    id: id(r.id), gymName: text(r.gymName), studentName: text(r.studentName), paidOn: date(r.paidOn), registeredAt: timestamp(r.registeredAt),
    method: method(r.method), ...breakdown(r), coverageStart,
    // Older APIs omit extensionStart; their receipt period falls back to the coverage start.
    extensionStart: r.extensionStart === undefined ? coverageStart : date(r.extensionStart),
    coverageEndExclusive: date(r.coverageEndExclusive), isVoid: r.isVoid,
  };
}

/** Today's live cash desk (registration instant within the Buenos Aires day). */
export interface CashPreview { businessDate: string; methods: CollectionMethod[]; expectedCashCents: number; totalCollectedCents: number }
/** Immutable cash closing snapshot; differenceCents = counted − expected. closedBy is the closing person's opaque ID. */
export interface CashClosing {
  businessDate: string; closedBy: string; closedAt: string; expectedCashCents: number; countedCashCents: number; differenceCents: number;
  explanation: string | null; methods: CollectionMethod[]; totalCollectedCents: number;
}

export function parseCashPreview(value: unknown): CashPreview {
  const c = record(value);
  return {
    businessDate: date(c.businessDate), methods: parseMethods(c.methods), expectedCashCents: count(c.expectedCashCents),
    totalCollectedCents: cents(c.totalCollectedCents),
  };
}

export function parseCashClosing(value: unknown): CashClosing {
  const c = record(value);
  const expectedCashCents = count(c.expectedCashCents);
  const countedCashCents = count(c.countedCashCents);
  const differenceCents = cents(c.differenceCents);
  if (differenceCents !== countedCashCents - expectedCashCents) throw new Error('Invalid closing');
  return {
    businessDate: date(c.businessDate), closedBy: text(c.closedBy), closedAt: timestamp(c.closedAt), expectedCashCents, countedCashCents,
    differenceCents, explanation: optionalText(c.explanation), methods: parseMethods(c.methods), totalCollectedCents: cents(c.totalCollectedCents),
  };
}

/** Monthly collections report with an equal-length prior-period comparison. */
export interface CollectionsMonth { from: string; to: string; totalCents: number; methods: CollectionMethod[] }
export interface CollectionsReport { current: Collections; previous: Collections; collectedCentsChange: number; months: CollectionsMonth[] }

export function parseCollectionsReport(value: unknown): CollectionsReport {
  const r = record(value);
  if (!Array.isArray(r.months)) throw new Error('Invalid report');
  return {
    current: parseCollections(r.current), previous: parseCollections(r.previous), collectedCentsChange: cents(r.collectedCentsChange),
    months: r.months.map((item: unknown) => {
      const m = record(item);
      return { from: date(m.from), to: date(m.to), totalCents: cents(m.totalCents), methods: parseMethods(m.methods) };
    }),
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

export type ReminderPhase = 'before' | 'due' | 'overdue';
export interface ReminderSchedule {
  beforeEnabled: boolean; beforeTime: string;
  dueEnabled: boolean; dueTime: string;
  overdueEnabled: boolean; overdueTime: string;
}

const reminderTime = (value: unknown) => {
  if (typeof value !== 'string' || !/^(?:[01]\d|2[0-3]):[0-5]\d$/.test(value)) throw new Error('Invalid reminder time');
  return value;
};

export function useReminderSchedule() {
  const { session, state } = useSession();
  const identity = useIdentityKey();
  const client = useQueryClient();
  const key = ['payments', 'reminder-schedule', ...identity];
  const schedule = useQuery({
    queryKey: key,
    enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }): Promise<ReminderSchedule> => {
      const data = record(await session.privateGet('/payments/reminders/schedule', signal));
      if (typeof data.beforeEnabled !== 'boolean' || typeof data.dueEnabled !== 'boolean' || typeof data.overdueEnabled !== 'boolean')
        throw new Error('Invalid reminder stage flag');
      return { beforeEnabled: data.beforeEnabled, beforeTime: reminderTime(data.beforeTime),
        dueEnabled: data.dueEnabled, dueTime: reminderTime(data.dueTime), overdueEnabled: data.overdueEnabled, overdueTime: reminderTime(data.overdueTime) };
    },
  });
  const save = useMutation({
    mutationFn: (settings: ReminderSchedule) => session.privatePut('/payments/reminders/schedule', settings),
    onSuccess: (_, settings) => {
      client.setQueryData(key, settings);
      return client.invalidateQueries({ queryKey: ['payments', 'reminder-preview', ...identity] });
    },
  });
  return { schedule, save };
}
type ReminderSimulationStatus = 'eligible' | 'noConsent' | 'unverifiedWhatsApp' | 'renewed';
export type ReminderActivityStatus = 'pending' | 'simulated' | 'omitted' | 'uncertain' | 'accepted' | 'rejected' | 'ambiguous';
export type ReminderDeliveryEvidence = 'sent' | 'delivered' | 'read' | 'failed' | 'conflict';
const reminderActivityStatuses: readonly string[] = ['pending', 'simulated', 'omitted', 'uncertain', 'accepted', 'rejected', 'ambiguous'];
const reminderDeliveryEvidence: readonly string[] = ['sent', 'delivered', 'read', 'failed', 'conflict'];

export function useReminderActivity(page: number, status: ReminderActivityStatus | '') {
  const { session, state } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'reminder-activity', ...identity, page, status],
    enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => {
      const params = new URLSearchParams({ page: String(page), pageSize: '20' });
      if (status) params.set('status', status);
      return parsePage(await session.privateGet(`/payments/reminders/activity?${params}`, signal), (value) => {
        const row = record(value);
        const { phase, status, omissionReason, studentName } = row;
        if (typeof studentName !== 'string' || (phase !== 'before' && phase !== 'due' && phase !== 'overdue') ||
            typeof status !== 'string' || !reminderActivityStatuses.includes(status))
          throw new Error('Invalid reminder activity item');
        if (status === 'omitted' ? omissionReason !== 'scheduleChanged' && omissionReason !== 'coverageChanged' &&
            omissionReason !== 'verificationChanged' && omissionReason !== 'recipientUnavailable' && omissionReason !== 'expired' : omissionReason !== null)
          throw new Error('Invalid reminder omission reason');
        const deliveryEvidence = row.deliveryEvidence ?? null;
        if (deliveryEvidence !== null && (typeof deliveryEvidence !== 'string' || !reminderDeliveryEvidence.includes(deliveryEvidence)))
          throw new Error('Invalid reminder delivery evidence');
        return { studentId: id(row.studentId), studentName, businessDate: date(row.businessDate), phase, status: status as ReminderActivityStatus, omissionReason,
          deliveryEvidence: deliveryEvidence as ReminderDeliveryEvidence | null } as const;
      });
    },
  });
}

export function useReminderSimulation(historyPage: number, showHistory: boolean) {
  const { session, state } = useSession();
  const identity = useIdentityKey();
  const client = useQueryClient();
  const key = ['payments', 'reminder-simulations', ...identity];
  const history = useQuery({
    queryKey: [...key, historyPage],
    enabled: showHistory && state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => parsePage(await session.privateGet(`/payments/reminders/simulations?page=${historyPage}&pageSize=20`, signal), (value) => {
      const item = record(value);
      if (typeof item.studentName !== 'string') throw new Error('Invalid reminder name');
      const phase = item.phase;
      const deliveryStatus = item.deliveryStatus;
      if (phase !== 'before' && phase !== 'due' && phase !== 'overdue') throw new Error('Invalid reminder phase');
      if (deliveryStatus !== 'eligible' && deliveryStatus !== 'noConsent' && deliveryStatus !== 'unverifiedWhatsApp' && deliveryStatus !== 'renewed')
        throw new Error('Invalid reminder delivery status');
      return { studentId: id(item.studentId), studentName: item.studentName, businessDate: date(item.businessDate), dueOn: date(item.dueOn),
        scheduledTime: item.scheduledTime == null ? null : reminderTime(item.scheduledTime),
        phase, deliveryStatus: deliveryStatus satisfies ReminderSimulationStatus } as const;
    }),
  });
  const run = useMutation({
    mutationFn: async (input: { phase: ReminderPhase; businessDate: string }) => count(await session.privatePost('/payments/reminders/simulations', input)),
    onSuccess: () => Promise.all([
      client.invalidateQueries({ queryKey: key }),
      client.invalidateQueries({ queryKey: ['payments', 'reminder-activity', ...identity] }),
    ]),
  });
  return { history, run };
}

export function useReminderPreview(phase: ReminderPhase, page: number) {
  const { session, state } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'reminder-preview', ...identity, phase, page],
    enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => {
      const response = record(await session.privateGet(`/payments/reminders/preview?phase=${phase}&page=${page}&pageSize=20`, signal));
      return { businessDate: date(response.businessDate), scheduledTime: response.scheduledTime === null ? null : reminderTime(response.scheduledTime), ...parsePage(response, (value) => {
        const item = record(value);
        if (typeof item.studentName !== 'string') throw new Error('Invalid reminder name');
        const status = item.deliveryStatus;
        if (status !== 'noConsent' && status !== 'unverifiedWhatsApp' && status !== 'eligible') throw new Error('Invalid reminder delivery status');
        return { studentId: id(item.studentId), studentName: item.studentName, dueOn: date(item.dueOn), deliveryStatus: status as 'noConsent' | 'unverifiedWhatsApp' | 'eligible' };
      }) };
    },
  });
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

/** GymAdmin-only payments registered today (registration instant, not paid-on date), newest first. */
export function useRecentPayments(pageSize = 5, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'recent', ...identity, pageSize],
    queryFn: async ({ signal }) => parseRecentPayments(await session.privateGet(`/payments/recent?page=1&pageSize=${pageSize}`, signal)),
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
  const refresh = () => Promise.all(['payments', 'students', 'reception', 'dashboard', 'reports'].map((key) => queryClient.invalidateQueries({ queryKey: [key] })));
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
    onSuccess: () => Promise.all([refresh(), queryClient.invalidateQueries({ queryKey: ['notifications'] })]),
  });
  const setPrice = useMutation({
    mutationFn: async (input: { amountCents: number; initialEffectiveFrom?: string }) =>
      parsePrice(await session.privatePost('/payments/prices', input)),
    onSuccess: refresh,
  });
  return { preview, register, voidPayment, setPrice };
}

/** Live cash desk for today (selected GymAdmin only). */
export function useCashPreview(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'cash', 'preview', ...identity],
    queryFn: async ({ signal }) => parseCashPreview(await session.privateGet('/payments/cash/preview', signal)),
    enabled,
  });
}

/** Saved cash closings, newest business date first (selected GymAdmin only). */
export function useCashClosings(page: number, pageSize: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'cash', 'closings', ...identity, page, pageSize],
    queryFn: async ({ signal }) =>
      parsePage(await session.privateGet(`/payments/cash/closings?page=${page}&pageSize=${pageSize}`, signal), parseCashClosing),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export interface CloseCashInput {
  requestKey: string; businessDate: string; expectedCashCents: number; countedCashCents: number; explanation: string | null;
}

/** Confirms the cash closing (CSRF); an exact retry with the same request key returns the original snapshot. */
export function useCloseCash() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: CloseCashInput) => parseCashClosing(await session.privatePost('/payments/cash/close', input)),
    onSettled: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['payments', 'cash'] }),
      queryClient.invalidateQueries({ queryKey: ['notifications'] }),
    ]),
  });
}

export type ReceiptScope = 'staff' | 'student';

/** Printable receipt: staff read any same-gym payment, a Student only their own (allowed without coverage). */
export function useReceipt(scope: ReceiptScope, paymentId: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const path = scope === 'staff' ? `/payments/${paymentId}/receipt` : `/student/me/payments/${paymentId}/receipt`;
  return useQuery({
    queryKey: ['payments', 'receipt', scope, ...identity, paymentId],
    queryFn: async ({ signal }) => parseReceipt(await session.privateGet(path, signal)),
    enabled: Number.isSafeInteger(paymentId) && paymentId > 0,
    retry: false,
  });
}

/** Monthly paid-on collections report for an inclusive range (selected GymAdmin only, 1..366 days). */
export function useCollectionsExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: ({ from, to }: { from: string; to: string }) => session.privateDownload('/payments/collections/report/export',
      { from, to }, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json'),
  });
}

export function useCollectionsReport(from: string, to: string, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['payments', 'collections-report', ...identity, from, to],
    queryFn: async ({ signal }) =>
      parseCollectionsReport(await session.privateGet(`/payments/collections/report?from=${from}&to=${to}`, signal)),
    placeholderData: keepPreviousData,
    enabled,
  });
}
