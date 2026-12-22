import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { businessToday, isIsoDate } from '@/lib/dates';

/*
 * Contracts from BLL/DTOs/Reception (Docs/Reception.md). Reasons travel as enum
 * names (strings); money is integer ARS cents; business dates are yyyy-MM-dd in Buenos Aires.
 */

export const RECEPTION_REASONS = [
  'InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'CoverageExpiringSoon',
] as const;
export type ReceptionReason = (typeof RECEPTION_REASONS)[number];

/** Admitted reasons: paid coverage, with or without the expiry warning. */
const ADMITTED: ReadonlySet<ReceptionReason> = new Set(['PaidCoverage', 'CoverageExpiringSoon']);
export const isAdmittedReason = (reason: ReceptionReason) => ADMITTED.has(reason);
/** Denials that a payment registered at the door can resolve. */
export const isChargeableReason = (reason: ReceptionReason) => reason === 'NoPayment' || reason === 'CoverageExpired';

export interface ReceptionReceipt {
  id: number; studentId: number; occurredAt: string; businessDate: string; admitted: boolean; reason: ReceptionReason;
}
export interface ReceptionHistoryItem {
  id: number; studentId: number; studentName: string; occurredAt: string; admitted: boolean; reason: ReceptionReason;
}
export interface ReceptionHistory { businessDate: string; items: ReceptionHistoryItem[]; page: number; pageSize: number; totalCount: number }
export interface ReceptionSummary {
  businessDate: string; totalAttempts: number; admittedAttempts: number; coverageExpiredDenials: number; inactiveStudentDenials: number;
  noPaymentDenials: number; coverageNotStartedDenials: number;
}
export interface ReceptionSettings { warningDays: number }
export interface ReceptionReport {
  from: string; to: string; totalAdmittedVisits: number; previousTotalAdmittedVisits: number; admittedVisitsChange: number;
  hours: Array<{ hour: number; admittedVisits: number }>;
}

export const HISTORY_PAGE_SIZE = 20;
export const MAX_WARNING_DAYS = 3;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const count = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) < 0) throw new Error('Invalid count'); return value as number; };
const signed = (value: unknown) => { if (!Number.isSafeInteger(value)) throw new Error('Invalid number'); return value as number; };
const id = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) <= 0) throw new Error('Invalid id'); return value as number; };
const date = (value: unknown) => { if (!isIsoDate(value)) throw new Error('Invalid date'); return value; };
const timestamp = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
const text = (value: unknown) => { if (typeof value !== 'string') throw new Error('Invalid text'); return value; };
const bool = (value: unknown) => { if (typeof value !== 'boolean') throw new Error('Invalid flag'); return value; };
const reason = (value: unknown): ReceptionReason => {
  if (!RECEPTION_REASONS.includes(value as ReceptionReason)) throw new Error('Invalid reason');
  return value as ReceptionReason;
};
const list = <T,>(value: unknown, item: (value: unknown) => T): T[] => {
  if (!Array.isArray(value)) throw new Error('Invalid list');
  return value.map(item);
};

export function parseReceipt(value: unknown): ReceptionReceipt {
  const r = record(value);
  const parsed = { id: id(r.id), studentId: id(r.studentId), occurredAt: timestamp(r.occurredAt), businessDate: date(r.businessDate), admitted: bool(r.admitted), reason: reason(r.reason) };
  if (parsed.admitted !== isAdmittedReason(parsed.reason)) throw new Error('Inconsistent receipt');
  return parsed;
}

export function parseHistory(value: unknown): ReceptionHistory {
  const h = record(value);
  return {
    businessDate: date(h.businessDate), page: id(h.page), pageSize: id(h.pageSize), totalCount: count(h.totalCount),
    items: list(h.items, (item) => {
      const i = record(item);
      return {
        id: id(i.id), studentId: id(i.studentId), studentName: text(i.studentName), occurredAt: timestamp(i.occurredAt), admitted: bool(i.admitted),
        reason: reason(i.reason),
      };
    }),
  };
}

export function parseSummary(value: unknown): ReceptionSummary {
  const s = record(value);
  return {
    businessDate: date(s.businessDate), totalAttempts: count(s.totalAttempts), admittedAttempts: count(s.admittedAttempts),
    coverageExpiredDenials: count(s.coverageExpiredDenials), inactiveStudentDenials: count(s.inactiveStudentDenials),
    noPaymentDenials: count(s.noPaymentDenials), coverageNotStartedDenials: count(s.coverageNotStartedDenials),
  };
}

export function parseSettings(value: unknown): ReceptionSettings {
  const s = record(value);
  const warningDays = count(s.warningDays);
  if (warningDays > MAX_WARNING_DAYS) throw new Error('Invalid warning days');
  return { warningDays };
}

export function parseReport(value: unknown): ReceptionReport {
  const r = record(value);
  const hours = list(r.hours, (item) => { const h = record(item); return { hour: count(h.hour), admittedVisits: count(h.admittedVisits) }; });
  if (hours.length !== 24 || hours.some((entry, index) => entry.hour !== index)) throw new Error('Invalid hours');
  return {
    from: date(r.from), to: date(r.to), totalAdmittedVisits: count(r.totalAdmittedVisits), previousTotalAdmittedVisits: count(r.previousTotalAdmittedVisits),
    admittedVisitsChange: signed(r.admittedVisitsChange), hours,
  };
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Today's attempts, newest first (Reception:View). */
export function useReceptionHistory(page: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'history', ...identity, page],
    queryFn: async ({ signal }) => parseHistory(await session.privateGet(`/reception/attempts?page=${page}&pageSize=${HISTORY_PAGE_SIZE}`, signal)),
    enabled,
  });
}

/** Daily decision counts (Reception:View). */
export function useReceptionSummary(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'summary', ...identity],
    queryFn: async ({ signal }) => parseSummary(await session.privateGet('/reception/summary', signal)),
    enabled,
  });
}

/** Admitted visits today per hour, compared with yesterday (Reception:View). */
export function useTodayReport(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const today = businessToday();
  return useQuery({
    queryKey: ['reception', 'report', ...identity, today],
    queryFn: async ({ signal }) => parseReport(await session.privateGet(`/reception/report?from=${today}&to=${today}`, signal)),
    enabled,
  });
}

/** Expiry warning settings (Reception:View; saving them needs Reception:Update). */
export function useReceptionSettings(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'settings', ...identity],
    queryFn: async ({ signal }) => parseSettings(await session.privateGet('/reception/settings/warning', signal)),
    enabled,
  });
}

/** Reception writes (CSRF via the session). Every success refreshes all reception reads. */
export function useReceptionMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['reception'] });
  const recordAttempt = useMutation({
    mutationFn: async (studentId: number) => parseReceipt(await session.privatePost(`/reception/students/${studentId}/attempts`, undefined)),
    onSuccess: refresh,
  });
  const saveSettings = useMutation({
    mutationFn: async (warningDays: number) => parseSettings(await session.privatePut('/reception/settings/warning', { warningDays })),
    onSuccess: refresh,
  });
  return { recordAttempt, saveSettings };
}

