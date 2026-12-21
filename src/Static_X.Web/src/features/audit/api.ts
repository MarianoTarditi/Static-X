import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';

/** Where the audit is read from: the selected gym or the whole platform (sessions and events only). */
export type AuditScope = 'gym' | 'platform';

export interface FieldChange { field: string; before: string | null; after: string | null }
export interface PaymentAuditItem {
  id: number; event: number; occurredAt: string; actorName: string; studentId: number | null; studentName: string | null;
  paymentId: number | null; amountCents: number | null; method: number | null; paidUntilBefore: string | null; paidUntilAfter: string | null;
  detail: string | null; changes: FieldChange[]; ipAddress: string | null; device: string | null;
}
export interface SessionItem {
  sessionId: string; accountId: string | null; email: string; startedAt: string; endedAt: string | null; status: string;
  durationMinutes: number; ipAddress: string | null; device: string | null;
}
export interface SessionEventItem {
  id: number; event: number; occurredAt: string; accountId: string | null; email: string; sessionId: string | null;
  failureReason: number | null; administratorEmail: string | null; ipAddress: string | null; device: string | null; userAgent: string | null;
}
export interface AuditPage<T> { items: T[]; from: string; to: string; page: number; pageSize: number; totalCount: number }
export interface StudentTrace {
  studentId: number; studentName: string; isDeleted: boolean; originalPaidUntil: string | null; originalBeforeAudit: boolean;
  transformations: PaymentAuditItem[]; currentPaidUntil: string | null; validPayments: number;
}

/** Shared filters: an inclusive period (empty means the last thirty days) and a person. */
export interface AuditFilters { from: string; to: string; user: string; event: string; student?: string; page: number }

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
function array(value: unknown): unknown[] {
  if (!Array.isArray(value)) throw new Error('Invalid response');
  return value;
}
const text = (value: unknown) => (typeof value === 'string' ? value : '');
const optionalText = (value: unknown) => (typeof value === 'string' ? value : null);
const optionalNumber = (value: unknown) => (typeof value === 'number' ? value : null);

function paymentItem(value: unknown): PaymentAuditItem {
  const r = record(value);
  return {
    id: r.id as number, event: r.event as number, occurredAt: text(r.occurredAt), actorName: text(r.actorName),
    studentId: optionalNumber(r.studentId), studentName: optionalText(r.studentName), paymentId: optionalNumber(r.paymentId),
    amountCents: optionalNumber(r.amountCents), method: optionalNumber(r.method), paidUntilBefore: optionalText(r.paidUntilBefore),
    paidUntilAfter: optionalText(r.paidUntilAfter), detail: optionalText(r.detail),
    changes: array(r.changes).map((c) => { const f = record(c); return { field: text(f.field), before: optionalText(f.before), after: optionalText(f.after) }; }),
    ipAddress: optionalText(r.ipAddress), device: optionalText(r.device),
  };
}

function page<T>(value: unknown, map: (item: unknown) => T): AuditPage<T> {
  const p = record(value);
  return { items: array(p.items).map(map), from: text(p.from), to: text(p.to), page: p.page as number, pageSize: p.pageSize as number,
    totalCount: p.totalCount as number };
}

function query(filters: AuditFilters, pageSize: number, extra: Record<string, string | undefined>) {
  const q = new URLSearchParams({ page: String(filters.page), pageSize: String(pageSize) });
  if (filters.from) q.set('from', filters.from);
  if (filters.to) q.set('to', filters.to);
  if (filters.user.trim()) q.set('user', filters.user.trim());
  for (const [key, value] of Object.entries(extra)) if (value) q.set(key, value);
  return q.toString();
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

const base = (scope: AuditScope) => (scope === 'platform' ? '/platform/audit' : '/audit');

/** Fee collection audit records of the gym (GET /api/audit/payments). */
export function usePaymentAudit(filters: AuditFilters, pageSize: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['audit', 'payments', ...identity, filters, pageSize],
    queryFn: async ({ signal }) => page(await session.privateGet(`/audit/payments?${query(filters, pageSize,
      { event: filters.event, student: filters.student?.trim() })}`, signal), paymentItem),
    placeholderData: keepPreviousData,
  });
}

/** Traceability of a student's fee (GET /api/audit/students/{id}/trace). */
export function useStudentTrace(studentId: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['audit', 'trace', ...identity, studentId],
    queryFn: async ({ signal }) => {
      const r = record(await session.privateGet(`/audit/students/${studentId}/trace`, signal));
      return {
        studentId: r.studentId as number, studentName: text(r.studentName), isDeleted: r.isDeleted === true,
        originalPaidUntil: optionalText(r.originalPaidUntil), originalBeforeAudit: r.originalBeforeAudit === true,
        transformations: array(r.transformations).map(paymentItem), currentPaidUntil: optionalText(r.currentPaidUntil),
        validPayments: (r.validPayments as number) ?? 0,
      } satisfies StudentTrace;
    },
    enabled: Number.isSafeInteger(studentId) && studentId > 0,
  });
}

/** Sessions started in the period (GET /api/audit/sessions or /api/platform/audit/sessions). */
export function useAuditSessions(scope: AuditScope, filters: AuditFilters, pageSize: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['audit', scope, 'sessions', ...identity, filters, pageSize],
    queryFn: async ({ signal }) => page(await session.privateGet(`${base(scope)}/sessions?${query(filters, pageSize, {})}`, signal), (item) => {
      const r = record(item);
      return {
        sessionId: text(r.sessionId), accountId: optionalText(r.accountId), email: text(r.email), startedAt: text(r.startedAt),
        endedAt: optionalText(r.endedAt), status: text(r.status), durationMinutes: (r.durationMinutes as number) ?? 0,
        ipAddress: optionalText(r.ipAddress), device: optionalText(r.device),
      } satisfies SessionItem;
    }),
    placeholderData: keepPreviousData,
  });
}

/** Session event log (GET /api/audit/events or /api/platform/audit/events). */
export function useAuditEvents(scope: AuditScope, filters: AuditFilters, pageSize: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['audit', scope, 'events', ...identity, filters, pageSize],
    queryFn: async ({ signal }) => page(await session.privateGet(`${base(scope)}/events?${query(filters, pageSize, { event: filters.event })}`, signal),
      (item) => {
        const r = record(item);
        return {
          id: r.id as number, event: r.event as number, occurredAt: text(r.occurredAt), accountId: optionalText(r.accountId), email: text(r.email),
          sessionId: optionalText(r.sessionId), failureReason: optionalNumber(r.failureReason), administratorEmail: optionalText(r.administratorEmail),
          ipAddress: optionalText(r.ipAddress), device: optionalText(r.device), userAgent: optionalText(r.userAgent),
        } satisfies SessionEventItem;
      }),
    placeholderData: keepPreviousData,
  });
}
