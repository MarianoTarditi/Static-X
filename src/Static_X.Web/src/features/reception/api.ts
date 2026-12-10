import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { parsePayment, type Payment } from '@/features/payments/api';
import { businessToday, isIsoDate } from '@/lib/dates';
import { ApiError } from '@/lib/http';
import { GUID } from '@/lib/keys';

/*
 * Contracts from BLL/DTOs/Reception (Docs/Reception.md). Reasons, offline kinds and dispositions travel as enum
 * names (strings); money is integer ARS cents; business dates are yyyy-MM-dd in Buenos Aires.
 */

export const RECEPTION_REASONS = [
  'InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage',
  'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException', 'DayPass',
] as const;
export type ReceptionReason = (typeof RECEPTION_REASONS)[number];

/** Admitted reasons: current rules plus historical grace, exception and day pass admissions. */
const ADMITTED: ReadonlySet<ReceptionReason> = new Set(['PaidCoverage', 'CoverageExpiringSoon', 'GracePeriod', 'AuthorizedException', 'DayPass']);
export const isAdmittedReason = (reason: ReceptionReason) => ADMITTED.has(reason);
/** Denials that a payment registered at the door can resolve (the API links payments only to these). */
export const isChargeableReason = (reason: ReceptionReason) => reason === 'NoPayment' || reason === 'CoverageExpired';

export interface ReceptionReceipt {
  id: number; studentId: number; occurredAt: string; businessDate: string; admitted: boolean; reason: ReceptionReason;
}
export interface ReceptionHistoryItem {
  id: number; studentId: number; studentName: string; occurredAt: string; admitted: boolean; reason: ReceptionReason; linkedPaymentId: number | null;
}
export interface ReceptionHistory { businessDate: string; items: ReceptionHistoryItem[]; page: number; pageSize: number; totalCount: number }
export interface ReceptionSummary {
  businessDate: string; totalAttempts: number; admittedAttempts: number; coverageExpiredDenials: number; inactiveStudentDenials: number;
  noPaymentDenials: number; coverageNotStartedDenials: number; doorCollectedCents: number; currentOccupancy: number;
}
export interface ReceptionOccupant { visitId: number; studentId: number; studentName: string; enteredAt: string }
export interface ReceptionSettings { graceDays: number; warningDays: number }
export interface ReceptionDevice { id: string; name: string; lastContactAt: string | null; revokedAt: string | null; isOnline: boolean }
export interface ReceptionDeviceRegistration { id: string; token: string }
export type OfflineKind = 'Entry' | 'Exit';
export type OfflineDisposition = 'Acknowledged' | 'Discarded';
export interface OfflineRecord {
  id: number; deviceId: string; eventId: string; studentId: number; kind: OfflineKind; capturedAt: string; receivedAt: string;
  disposition: OfflineDisposition | null; reviewedAt: string | null;
}
export interface ReceptionReport {
  from: string; to: string; totalAdmittedVisits: number; previousTotalAdmittedVisits: number; admittedVisitsChange: number;
  hours: Array<{ hour: number; admittedVisits: number }>;
}
export interface ReceptionPass { pass: string; expiresAt: string }

export const HISTORY_PAGE_SIZE = 20;
/** Fixed server page sizes for occupants, devices and pending offline records. */
export const SERVER_PAGE_SIZE = 50;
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
const optionalTimestamp = (value: unknown) => (value === null || value === undefined ? null : timestamp(value));
const text = (value: unknown) => { if (typeof value !== 'string') throw new Error('Invalid text'); return value; };
const guid = (value: unknown) => { if (typeof value !== 'string' || !GUID.test(value)) throw new Error('Invalid identifier'); return value.toLowerCase(); };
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
        reason: reason(i.reason), linkedPaymentId: i.linkedPaymentId === null || i.linkedPaymentId === undefined ? null : id(i.linkedPaymentId),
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
    doorCollectedCents: count(s.doorCollectedCents), currentOccupancy: count(s.currentOccupancy),
  };
}

export function parseOccupant(value: unknown): ReceptionOccupant {
  const o = record(value);
  return { visitId: id(o.visitId), studentId: id(o.studentId), studentName: text(o.studentName), enteredAt: timestamp(o.enteredAt) };
}

export function parseSettings(value: unknown): ReceptionSettings {
  const s = record(value);
  const warningDays = count(s.warningDays);
  if (warningDays > MAX_WARNING_DAYS) throw new Error('Invalid warning days');
  return { graceDays: count(s.graceDays), warningDays };
}

export function parseDevice(value: unknown): ReceptionDevice {
  const d = record(value);
  return { id: guid(d.id), name: text(d.name), lastContactAt: optionalTimestamp(d.lastContactAt), revokedAt: optionalTimestamp(d.revokedAt), isOnline: bool(d.isOnline) };
}

export function parseRegistration(value: unknown): ReceptionDeviceRegistration {
  const r = record(value);
  if (typeof r.token !== 'string' || !r.token) throw new Error('Invalid token');
  return { id: guid(r.id), token: r.token };
}

export function parseOfflineRecord(value: unknown): OfflineRecord {
  const o = record(value);
  if (o.kind !== 'Entry' && o.kind !== 'Exit') throw new Error('Invalid kind');
  const disposition = o.disposition === null || o.disposition === undefined ? null : o.disposition;
  if (disposition !== null && disposition !== 'Acknowledged' && disposition !== 'Discarded') throw new Error('Invalid disposition');
  return {
    id: id(o.id), deviceId: guid(o.deviceId), eventId: guid(o.eventId), studentId: id(o.studentId), kind: o.kind,
    capturedAt: timestamp(o.capturedAt), receivedAt: timestamp(o.receivedAt), disposition, reviewedAt: optionalTimestamp(o.reviewedAt),
  };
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

export function parsePass(value: unknown): ReceptionPass {
  const p = record(value);
  if (typeof p.pass !== 'string' || !p.pass) throw new Error('Invalid pass');
  return { pass: p.pass, expiresAt: timestamp(p.expiresAt) };
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Today's attempts, newest first (selected GymAdmin only). */
export function useReceptionHistory(page: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'history', ...identity, page],
    queryFn: async ({ signal }) => parseHistory(await session.privateGet(`/reception/attempts?page=${page}&pageSize=${HISTORY_PAGE_SIZE}`, signal)),
    enabled,
  });
}

/** Daily counts, door collections and current occupancy (selected GymAdmin only). */
export function useReceptionSummary(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'summary', ...identity],
    queryFn: async ({ signal }) => parseSummary(await session.privateGet('/reception/summary', signal)),
    enabled,
  });
}

/** Admitted visits today per hour, compared with yesterday (selected GymAdmin only). */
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

/** Open visits, 50 per page by student id (selected staff). */
export function useOccupants() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['reception', 'occupants', ...identity],
    initialPageParam: 0,
    queryFn: async ({ pageParam, signal }) => list(await session.privateGet(`/reception/occupants?afterStudentId=${pageParam}`, signal), parseOccupant),
    getNextPageParam: (last) => (last.length === SERVER_PAGE_SIZE ? last[last.length - 1]!.studentId : undefined),
  });
}

/** Expiry warning settings (selected GymAdmin only). */
export function useReceptionSettings(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'settings', ...identity],
    queryFn: async ({ signal }) => parseSettings(await session.privateGet('/reception/settings/grace-period', signal)),
    enabled,
  });
}

/** Registered reception tablets, 50 per page (selected GymAdmin only). */
export function useDevices(page: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['reception', 'devices', ...identity, page],
    queryFn: async ({ signal }) => list(await session.privateGet(`/reception/devices?page=${page}`, signal), parseDevice),
    enabled,
  });
}

/** Offline observations pending review, 50 per page by id (selected staff). */
export function useOfflineRecords() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['reception', 'offline', ...identity],
    initialPageParam: 0,
    queryFn: async ({ pageParam, signal }) => list(await session.privateGet(`/reception/offline-records?afterId=${pageParam}`, signal), parseOfflineRecord),
    getNextPageParam: (last) => (last.length === SERVER_PAGE_SIZE ? last[last.length - 1]!.id : undefined),
  });
}

/** Newest payment in the ficha's ledger registered at or after `since`; the only kind the API can link to an attempt. */
export function newestPaymentSince(history: Payment[], since: string): Payment | null {
  const from = Date.parse(since);
  return history.find((payment) => !payment.isVoid && payment.registeredAt !== null && Date.parse(payment.registeredAt) >= from) ?? null;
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
  const redeemPass = useMutation({
    mutationFn: async (pass: string) => parseReceipt(await session.privatePost('/reception/qr/attempts', { pass })),
    onSuccess: refresh,
  });
  /**
   * Finds the payment just registered for a denied attempt and links it (idempotent on the API). Returns null when
   * no new payment exists; `linked` is false when the API refuses the attribution (409) but the payment exists.
   */
  const linkNewPayment = useMutation({
    mutationFn: async (attempt: ReceptionReceipt): Promise<{ payment: Payment; linked: boolean } | null> => {
      const value = await session.privateGet(`/payments/students/${attempt.studentId}?page=1&pageSize=5`, new AbortController().signal);
      const payment = newestPaymentSince(list(value, parsePayment), attempt.occurredAt);
      if (!payment) return null;
      try {
        await session.privatePut(`/reception/attempts/${attempt.id}/payments/${payment.id}`, undefined);
        return { payment, linked: true };
      } catch (error) {
        if (error instanceof ApiError && error.status === 409) return { payment, linked: false };
        throw error;
      }
    },
    onSuccess: () => { void refresh(); void queryClient.invalidateQueries({ queryKey: ['payments'] }); },
  });
  const recordExit = useMutation({
    mutationFn: async (visitId: number) => { await session.privatePut(`/reception/visits/${visitId}/exit`, undefined); },
    onSuccess: refresh,
  });
  const saveSettings = useMutation({
    mutationFn: async (warningDays: number) => parseSettings(await session.privatePut('/reception/settings/grace-period', { graceDays: 0, warningDays })),
    onSuccess: refresh,
  });
  const registerDevice = useMutation({
    mutationFn: async (name: string) => parseRegistration(await session.privatePost('/reception/devices', { name })),
    onSuccess: refresh,
  });
  const revokeDevice = useMutation({
    mutationFn: async (deviceId: string) => { await session.privateDelete(`/reception/devices/${deviceId}`); },
    onSuccess: refresh,
  });
  const reviewOffline = useMutation({
    mutationFn: async ({ recordId, disposition }: { recordId: number; disposition: OfflineDisposition }) =>
      parseOfflineRecord(await session.privatePut(`/reception/offline-records/${recordId}/review`, { disposition })),
    onSuccess: refresh,
  });
  return { recordAttempt, redeemPass, linkNewPayment, recordExit, saveSettings, registerDevice, revokeDevice, reviewOffline };
}

/** Issues the student's own single-use 30-second entry pass. */
export function useIssuePass() {
  const { session } = useSession();
  return useMutation({ mutationFn: async () => parsePass(await session.privatePost('/student/me/reception/pass', undefined)) });
}
