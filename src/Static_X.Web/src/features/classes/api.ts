import { useInfiniteQuery, useMutation, useQueries, useQuery, useQueryClient, type InfiniteData } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { ApiError } from '@/lib/http';
import { GUID } from '@/lib/keys';
import { agendaWindow } from './time';

/* Classes, bookings and waitlist: /api/classes (GymAdmin; occupancy and attendance also Trainer), /api/trainer/me/classes (Trainer) and
   /api/student/me/classes (Student). */

/** ClassScheduleResponse: staff agenda item and write receipt. */
export interface StaffClass {
  id: string; name: string; trainerAccountId: string; startsAt: string; endsAt: string;
  capacity: number; room: string | null; isCancelled: boolean; revision: string;
}
/** StudentClassAgendaItemResponse: availability already accounts for live waitlist offers. */
export interface StudentClass { id: string; name: string; startsAt: string; endsAt: string; capacity: number; room: string | null; availableSeats: number }
export interface Occupancy { capacity: number; activeReservationCount: number; availableSeats: number; isCancelled: boolean }
export interface Person { firstName: string; lastName: string }
export interface WaitlistEntry extends Person { entryId: string }
export interface WaitlistPage { items: WaitlistEntry[]; hasMore: boolean; nextEligibleEntryId: string | null }
export interface Booking { classId: string; name: string; startsAt: string; endsAt: string; room: string | null }
export interface Offer { offerId: string; expiresAt: string }
export interface WhatsAppStatus { isVerified: boolean; isPending: boolean }
export interface WhatsAppChallenge { challenge: string; expiresAt: string }

/** Settings sent to POST/PUT /api/classes; instants carry an explicit offset. */
export interface ClassSettings { name: string; trainerAccountId: string; startsAt: string; endsAt: string; capacity: number; room: string | null }

const AGENDA_PAGE_SIZE = 100;
const AGENDA_MAX_PAGES = 10;
const ROSTER_PAGE_SIZE = 50;
export const CLASS_REVISION_HEADER = 'X-Class-Revision';

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const guid = (value: unknown) => {
  if (typeof value !== 'string' || !GUID.test(value)) throw new Error('Invalid id');
  return value.toLowerCase();
};
const text = (value: unknown, max = 450) => {
  if (typeof value !== 'string' || value.length > max) throw new Error('Invalid text');
  return value;
};
const optionalText = (value: unknown) => (value === null || value === undefined ? null : text(value, 120));
const instant = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
const count = (value: unknown, min = 0) => {
  if (!Number.isSafeInteger(value) || (value as number) < min) throw new Error('Invalid count');
  return value as number;
};
const flag = (value: unknown) => {
  if (typeof value !== 'boolean') throw new Error('Invalid flag');
  return value;
};
const items = (value: unknown) => {
  if (!Array.isArray(value)) throw new Error('Invalid items');
  return value as unknown[];
};

export function parseStaffClass(value: unknown): StaffClass {
  const c = record(value);
  return {
    id: guid(c.id), name: text(c.name, 120), trainerAccountId: text(c.trainerAccountId), startsAt: instant(c.startsAt), endsAt: instant(c.endsAt),
    capacity: count(c.capacity, 1), room: optionalText(c.room), isCancelled: flag(c.isCancelled), revision: guid(c.revision),
  };
}

export function parseStudentClass(value: unknown): StudentClass {
  const c = record(value);
  return {
    id: guid(c.id), name: text(c.name, 120), startsAt: instant(c.startsAt), endsAt: instant(c.endsAt),
    capacity: count(c.capacity, 1), room: optionalText(c.room), availableSeats: count(c.availableSeats),
  };
}

export function parseOccupancy(value: unknown): Occupancy {
  const o = record(value);
  return { capacity: count(o.capacity, 1), activeReservationCount: count(o.activeReservationCount), availableSeats: count(o.availableSeats), isCancelled: flag(o.isCancelled) };
}

const parsePerson = (value: unknown): Person => {
  const p = record(value);
  return { firstName: text(p.firstName, 200), lastName: text(p.lastName, 200) };
};

export function parseWaitlistPage(value: unknown): WaitlistPage {
  const p = record(value);
  return {
    items: items(p.items).map((item) => { const e = record(item); return { entryId: guid(e.entryId), ...parsePerson(e) }; }),
    hasMore: flag(p.hasMore),
    nextEligibleEntryId: p.nextEligibleEntryId === null || p.nextEligibleEntryId === undefined ? null : guid(p.nextEligibleEntryId),
  };
}

export function parseBooking(value: unknown): Booking {
  const b = record(value);
  return { classId: guid(b.classId), name: text(b.name, 120), startsAt: instant(b.startsAt), endsAt: instant(b.endsAt), room: optionalText(b.room) };
}

export function parseOffer(value: unknown): Offer {
  const o = record(value);
  return { offerId: guid(o.offerId), expiresAt: instant(o.expiresAt) };
}

/** Agenda pages (`items`, `totalCount`), read until complete within a bounded number of pages. */
async function readAgenda<T>(get: (page: number) => Promise<unknown>, parse: (value: unknown) => T): Promise<T[]> {
  const all: T[] = [];
  for (let page = 1; page <= AGENDA_MAX_PAGES; page += 1) {
    const p = record(await get(page));
    const pageItems = items(p.items).map(parse);
    const total = count(p.totalCount);
    all.push(...pageItems);
    if (pageItems.length < AGENDA_PAGE_SIZE || all.length >= total) break;
  }
  return all;
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

const notFoundAsNull = async <T>(read: () => Promise<T>): Promise<T | null> => {
  try { return await read(); } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
};

/* ───────────── Staff ───────────── */

/** GymAdmin agenda, cancelled occurrences included, for `days` business days from `from`. */
export function useStaffAgenda(from: string, days: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['classes', 'staff', 'agenda', ...identity, from, days],
    queryFn: ({ signal }) => readAgenda(
      (page) => session.privateGet(`/classes?${agendaWindow(from, days)}&page=${page}&pageSize=${AGENDA_PAGE_SIZE}`, signal), parseStaffClass),
  });
}

/** Seat counts per class (no names). One no-store GET per visible occurrence. */
export function useOccupancies(ids: string[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({
    queries: ids.map((id) => ({
      queryKey: ['classes', 'staff', 'occupancy', ...identity, id],
      queryFn: async ({ signal }: { signal: AbortSignal }) => parseOccupancy(await session.privateGet(`/classes/${id}/occupancy`, signal)),
    })),
  });
}

/** Enrollee names (GymAdmin), paged with `hasMore`. */
export function useEnrollees(id: string) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['classes', 'staff', 'enrollees', ...identity, id],
    initialPageParam: 1,
    queryFn: async ({ pageParam, signal }) => {
      const p = record(await session.privateGet(`/classes/${id}/enrollees?page=${pageParam}&pageSize=${ROSTER_PAGE_SIZE}`, signal));
      return { items: items(p.items).map(parsePerson), hasMore: flag(p.hasMore) };
    },
    getNextPageParam: (last, pages) => (last.hasMore ? pages.length + 1 : undefined),
  });
}

/** Active FIFO waitlist (GymAdmin) with the advisory next eligible entry for manual assignment. */
export function useAdminWaitlist(id: string) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['classes', 'staff', 'waitlist', ...identity, id],
    initialPageParam: 1,
    queryFn: async ({ pageParam, signal }) =>
      parseWaitlistPage(await session.privateGet(`/classes/${id}/waitlist?page=${pageParam}&pageSize=${ROSTER_PAGE_SIZE}`, signal)),
    getNextPageParam: (last, pages) => (last.hasMore ? pages.length + 1 : undefined),
  });
}

const revisionHeader = (revision: string) => ({ [CLASS_REVISION_HEADER]: revision.replace(/-/g, '') });

/** Schedule, reschedule, cancel and waitlist assignment; every success refreshes all class queries. */
export function useClassMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['classes'] });
  const schedule = useMutation({
    mutationFn: async (settings: ClassSettings) => parseStaffClass(await session.privatePost('/classes', settings)),
    onSuccess: refresh,
  });
  const reschedule = useMutation({
    mutationFn: async ({ target, settings }: { target: StaffClass; settings: ClassSettings }) =>
      parseStaffClass(await session.privateWriteWithHeaders(`/classes/${target.id}`, 'PUT', settings, revisionHeader(target.revision))),
    onSuccess: refresh,
  });
  const cancel = useMutation({
    mutationFn: async (target: StaffClass) =>
      parseStaffClass(await session.privateWriteWithHeaders(`/classes/${target.id}/cancel`, 'POST', undefined, revisionHeader(target.revision))),
    onSuccess: () => Promise.all([refresh(), queryClient.invalidateQueries({ queryKey: ['notifications'] })]),
  });
  const assign = useMutation({
    mutationFn: async ({ classId, entryId }: { classId: string; entryId: string }) => {
      await session.privatePost(`/classes/${classId}/waitlist/assign`, { expectedEntryId: entryId });
    },
    onSettled: refresh,
  });
  return { schedule, reschedule, cancel, assign };
}


/* ───────────── Trainer ───────────── */

/** ClassAttendanceItemResponse: `present` is null while the student is unmarked. */
export interface AttendanceItem extends Person { studentId: number; present: boolean | null }
export interface AttendancePage { items: AttendanceItem[]; hasMore: boolean }

export function parseAttendancePage(value: unknown): AttendancePage {
  const p = record(value);
  return {
    items: items(p.items).map((item) => {
      const a = record(item);
      if (a.present !== null && typeof a.present !== 'boolean') throw new Error('Invalid attendance');
      return { studentId: count(a.studentId, 1), ...parsePerson(a), present: a.present as boolean | null };
    }),
    hasMore: flag(p.hasMore),
  };
}

/** Classes assigned to the signed-in Trainer in the selected gym (cancelled ones included), `days` days from `from`. */
export function useTrainerAgenda(from: string, days: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['classes', 'trainer', 'agenda', ...identity, from, days],
    queryFn: ({ signal }) => readAgenda(
      (page) => session.privateGet(`/trainer/me/classes?${agendaWindow(from, days)}&page=${page}&pageSize=${AGENDA_PAGE_SIZE}`, signal), parseStaffClass),
  });
}

const attendanceKey = (identity: unknown[], id: string) => ['classes', 'trainer', 'attendance', ...identity, id];

/** Booked students of an assigned, non-cancelled class with their current mark, paged with `hasMore`. */
export function useAttendance(id: string, enabled: boolean) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: attendanceKey(identity, id),
    initialPageParam: 1,
    queryFn: async ({ pageParam, signal }) =>
      parseAttendancePage(await session.privateGet(`/classes/${id}/attendance?page=${pageParam}&pageSize=${ROSTER_PAGE_SIZE}`, signal)),
    getNextPageParam: (last, pages) => (last.hasMore ? pages.length + 1 : undefined),
    enabled,
  });
}

/** Records or corrects one mark (CSRF PUT, allowed from class start); the cached row is updated on success. */
export function useMarkAttendance(id: string) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async ({ studentId, present }: { studentId: number; present: boolean }) => {
      await session.privatePut(`/classes/${id}/attendance/${studentId}`, { present });
    },
    onSuccess: (_, { studentId, present }) => {
      queryClient.setQueryData<InfiniteData<AttendancePage>>(attendanceKey(identity, id), (data) => data && {
        ...data,
        pages: data.pages.map((page) => ({ ...page, items: page.items.map((item) => (item.studentId === studentId ? { ...item, present } : item)) })),
      });
    },
  });
}
/* ───────────── Student ───────────── */

/** Student agenda (requires live coverage): non-cancelled classes with hold-aware available seats. */
export function useStudentAgenda(from: string, days: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['classes', 'student', 'agenda', ...identity, from, days],
    queryFn: ({ signal }) => readAgenda(
      (page) => session.privateGet(`/student/me/classes?${agendaWindow(from, days)}&page=${page}&pageSize=${AGENDA_PAGE_SIZE}`, signal), parseStudentClass),
  });
}

const BOOKING_PAGE_SIZE = 100;
const BOOKING_MAX_PAGES = 5;

/** Own upcoming bookings (no coverage required). */
export function useMyBookings() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['classes', 'student', 'bookings', ...identity],
    queryFn: async ({ signal }) => {
      const all: Booking[] = [];
      for (let page = 1; page <= BOOKING_MAX_PAGES; page += 1) {
        const p = record(await session.privateGet(`/student/me/classes/bookings?page=${page}&pageSize=${BOOKING_PAGE_SIZE}`, signal));
        all.push(...items(p.items).map(parseBooking));
        if (!flag(p.hasMore)) break;
      }
      return all;
    },
  });
}

/** Own waitlist position per class; `null` when not on the list (404). */
export function useWaitlistPositions(ids: string[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({
    queries: ids.map((id) => ({
      queryKey: ['classes', 'student', 'position', ...identity, id],
      queryFn: ({ signal }: { signal: AbortSignal }) => notFoundAsNull(async () => {
        const p = record(await session.privateGet(`/student/me/classes/${id}/waitlist`, signal));
        return count(p.position, 1);
      }),
    })),
  });
}

/** Own live offer per class; `null` when there is none (404). */
export function useWaitlistOffers(ids: string[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({
    queries: ids.map((id) => ({
      queryKey: ['classes', 'student', 'offer', ...identity, id],
      queryFn: ({ signal }: { signal: AbortSignal }) =>
        notFoundAsNull(async () => parseOffer(await session.privateGet(`/student/me/classes/${id}/waitlist/offer`, signal))),
    })),
  });
}

/** Bodyless, CSRF-protected own booking, waitlist and offer actions. */
export function useStudentClassMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['classes', 'student'] });
  const base = (id: string) => `/student/me/classes/${id}`;
  const reserve = useMutation({ mutationFn: async (id: string) => { await session.privatePost(`${base(id)}/booking`, undefined); }, onSettled: refresh });
  const release = useMutation({ mutationFn: async (id: string) => { await session.privateDelete(`${base(id)}/booking`); }, onSettled: refresh });
  const join = useMutation({ mutationFn: async (id: string) => { await session.privatePost(`${base(id)}/waitlist`, undefined); }, onSettled: refresh });
  const leave = useMutation({ mutationFn: async (id: string) => { await session.privateDelete(`${base(id)}/waitlist`); }, onSettled: refresh });
  const confirm = useMutation({
    mutationFn: async ({ classId, offerId }: { classId: string; offerId: string }) => {
      await session.privatePost(`${base(classId)}/waitlist/offers/${offerId}/confirm`, undefined);
    },
    onSettled: refresh,
  });
  const decline = useMutation({
    mutationFn: async ({ classId, offerId }: { classId: string; offerId: string }) => {
      await session.privatePost(`${base(classId)}/waitlist/offers/${offerId}/decline`, undefined);
    },
    onSettled: refresh,
  });
  return { reserve, release, join, leave, confirm, decline };
}

/* ───────────── WhatsApp waitlist notices (per selected gym) ───────────── */

export function useWhatsAppStatus() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['classes', 'student', 'whatsapp', ...identity],
    queryFn: async ({ signal }): Promise<WhatsAppStatus> => {
      const s = record(await session.privateGet('/student/me/waitlist-whatsapp', signal));
      return { isVerified: flag(s.isVerified), isPending: flag(s.isPending) };
    },
  });
}

export function useWhatsAppMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['classes', 'student', 'whatsapp'] });
  const start = useMutation({
    mutationFn: async (phone: string): Promise<WhatsAppChallenge> => {
      const c = record(await session.privatePost('/student/me/waitlist-whatsapp', { phone, authorize: true }));
      return { challenge: text(c.challenge, 128), expiresAt: instant(c.expiresAt) };
    },
    onSettled: refresh,
  });
  const revoke = useMutation({ mutationFn: async () => { await session.privateDelete('/student/me/waitlist-whatsapp'); }, onSettled: refresh });
  return { start, revoke };
}

/** International WhatsApp number as the API validates it: "+" and 2–15 digits, without a leading zero. */
export const WHATSAPP_PHONE = /^\+[1-9][0-9]{1,14}$/;
