import { keepPreviousData, useMutation, useQueries, useQuery } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { FeeStatus } from '@/components/ui/Badge';
import { isIsoDate } from '@/lib/dates';

/** GET /api/classes/attendance/report: present marks per class name (GymAdmin). */
export interface AttendanceReport { from: string; to: string; totalPresent: number; activities: Array<{ activity: string; presentCount: number }> }

export interface MovementMonth { from: string; to: string; registrations: number; deactivations: number; reactivations: number; netActiveChange: number }
/** GET /api/students/movements/report: monthly registrations, deactivations and reactivations (GymAdmin). */
export interface MovementsReport { from: string; to: string; recordingStartedAt: string | null; months: MovementMonth[]; netActiveChange: number }

interface MovementDetailPage {
  page: number; pageSize: number; totalCount: number;
  items: Array<{ studentId: number; studentName: string; date: string; kind: 1 | 2 | 3 }>;
}

export interface RetentionPeriod { from: string; to: string; openingActive: number | null; retainedActive: number | null; retentionPercent: number | null }
/** GET /api/students/retention/report: opening-cohort retention against the previous equal-length period (GymAdmin). */
export interface RetentionReport { recordingStartedAt: string | null; current: RetentionPeriod; previous: RetentionPeriod; changePercentagePoints: number | null }

export interface WeekdayHour { isoWeekday: number; hour: number; admittedVisits: number; dateCount: number; averageAdmittedVisits: number | null }
/** GET /api/reception/report: admitted visits per day, hour and weekday-hour (GymAdmin). */
export interface PeakHoursReport {
  from: string; to: string; totalAdmittedVisits: number; previousFrom: string; previousTo: string; previousTotalAdmittedVisits: number;
  admittedVisitsChange: number; hours: Array<{ hour: number; admittedVisits: number }>; weekdayHours: WeekdayHour[];
}

export type RiskLevel = 'high' | 'medium';
export interface DropoutRiskItem {
  studentId: number; studentName: string; lastVisitDate: string | null; weeklyVisits: number[]; paymentStatus: FeeStatus;
  coverageEndExclusive: string | null; riskLevel: RiskLevel;
}
/** GET /api/students/dropout-risk/report: active fichas whose visits dropped over the last 28 completed days (GymAdmin). */
export interface DropoutRiskPage { from: string; to: string; page: number; pageSize: number; totalCount: number; items: DropoutRiskItem[] }

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
function list<T>(value: unknown, item: (value: unknown) => T): T[] {
  if (!Array.isArray(value)) throw new Error('Invalid list');
  return value.map(item);
}
const count = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) < 0) throw new Error('Invalid count'); return value as number; };
const signed = (value: unknown) => { if (!Number.isSafeInteger(value)) throw new Error('Invalid number'); return value as number; };
const id = (value: unknown) => { if (!Number.isSafeInteger(value) || (value as number) <= 0) throw new Error('Invalid id'); return value as number; };
const date = (value: unknown) => { if (!isIsoDate(value)) throw new Error('Invalid date'); return value; };
const optional = <T>(value: unknown, parse: (value: unknown) => T) => (value === null || value === undefined ? null : parse(value));
const decimal = (value: unknown) => { if (typeof value !== 'number' || !Number.isFinite(value)) throw new Error('Invalid decimal'); return value; };
const text = (value: unknown) => { if (typeof value !== 'string') throw new Error('Invalid text'); return value; };
const timestamp = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
const feeStatus = (value: unknown): FeeStatus => {
  if (value !== 0 && value !== 1 && value !== 2 && value !== 3) throw new Error('Invalid payment status');
  return value;
};

export function parseAttendanceReport(value: unknown): AttendanceReport {
  const r = record(value);
  return {
    from: date(r.from), to: date(r.to), totalPresent: count(r.totalPresent),
    activities: list(r.activities, (item) => { const a = record(item); return { activity: text(a.activity), presentCount: count(a.presentCount) }; }),
  };
}

export function parseMovementsReport(value: unknown): MovementsReport {
  const r = record(value);
  return {
    from: date(r.from), to: date(r.to), recordingStartedAt: optional(r.recordingStartedAt, timestamp), netActiveChange: signed(r.netActiveChange),
    months: list(r.months, (item) => {
      const m = record(item);
      return {
        from: date(m.from), to: date(m.to), registrations: count(m.registrations), deactivations: count(m.deactivations),
        reactivations: count(m.reactivations), netActiveChange: signed(m.netActiveChange),
      };
    }),
  };
}

function parseMovementDetails(value: unknown): MovementDetailPage {
  const r = record(value);
  return {
    page: id(r.page), pageSize: id(r.pageSize), totalCount: count(r.totalCount),
    items: list(r.items, (value) => {
      const item = record(value);
      if (item.kind !== 1 && item.kind !== 2 && item.kind !== 3) throw new Error('Invalid movement kind');
      return { studentId: id(item.studentId), studentName: text(item.studentName), date: date(item.date), kind: item.kind };
    }),
  };
}

function parseRetentionPeriod(value: unknown): RetentionPeriod {
  const p = record(value);
  return {
    from: date(p.from), to: date(p.to), openingActive: optional(p.openingActive, count), retainedActive: optional(p.retainedActive, count),
    retentionPercent: optional(p.retentionPercent, decimal),
  };
}

export function parseRetentionReport(value: unknown): RetentionReport {
  const r = record(value);
  return {
    recordingStartedAt: optional(r.recordingStartedAt, timestamp), current: parseRetentionPeriod(r.current), previous: parseRetentionPeriod(r.previous),
    changePercentagePoints: optional(r.changePercentagePoints, decimal),
  };
}

export function parsePeakHoursReport(value: unknown): PeakHoursReport {
  const r = record(value);
  const hours = list(r.hours, (item) => { const h = record(item); return { hour: count(h.hour), admittedVisits: count(h.admittedVisits) }; });
  if (hours.length !== 24 || hours.some((entry, index) => entry.hour !== index)) throw new Error('Invalid hours');
  const weekdayHours = list(r.weekdayHours, (item) => {
    const w = record(item);
    return {
      isoWeekday: count(w.isoWeekday), hour: count(w.hour), admittedVisits: count(w.admittedVisits), dateCount: count(w.dateCount),
      averageAdmittedVisits: optional(w.averageAdmittedVisits, decimal),
    };
  });
  if (weekdayHours.length !== 168 || weekdayHours.some((entry, index) => entry.isoWeekday !== Math.floor(index / 24) + 1 || entry.hour !== index % 24)) {
    throw new Error('Invalid weekday hours');
  }
  return {
    from: date(r.from), to: date(r.to), totalAdmittedVisits: count(r.totalAdmittedVisits), previousFrom: date(r.previousFrom), previousTo: date(r.previousTo),
    previousTotalAdmittedVisits: count(r.previousTotalAdmittedVisits), admittedVisitsChange: signed(r.admittedVisitsChange), hours, weekdayHours,
  };
}

export function parseDropoutRisk(value: unknown): DropoutRiskPage {
  const r = record(value);
  return {
    from: date(r.from), to: date(r.to), page: id(r.page), pageSize: id(r.pageSize), totalCount: count(r.totalCount),
    items: list(r.items, (item) => {
      const s = record(item);
      const weeklyVisits = list(s.weeklyVisits, count);
      if (weeklyVisits.length !== 4) throw new Error('Invalid weekly visits');
      if (s.riskLevel !== 'high' && s.riskLevel !== 'medium') throw new Error('Invalid risk level');
      return {
        studentId: id(s.studentId), studentName: text(s.studentName), lastVisitDate: optional(s.lastVisitDate, date), weeklyVisits,
        paymentStatus: feeStatus(s.paymentStatus), coverageEndExclusive: optional(s.coverageEndExclusive, date), riskLevel: s.riskLevel,
      };
    }),
  };
}

function useIdentity() {
  const { session, state } = useSession();
  return { session, identity: state.status === 'authenticated' ? accountKey(state.account) : [] };
}

const range = (from: string, to: string) => `from=${from}&to=${to}`;

/** Class attendance by activity for an inclusive range (1–366 days). */
export function useAttendanceReport(from: string, to: string, enabled = true) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'attendance', ...identity, from, to],
    queryFn: async ({ signal }) => parseAttendanceReport(await session.privateGet(`/classes/attendance/report?${range(from, to)}`, signal)),
    enabled,
  });
}

/** One attendance report per month bucket, for the monthly chart by activity. */
export function useAttendanceExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: ({ from, to }: { from: string; to: string }) => session.privateDownload('/classes/attendance/report/export',
      { from, to }, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json'),
  });
}

export function useAttendanceMonths(ranges: Array<{ from: string; to: string }>, enabled = true) {
  const { session, identity } = useIdentity();
  return useQueries({
    queries: ranges.map(({ from, to }) => ({
      queryKey: ['reports', 'attendance', ...identity, from, to],
      queryFn: async ({ signal }: { signal: AbortSignal }) => parseAttendanceReport(await session.privateGet(`/classes/attendance/report?${range(from, to)}`, signal)),
      enabled,
    })),
  });
}

/** Monthly roster movements for an inclusive range (1–366 days). */
export function useMovementsReport(from: string, to: string, enabled = true) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'movements', ...identity, from, to],
    queryFn: async ({ signal }) => parseMovementsReport(await session.privateGet(`/students/movements/report?${range(from, to)}`, signal)),
    enabled,
  });
}

export function useMovementDetails(from: string, to: string, page: number) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'movement-detail', ...identity, from, to, page],
    queryFn: async ({ signal }) => parseMovementDetails(await session.privateGet(
      `/students/movements/report/detail?${range(from, to)}&page=${page}&pageSize=20`, signal)),
  });
}

export function useMovementsExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: ({ from, to }: { from: string; to: string }) => session.privateDownload('/students/movements/report/export',
      { from, to }, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json'),
  });
}

/** Opening-cohort retention for an inclusive range of completed days. */
export function useRetentionReport(from: string, to: string, enabled = true) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'retention', ...identity, from, to],
    queryFn: async ({ signal }) => parseRetentionReport(await session.privateGet(`/students/retention/report?${range(from, to)}`, signal)),
    enabled,
  });
}

export function useRetentionExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: ({ from, to }: { from: string; to: string }) => session.privateDownload('/students/retention/report/export',
      { from, to }, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json'),
  });
}

/** Admitted reception visits by weekday and hour for an inclusive range (1–366 days). */
export function usePeakHoursReport(from: string, to: string, enabled = true) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'peak-hours', ...identity, from, to],
    queryFn: async ({ signal }) => parsePeakHoursReport(await session.privateGet(`/reception/report?${range(from, to)}`, signal)),
    enabled,
  });
}

export function usePeakHoursExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: ({ from, to }: { from: string; to: string }) => session.privateDownload('/reception/report/export',
      { from, to }, 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json'),
  });
}

/** One page of active fichas whose visits dropped (page size 1–100). */
export function useDropoutRisk(page: number, pageSize: number) {
  const { session, identity } = useIdentity();
  return useQuery({
    queryKey: ['reports', 'dropout-risk', ...identity, page, pageSize],
    queryFn: async ({ signal }) => parseDropoutRisk(await session.privateGet(`/students/dropout-risk/report?page=${page}&pageSize=${pageSize}`, signal)),
    placeholderData: keepPreviousData,
  });
}
