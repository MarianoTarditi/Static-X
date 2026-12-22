import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { FeeStatus } from '@/components/ui/Badge';
import { PaymentMethod } from '@/features/payments/fees';
import { isIsoDate } from '@/lib/dates';
import { ApiError, errorMessage } from '@/lib/http';
import { optionalTimestamp } from '@/features/trainers/api';

/** StudentResponse contract (API property names are Spanish domain terms kept as-is). */
export interface Student { id: number; nombre: string; apellido: string; email: string; activo: boolean }
/** Ficha fields; `dni` is sent only when creating and is never read back. */
export interface StudentInput { nombre: string; apellido: string; email: string; dni?: string }
export type StudentFilter = 'active' | 'inactive' | 'all';
export type RosterSort = 'Student' | 'CoverageEnd' | 'LastPayment';

/** StudentRosterAppAccessState machine values (serialized as strings by the roster and profile endpoints). */
export const APP_ACCESS_STATES = ['NoAccount', 'PendingInvitation', 'Active', 'InactiveFicha', 'AccessSuspended', 'InvitationExpired'] as const;
export type AppAccessState = (typeof APP_ACCESS_STATES)[number];

/** StudentRosterRowResponse contract: the ficha plus coverage and app admission. Dates are ISO business dates. */
export interface RosterStudent extends Student {
  paymentStatus: FeeStatus;
  paidThrough: string | null;
  lastPaidOn: string | null;
  lastPaymentMethod: PaymentMethod | null;
  appAccessState: AppAccessState;
  /** Persisted dates behind the access state: activation, latest invitation send and ficha registration. */
  accessActivatedAt: string | null;
  lastInvitedAt: string | null;
  registeredOn: string | null;
  /** True when the gym suspended this app access and reactivating it restores the login (otherwise it needs no gym action). */
  accessRestorable: boolean;
  /** True once the person registered (accepted invitation or account): the row belongs to Alumnos, never to Fichas. */
  registered: boolean;
  /** The assigned trainer account, if any (StudentRosterRowResponse.TrainerAccountId). */
  trainerAccountId: string | null;
  /** The assigned trainer's display name (first and last name, or email), resolvable by every staff role. */
  trainerName?: string | null;
  /** True when the ficha has at least one routine. */
  hasRoutine?: boolean;
  /** True when the ficha has a DNI for reception check-in; the DNI itself is never returned. */
  hasDni?: boolean;
  /** True when an account is linked to the ficha (accountLinked); only account-free fichas can be deleted. */
  accountLinked?: boolean;
}
/** «Eliminar ficha»: only a never-registered ficha without any linked account. */
export const canDeleteFicha = (student: RosterStudent) => !student.registered && student.accountLinked !== true &&
  (student.appAccessState === 'NoAccount' || student.appAccessState === 'InactiveFicha');
/** True for a registered student the gym unenrolled (or a legacy inactive ficha): «Reactivar alumno» restores the access. */
export const canReactivateStudent = (student: RosterStudent) =>
  student.registered && (!student.activo || (student.appAccessState === 'AccessSuspended' && student.accessRestorable));
/** True for a registered student that can still be unenrolled («Dar de baja»); a registered ficha is never deactivated. */
export const canUnenroll = (student: RosterStudent) => student.registered && !canReactivateStudent(student);
export interface RosterPage { items: RosterStudent[]; page: number; pageSize: number; totalCount: number; businessDate: string }
/** StudentProfileResponse: roster fields plus the current trainer assignment and the recorded registration date. */
export interface StudentProfile {
  student: RosterStudent; businessDate: string; trainerAccountId: string | null; registeredOn: string | null;
}
export interface RosterFilters { page: number; pageSize?: number; search?: string; filter: StudentFilter; paymentStatus?: FeeStatus | null; appAccess?: AppAccessState | null; routineReviewDue?: boolean; sort?: RosterSort; descending?: boolean; /** true: ever-registered students (Alumnos); false: fichas without an accepted account (Fichas). */ registered?: boolean; /** GymAdmin only: the assigned trainer's account id. */ trainer?: string | null; /** Routine presence: 'any' keeps fichas with routines, 'none' those without any. */ routine?: RosterRoutineFilter | null }
export type RosterRoutineFilter = 'any' | 'none';

export const STUDENT_PAGE_SIZE = 20;
/** Maximum fichas per Excel export (Docs/StudentRosterExport.md). */
export const EXPORT_LIMIT = 200;
export const EXPORT_FILE_NAME = 'alumnos.xlsx';
const SPREADSHEET = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';

/** PaymentStatus and PaymentMethod travel as enum names on the roster (JsonStringEnumConverter on the DTO). */
const STATUS_NAME: Record<FeeStatus, string> = {
  [FeeStatus.NoPayments]: 'NoPayments', [FeeStatus.Current]: 'Current', [FeeStatus.ExpiringSoon]: 'ExpiringSoon', [FeeStatus.Expired]: 'Expired',
};
const STATUS_BY_NAME: Record<string, FeeStatus> = Object.fromEntries(Object.entries(STATUS_NAME).map(([value, name]) => [name, Number(value) as FeeStatus]));
const METHOD_BY_NAME: Record<string, PaymentMethod> = { Cash: PaymentMethod.Cash, Transfer: PaymentMethod.Transfer, Card: PaymentMethod.Card };

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const optionalDate = (value: unknown) => {
  if (value === null || value === undefined) return null;
  if (!isIsoDate(value)) throw new Error('Invalid date');
  return value;
};

export function parseStudent(value: unknown): Student {
  const s = record(value);
  if (!Number.isSafeInteger(s.id) || (s.id as number) <= 0 || typeof s.nombre !== 'string' || typeof s.apellido !== 'string' ||
    typeof s.email !== 'string' || typeof s.activo !== 'boolean') throw new Error('Invalid student');
  return { id: s.id as number, nombre: s.nombre, apellido: s.apellido, email: s.email, activo: s.activo };
}

export function parseRosterStudent(value: unknown): RosterStudent {
  const s = record(value);
  const student = parseStudent(s);
  const paymentStatus = typeof s.paymentStatus === 'string' ? STATUS_BY_NAME[s.paymentStatus] : undefined;
  if (paymentStatus === undefined) throw new Error('Invalid payment status');
  if (typeof s.appAccessState !== 'string' || !(APP_ACCESS_STATES as readonly string[]).includes(s.appAccessState)) throw new Error('Invalid app access');
  let lastPaymentMethod: PaymentMethod | null = null;
  if (s.lastPaymentMethod !== null && s.lastPaymentMethod !== undefined) {
    const method = typeof s.lastPaymentMethod === 'string' ? METHOD_BY_NAME[s.lastPaymentMethod] : undefined;
    if (method === undefined) throw new Error('Invalid payment method');
    lastPaymentMethod = method;
  }
  return {
    ...student, paymentStatus, paidThrough: optionalDate(s.paidThrough), lastPaidOn: optionalDate(s.lastPaidOn), lastPaymentMethod,
    appAccessState: s.appAccessState as AppAccessState,
    accessActivatedAt: optionalTimestamp(s.accessActivatedAt), lastInvitedAt: optionalTimestamp(s.lastInvitedAt), registeredOn: optionalDate(s.registeredOn),
    accessRestorable: s.accessRestorable === true, registered: s.registered === true, accountLinked: s.accountLinked === true,
    trainerAccountId: typeof s.trainerAccountId === 'string' && s.trainerAccountId.trim() ? s.trainerAccountId : null,
    trainerName: typeof s.trainerName === 'string' && s.trainerName.trim() ? s.trainerName.trim() : null,
    hasRoutine: s.hasRoutine === true, hasDni: s.hasDni === true,
  };
}

export function parseRosterPage(value: unknown): RosterPage {
  const p = record(value);
  if (!Array.isArray(p.items) || !Number.isSafeInteger(p.page) || !Number.isSafeInteger(p.pageSize) || !Number.isSafeInteger(p.totalCount) ||
    (p.pageSize as number) < 1 || (p.totalCount as number) < 0 || !isIsoDate(p.businessDate)) throw new Error('Invalid page');
  return {
    items: p.items.map(parseRosterStudent), page: p.page as number, pageSize: p.pageSize as number, totalCount: p.totalCount as number,
    businessDate: p.businessDate,
  };
}

export function parseProfile(value: unknown): StudentProfile {
  const p = record(value);
  if (!isIsoDate(p.businessDate)) throw new Error('Invalid profile');
  let trainerAccountId: string | null = null;
  if (p.trainerAccountId !== null && p.trainerAccountId !== undefined) {
    if (typeof p.trainerAccountId !== 'string' || !p.trainerAccountId.trim() || p.trainerAccountId.length > 450) throw new Error('Invalid profile');
    trainerAccountId = p.trainerAccountId;
  }
  return {
    student: parseRosterStudent(p.student), businessDate: p.businessDate, trainerAccountId, registeredOn: optionalDate(p.registeredOn),
  };
}

/** Emails are stored normalized (upper case); show them in lower case for readability. */
export const displayEmail = (email: string) => email.toLocaleLowerCase('es-AR');

export const fullName = (student: Pick<Student, 'nombre' | 'apellido'>) => `${student.nombre} ${student.apellido}`.trim();

/** Builds the GET /api/students/roster query string. Each state filter carries a single machine value. */
export function rosterPath(options: RosterFilters) {
  const params = new URLSearchParams({ page: String(options.page), pageSize: String(options.pageSize ?? STUDENT_PAGE_SIZE) });
  const search = options.search?.trim();
  if (search) params.set('search', search);
  if (options.filter !== 'all') params.set('activo', String(options.filter === 'active'));
  if (options.paymentStatus !== null && options.paymentStatus !== undefined) params.set('paymentStatus', STATUS_NAME[options.paymentStatus]);
  if (options.appAccess) params.set('appAccessState', options.appAccess);
  if (options.routineReviewDue) params.set('routineReviewDue', 'true');
  if (options.registered !== undefined) params.set('registered', String(options.registered));
  if (options.trainer) params.set('trainer', options.trainer);
  if (options.routine) params.set('routine', options.routine);
  if (options.sort && options.sort !== 'CoverageEnd') params.set('sort', options.sort);
  if (options.descending) params.set('descending', 'true');
  return `/students/roster?${params.toString()}`;
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Staff roster page (GymAdmin and Trainer: the whole gym), ordered by the selected column. */
export function useRoster(options: RosterFilters, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'roster', ...identity, options.filter, options.search?.trim() ?? '', options.paymentStatus ?? null, options.appAccess ?? null, options.page, options.routineReviewDue ?? false, options.sort ?? 'CoverageEnd', options.descending ?? false, options.registered ?? null, options.trainer ?? null, options.routine ?? null, options.pageSize ?? null],
    queryFn: async ({ signal }) => parseRosterPage(await session.privateGet(rosterPath(options), signal)),
    placeholderData: keepPreviousData,
    enabled,
  });
}

/** Total count for a ficha state and optional system state (pageSize=1), used by the segmented control. */
export function useRosterCount(filter: StudentFilter, registered?: boolean, appAccess?: AppAccessState, trainer?: string | null, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'count', ...identity, filter, registered ?? null, appAccess ?? null, trainer ?? null],
    queryFn: async ({ signal }) => parseRosterPage(await session.privateGet(rosterPath({ page: 1, pageSize: 1, filter, registered, appAccess, trainer }), signal)).totalCount,
    enabled,
  });
}

/** Basic ficha (GET /api/students/{id}); kept for screens that only need the name and state. */
export function useStudent(id: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'detail', ...identity, id],
    queryFn: async ({ signal }) => parseStudent(await session.privateGet(`/students/${id}`, signal)),
    enabled: Number.isSafeInteger(id) && id > 0,
  });
}

/** Ficha with coverage and app admission (GET /api/students/{id}/profile). */
export function useStudentProfile(id: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'profile', ...identity, id],
    queryFn: async ({ signal }) => parseProfile(await session.privateGet(`/students/${id}/profile`, signal)),
    enabled: Number.isSafeInteger(id) && id > 0,
  });
}

/** Create, update, deactivate, reactivate and unenroll; every success refreshes all student queries. */
export function useStudentMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => Promise.all(['students', 'dashboard', 'reports'].map((key) => queryClient.invalidateQueries({ queryKey: [key] })));
  const create = useMutation({
    mutationFn: async (input: StudentInput) => parseStudent(await session.privatePost('/students', input)),
    onSuccess: refresh,
  });
  const update = useMutation({
    mutationFn: async ({ id, input }: { id: number; input: StudentInput }) =>
      parseStudent(await session.privatePut(`/students/${id}`, { nombre: input.nombre, apellido: input.apellido, email: input.email })),
    onSuccess: refresh,
  });
  const deactivate = useMutation({
    mutationFn: async (id: number) => parseStudent(await session.privatePatch(`/students/${id}/deactivate`)),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: async (id: number) => { await session.privateDelete(`/students/${id}`); },
    onSuccess: refresh,
  });
  const reactivate = useMutation({
    mutationFn: async (id: number) => parseStudent(await session.privatePatch(`/students/${id}/reactivate`)),
    onSuccess: refresh,
  });
  /** Unenrolls a registered student (PATCH /students/{id}/unenroll): suspends its access and deactivates its ficha, keeping its history. */
  const unenroll = useMutation({
    mutationFn: async (id: number) => parseStudent(await session.privatePatch(`/students/${id}/unenroll`)),
    onSuccess: refresh,
  });
  return { create, update, deactivate, reactivate, unenroll, remove };
}

/* ---- Trainer assignment (GymAdmin): Docs/StudentTrainerAssignments.md ---- */

export function parseTrainerAssignment(value: unknown): string | null {
  const a = record(value);
  if (a.trainerAccountId === null || a.trainerAccountId === undefined) return null;
  if (typeof a.trainerAccountId !== 'string' || !a.trainerAccountId.trim() || a.trainerAccountId.length > 450) throw new Error('Invalid assignment');
  return a.trainerAccountId;
}

export function useTrainerAssignment(studentId: number, enabled: boolean) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'trainer', ...identity, studentId],
    queryFn: async ({ signal }) => parseTrainerAssignment(await session.privateGet(`/students/${studentId}/trainer`, signal)),
    enabled: enabled && Number.isSafeInteger(studentId) && studentId > 0,
  });
}

/** Trainer assignment writes (CSRF); each success refreshes the ficha's assignment. */
export function useAssignmentMutations(studentId: number) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = (kind: 'trainer') => queryClient.invalidateQueries({ queryKey: ['students', kind] });
  const assignTrainer = useMutation({
    mutationFn: async (trainerAccountId: string) => { await session.privatePut(`/students/${studentId}/trainer`, { trainerAccountId }); },
    onSuccess: () => refresh('trainer'),
  });
  const clearTrainer = useMutation({
    mutationFn: async () => { await session.privateDelete(`/students/${studentId}/trainer`); },
    onSuccess: () => refresh('trainer'),
  });
  return { assignTrainer, clearTrainer };
}

export function trainerAssignmentError(error: unknown): string {
  if (error instanceof ApiError && error.status === 404) return 'Ese entrenador ya no está disponible o la ficha no existe. Actualizá la página y probá de nuevo.';
  if (error instanceof ApiError && error.status === 400) return 'Elegí un entrenador de la lista.';
  return errorMessage(error);
}

/* ---- Excel export (GymAdmin): Docs/StudentRosterExport.md ---- */

/** Downloads the selected fichas as alumnos.xlsx (POST with CSRF, read-only on the server). */
export function useStudentExport() {
  const { session } = useSession();
  return useMutation({
    mutationFn: async (studentIds: number[]) =>
      session.privateDownload('/students/export', { studentIds }, `${SPREADSHEET}, application/problem+json`),
  });
}

export function exportError(error: unknown): string {
  if (error instanceof ApiError && error.status === 400) return `Elegí entre 1 y ${EXPORT_LIMIT} fichas para exportar.`;
  if (error instanceof ApiError && error.status === 404) return 'Una o más fichas seleccionadas ya no están disponibles. Revisá la selección y probá de nuevo.';
  return errorMessage(error);
}

/* ---- Bulk app invitations (GymAdmin): Docs/BulkStudentInvitations.md ---- */

/** Same bound as the export: at most 200 fichas per batch. */
export const INVITATION_LIMIT = 200;
export const PREVIEW_STATUSES = ['Ready', 'AlreadyInvited', 'Unavailable', 'InvalidEmail'] as const;
export type PreviewStatus = (typeof PREVIEW_STATUSES)[number];
export const RESULT_STATUSES = ['Queued', 'Unavailable', 'InvalidEmail', 'Conflict'] as const;
export type InvitationResultStatus = (typeof RESULT_STATUSES)[number];

/** StudentInvitationPreviewRow: name and email are null for unavailable fichas. */
export interface InvitationPreviewRow { studentId: number; name: string | null; email: string | null; status: PreviewStatus }
export interface InvitationPreview { rows: InvitationPreviewRow[]; previewToken: string }
export interface InvitationResult { studentId: number; status: InvitationResultStatus }

const studentId = (value: unknown) => {
  if (!Number.isSafeInteger(value) || (value as number) <= 0) throw new Error('Invalid student id');
  return value as number;
};
const optionalString = (value: unknown, max: number) => {
  if (value === null || value === undefined) return null;
  if (typeof value !== 'string' || value.length > max) throw new Error('Invalid text');
  return value;
};

export function parseInvitationPreview(value: unknown): InvitationPreview {
  const p = record(value);
  if (!Array.isArray(p.rows) || p.rows.length > INVITATION_LIMIT || typeof p.previewToken !== 'string' || !p.previewToken) throw new Error('Invalid preview');
  return {
    previewToken: p.previewToken,
    rows: p.rows.map((item: unknown) => {
      const r = record(item);
      if (typeof r.status !== 'string' || !(PREVIEW_STATUSES as readonly string[]).includes(r.status)) throw new Error('Invalid preview status');
      return { studentId: studentId(r.studentId), name: optionalString(r.name, 400), email: optionalString(r.email, 320), status: r.status as PreviewStatus };
    }),
  };
}

export function parseInvitationResults(value: unknown): InvitationResult[] {
  if (!Array.isArray(value) || value.length > INVITATION_LIMIT) throw new Error('Invalid results');
  return value.map((item: unknown) => {
    const r = record(item);
    if (typeof r.status !== 'string' || !(RESULT_STATUSES as readonly string[]).includes(r.status)) throw new Error('Invalid result status');
    return { studentId: studentId(r.studentId), status: r.status as InvitationResultStatus };
  });
}

/**
 * Read-only preview and confirmation (both CSRF POSTs). The caller keeps one `batchId` for the whole review so a
 * retried confirmation never queues a ficha twice; confirmation sends only the ready rows with the preview token.
 */
export function useBulkInvitations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const preview = useMutation({
    mutationFn: async (input: { batchId: string; studentIds: number[] }) =>
      parseInvitationPreview(await session.privatePost('/accounts/invitations/students/bulk/preview', input)),
  });
  const confirm = useMutation({
    mutationFn: async (input: { batchId: string; studentIds: number[]; previewToken: string }) =>
      parseInvitationResults(await session.privatePost('/accounts/invitations/students/bulk', input)),
    // Any outcome, including a lost response, may have queued invitations: refresh the app column.
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['students'] }),
  });
  return { preview, confirm };
}

export function invitationPreviewError(error: unknown): string {
  if (error instanceof ApiError && error.status === 400) return `Elegí entre 1 y ${INVITATION_LIMIT} fichas para invitar.`;
  return errorMessage(error);
}

export function invitationConfirmError(error: unknown): string {
  if (error instanceof ApiError && error.status === 400) return `Elegí entre 1 y ${INVITATION_LIMIT} fichas para invitar.`;
  if (error instanceof ApiError && error.status === 503) return 'El servicio de invitaciones no está disponible. Probá de nuevo en unos minutos: no se van a duplicar las invitaciones.';
  if (error instanceof ApiError && error.status < 500) return errorMessage(error);
  return `${errorMessage(error)} Si lo volvés a intentar, no se van a duplicar las invitaciones.`;
}

/** StudentEmailLookupResponse: the same-gym ficha with exactly this email (visible to the caller), used to avoid duplicates. */
export interface FichaByEmail { id: number; firstName: string; lastName: string; isActive: boolean; appAccessState: AppAccessState }

export function parseFichaByEmail(value: unknown): FichaByEmail {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid ficha');
  const f = value as Record<string, unknown>;
  if (!Number.isSafeInteger(f.id) || (f.id as number) <= 0 || typeof f.firstName !== 'string' || typeof f.lastName !== 'string' ||
    typeof f.isActive !== 'boolean' || typeof f.appAccessState !== 'string' || !(APP_ACCESS_STATES as readonly string[]).includes(f.appAccessState)) {
    throw new Error('Invalid ficha');
  }
  return { id: f.id as number, firstName: f.firstName, lastName: f.lastName, isActive: f.isActive, appAccessState: f.appAccessState as AppAccessState };
}

/** Exact, case-insensitive ficha lookup by email (GET /api/students/lookup); `null` when none matches (404). */
export function useFichaByEmail(email: string, enabled: boolean) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const normalized = email.trim().toLowerCase();
  return useQuery({
    queryKey: ['students', 'lookup', ...identity, normalized],
    queryFn: async ({ signal }) => {
      try {
        return parseFichaByEmail(await session.privateGet(`/students/lookup?email=${encodeURIComponent(normalized)}`, signal));
      } catch (error) {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }
    },
    enabled: enabled && normalized.length > 0,
  });
}

/** Accepts 7–8 digits or the dotted form (12.345.678), matching the server normalization. */
export const DNI_PATTERN = /^(?:\d{7,8}|\d{1,2}\.\d{3}\.\d{3})$/;

/** Spanish validation for a required DNI; returns undefined when valid. */
export function validateDni(value: string): string | undefined {
  const dni = value.trim();
  if (!dni) return 'Ingresá el DNI.';
  return DNI_PATTERN.test(dni) ? undefined : 'Ingresá un DNI válido de 7 u 8 dígitos. Por ejemplo: 30123456';
}

/** GymAdmin only: whether the ficha has a DNI (never the DNI itself). */
export function useStudentDniStatus(id: number, enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['students', 'dni', ...identity, id],
    queryFn: async ({ signal }) => (await session.privateGet(`/students/${id}/dni`, signal)) === true,
    enabled: enabled && Number.isSafeInteger(id) && id > 0,
  });
}

/** GymAdmin only: loads or replaces the ficha DNI; refreshes roster badges and the DNI status. */
export function useSetStudentDni(id: number) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (dni: string) => { await session.privatePut(`/students/${id}/dni`, { dni: dni.trim() }); },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['students'] }),
  });
}
