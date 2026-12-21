import { keepPreviousData, useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey, type Session } from '@/app/session';
import { parseInvitationPage } from '@/features/trainers/api';
import { ApiError } from '@/lib/http';
import { GUID } from '@/lib/keys';

/* Contracts from BLL/DTOs/Gyms and Activations (see Docs/GymSubscriptions.md and Docs/WebAccess.md). Money is integer ARS cents. */

export interface Gym { id: number; nombre: string; isEnabled: boolean }
export interface Page<T> { items: T[]; page: number; pageSize: number; totalCount: number }
export type SubscriptionStatus = 'Pending' | 'Operational' | 'Suspended';
export type EntryKind = 'Price' | 'Enable' | 'Charge' | 'Payment' | 'Suspend' | 'Resume';
export interface SubscriptionEntry {
  id: string; kind: EntryKind | string; amountCents: number; debtCents: number; periodSequence: number | null; recordedAt: string;
  periodStart: string | null; periodEnd: string | null; receivedAt: string | null; actorId: string;
}
export interface Subscription extends Page<SubscriptionEntry> {
  gymId: number; status: SubscriptionStatus; monthlyPriceCents: number; debtCents: number; effectivePeriodEnd: string | null;
  suspendedAt: string | null; suspensionActorId: string | null; pausedDays: number | null; estimatedResumedPeriodEnd: string | null;
  hasAdmittedAdministrator: boolean; estimatedInitialPeriodStart: string | null; estimatedInitialPeriodEnd: string | null;
  paymentYear: number | null; annualPaymentCents: number | null; annualPaymentCount: number | null;
}
export interface Administrator { accountId: string; gymId: number; email: string; emailConfirmed: boolean; isAccepted: boolean; isEnabled: boolean; isBlocked: boolean }
export type OperationAction = 'Price' | 'Enable' | 'Suspend' | 'Resume' | 'Payment';
/** Exact request body; retried byte-for-byte when the first outcome is unknown. */
export interface SubscriptionOperation { action: OperationAction; key: string; amountCents: number; receivedAt?: string }

export const GYM_PAGE_SIZE = 20;
/** Page size of the gym-name lookup in the gym panel (the API maximum), independent of the list page size. */
export const GYM_LOOKUP_PAGE_SIZE = 100;
/** Administrators and administrator invitations shown per page in the gym panel. */
export const ADMIN_PAGE_SIZE = 6;
/** History page size chosen so the history card ends level with the Administradores card at 1440px. */
export const LEDGER_PAGE_SIZE = 7;
export const MAX_CENTS = 1_000_000_000_000;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const integer = (value: unknown, min = 0) => { if (!Number.isSafeInteger(value) || (value as number) < min) throw new Error('Invalid number'); return value as number; };
const text = (value: unknown) => { if (typeof value !== 'string' || !value.trim()) throw new Error('Invalid text'); return value; };
const bool = (value: unknown) => { if (typeof value !== 'boolean') throw new Error('Invalid flag'); return value; };
const instant = (value: unknown) => { const result = text(value); if (Number.isNaN(Date.parse(result))) throw new Error('Invalid date'); return result; };
const optionalInstant = (value: unknown) => (value === null || value === undefined ? null : instant(value));

function parsePage<T>(value: unknown, item: (value: unknown) => T): Page<T> {
  const p = record(value);
  if (!Array.isArray(p.items)) throw new Error('Invalid page');
  const pageSize = integer(p.pageSize, 1);
  const totalCount = integer(p.totalCount);
  if (pageSize > 100 || p.items.length > pageSize) throw new Error('Invalid page bounds');
  return { items: p.items.map(item), page: integer(p.page, 1), pageSize, totalCount };
}

export const parseGym = (value: unknown): Gym => { const g = record(value); return { id: integer(g.id, 1), nombre: text(g.nombre), isEnabled: bool(g.isEnabled) }; };

export function parseAdministrator(value: unknown): Administrator {
  const a = record(value);
  return { accountId: text(a.accountId), gymId: integer(a.gymId, 1), email: text(a.email), emailConfirmed: bool(a.emailConfirmed),
    isAccepted: bool(a.isAccepted), isEnabled: bool(a.isEnabled), isBlocked: bool(a.isBlocked) };
}

export function parseEntry(value: unknown): SubscriptionEntry {
  const e = record(value);
  if (typeof e.id !== 'string' || !GUID.test(e.id)) throw new Error('Invalid entry');
  return {
    id: e.id, kind: text(e.kind), amountCents: integer(e.amountCents), debtCents: integer(e.debtCents),
    periodSequence: e.periodSequence === null || e.periodSequence === undefined ? null : integer(e.periodSequence),
    recordedAt: instant(e.recordedAt), periodStart: optionalInstant(e.periodStart), periodEnd: optionalInstant(e.periodEnd),
    receivedAt: optionalInstant(e.receivedAt), actorId: text(e.actorId),
  };
}

export function parseSubscription(value: unknown): Subscription {
  const s = record(value);
  if (s.status !== 'Pending' && s.status !== 'Operational' && s.status !== 'Suspended') throw new Error('Invalid status');
  return {
    ...parsePage(s, parseEntry), gymId: integer(s.gymId, 1), status: s.status, monthlyPriceCents: integer(s.monthlyPriceCents),
    debtCents: integer(s.debtCents), effectivePeriodEnd: optionalInstant(s.effectivePeriodEnd),
    suspendedAt: optionalInstant(s.suspendedAt),
    suspensionActorId: typeof s.suspensionActorId === 'string' ? s.suspensionActorId : null,
    pausedDays: s.pausedDays == null ? null : integer(s.pausedDays),
    estimatedResumedPeriodEnd: optionalInstant(s.estimatedResumedPeriodEnd),
    hasAdmittedAdministrator: s.hasAdmittedAdministrator === true,
    estimatedInitialPeriodStart: optionalInstant(s.estimatedInitialPeriodStart),
    estimatedInitialPeriodEnd: optionalInstant(s.estimatedInitialPeriodEnd),
    paymentYear: s.paymentYear == null ? null : integer(s.paymentYear, 1),
    annualPaymentCents: s.annualPaymentCents == null ? null : integer(s.annualPaymentCents),
    annualPaymentCount: s.annualPaymentCount == null ? null : integer(s.annualPaymentCount),
  };
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

type SessionApi = ReturnType<typeof useSession>['session'];
const subscriptionQuery = (session: SessionApi, identity: unknown[], gymId: number, page: number, pageSize: number) => ({
  queryKey: ['platform', 'subscription', ...identity, gymId, page, pageSize],
  queryFn: async ({ signal }: { signal: AbortSignal }) => parseSubscription(await session.privateGet(`/gyms/${gymId}/subscription?page=${page}&pageSize=${pageSize}`, signal)),
});
const administratorsQuery = (session: SessionApi, identity: unknown[], gymId: number) => ({
  queryKey: ['platform', 'administrators', ...identity, gymId],
  queryFn: async ({ signal }: { signal: AbortSignal }) => parsePage(await session.privateGet(`/gyms/${gymId}/administrators?page=1&pageSize=20`, signal), parseAdministrator),
});

/** Server-side gym list sort keys (whitelisted by GET /api/gyms). */
export type GymSort = 'name' | 'status' | 'price';

export function useGyms(page: number, sort?: { key: GymSort; descending: boolean } | null, pageSize = GYM_PAGE_SIZE) {
  const { session } = useSession();
  const identity = useIdentityKey();
  const order = sort ? `&sort=${sort.key}&direction=${sort.descending ? 'desc' : 'asc'}` : '';
  return useQuery({
    queryKey: ['platform', 'gyms', ...identity, page, order, pageSize],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(`/gyms?page=${page}&pageSize=${pageSize}${order}`, signal), parseGym),
    placeholderData: keepPreviousData,
  });
}

/** Subscription summary (status, price, debt, period end) for each listed gym. */
export function useGymSubscriptions(gymIds: number[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({ queries: gymIds.map((gymId) => subscriptionQuery(session, identity, gymId, 1, 1)) });
}

export function useGymAdministratorLists(gymIds: number[]) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQueries({ queries: gymIds.map((gymId) => administratorsQuery(session, identity, gymId)) });
}

export function useSubscription(gymId: number, page: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({ ...subscriptionQuery(session, identity, gymId, page, LEDGER_PAGE_SIZE), placeholderData: keepPreviousData, enabled: gymId > 0 });
}

/** One page of the gym's administrators (gym panel). */
export function useAdministrators(gymId: number, page = 1) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['platform', 'administrators', ...identity, gymId, 'page', page],
    queryFn: async ({ signal }) => parsePage(await session.privateGet(`/gyms/${gymId}/administrators?page=${page}&pageSize=${ADMIN_PAGE_SIZE}`, signal), parseAdministrator),
    enabled: gymId > 0,
    placeholderData: keepPreviousData,
  });
}

/** One page of the gym's administrator invitations (gym panel). */
export function useAdministratorInvitations(gymId: number, page = 1) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['platform', 'invitations', ...identity, gymId, page],
    queryFn: async ({ signal }) => parseInvitationPage(await session.privateGet(
      `/gyms/${gymId}/administrators/invitations?offset=${(page - 1) * ADMIN_PAGE_SIZE}&pageSize=${ADMIN_PAGE_SIZE}`, signal)),
    enabled: gymId > 0,
    placeholderData: keepPreviousData,
  });
}

/** Gym provisioning and administrator invitation writes. */
export function useGymAdminMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['platform'] });
  const provision = useMutation({
    // The opt-in outcome header returns { gymId, administratorAssigned } instead of the bare gym id.
    mutationFn: async (input: { key: string; gymName: string; email: string }) => {
      const outcome = record(await session.privateWriteWithHeaders('/gyms/provision', 'POST', input, { 'X-Provision-Outcome': '1' }));
      return { gymId: integer(outcome.gymId, 1), administratorAssigned: bool(outcome.administratorAssigned) };
    },
    onSuccess: refresh,
  });
  const reissue = useMutation({
    mutationFn: async ({ gymId, accountId }: { gymId: number; accountId: string }) => {
      await session.privatePost(`/gyms/${gymId}/administrators/${encodeURIComponent(accountId)}/invitation`, undefined);
    },
    onSuccess: refresh,
  });
  const cancel = useMutation({
    mutationFn: async ({ gymId, accountId }: { gymId: number; accountId: string }) => {
      await session.privatePost(`/gyms/${gymId}/administrators/${encodeURIComponent(accountId)}/invitation/cancel`, undefined);
    },
    onSuccess: refresh,
  });
  const changeEmail = useMutation({
    mutationFn: async ({ gymId, accountId, email }: { gymId: number; accountId: string; email: string }) => {
      await session.privatePut(`/gyms/${gymId}/administrators/${encodeURIComponent(accountId)}/email`, { email });
    },
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: async (gymId: number) => { await session.privateDelete(`/gyms/${gymId}`); },
    onSuccess: refresh,
  });
  return { provision, reissue, cancel, changeEmail, remove };
}

/* Uncertain-outcome memory (Docs/WebAccess.md): memory-only, per session object and identity epoch. It survives leaving and
   reopening the gym panel, but not a reload, session restoration, sign-out/sign-in or workspace switch (each changes the epoch). */
const attempts = new WeakMap<Session, Map<number, { epoch: number; operation: SubscriptionOperation }>>();

export function pendingOperation(session: Session, gymId: number): SubscriptionOperation | null {
  const attempt = attempts.get(session)?.get(gymId);
  return attempt && attempt.epoch === session.getEpoch() ? attempt.operation : null;
}

export function rememberOperation(session: Session, gymId: number, operation: SubscriptionOperation | null) {
  let map = attempts.get(session);
  if (!map) { map = new Map(); attempts.set(session, map); }
  if (operation) map.set(gymId, { epoch: session.getEpoch(), operation });
  else map.delete(gymId);
}

/** A definite answer (validation, permission, missing gym or state/key conflict) means the operation did not apply. */
export function isDefiniteFailure(error: unknown) {
  return error instanceof ApiError && [400, 401, 403, 404, 409].includes(error.status);
}

export function parseOperationResult(value: unknown) {
  return parseEntry(value);
}

export type OperationOutcome = { status: 'done'; entry: SubscriptionEntry } | { status: 'rejected'; error: unknown } | { status: 'uncertain'; error: unknown } | { status: 'cancelled' };

/**
 * Sends manual subscription operations. The exact request is remembered before sending; a definite answer clears it and
 * refreshes data, while a network or unexpected failure keeps it so «Probar de nuevo» resends the same key and input.
 */
export function useSubscriptionOperations(gymId: number) {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['platform'] });
  const mutation = useMutation({
    mutationFn: async (operation: SubscriptionOperation) => parseOperationResult(await session.privatePost(`/gyms/${gymId}/subscription/operations`, operation)),
  });

  const send = async (operation: SubscriptionOperation): Promise<OperationOutcome> => {
    const epoch = session.getEpoch();
    rememberOperation(session, gymId, operation);
    try {
      const entry = await mutation.mutateAsync(operation);
      rememberOperation(session, gymId, null);
      void refresh();
      return { status: 'done', entry };
    } catch (error) {
      if (session.getEpoch() !== epoch) return { status: 'cancelled' };
      if (isDefiniteFailure(error)) {
        rememberOperation(session, gymId, null);
        void refresh();
        return { status: 'rejected', error };
      }
      return { status: 'uncertain', error };
    }
  };

  return {
    busy: mutation.isPending,
    pending: () => pendingOperation(session, gymId),
    submit: (operation: SubscriptionOperation) => {
      if (pendingOperation(session, gymId)) return Promise.resolve<OperationOutcome>({ status: 'rejected', error: new Error('Pending operation') });
      return send(operation);
    },
    retry: () => {
      const operation = pendingOperation(session, gymId);
      return operation ? send(operation) : Promise.resolve<OperationOutcome>({ status: 'cancelled' });
    },
  };
}
