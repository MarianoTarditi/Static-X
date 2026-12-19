import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Role, type TenantRole } from '@/app/roles';

/** TrainerResponse contract: opaque account ID, normalized email, first/last name (empty for legacy accounts), membership enablement and person confirmation. */
export interface Trainer { accountId: string; email: string; firstName: string; lastName: string; isEnabled: boolean; emailConfirmed: boolean; activatedAt: string | null; lastInvitedAt: string | null; deactivatedAt: string | null }
export interface TrainerPage { items: Trainer[]; page: number; pageSize: number; totalCount: number }
/** InvitationLifecycleResponse contract; status is "Pending", "Expired" or "Cancelled" (machine values). */
export type InvitationStatus = 'Pending' | 'Expired' | 'Cancelled';
export interface Invitation { accountId: string; email: string; role: TenantRole; status: InvitationStatus; queuedAt: string; expiresAt: string; nextResendAt: string; revokedAt: string | null }
export interface InvitationPage { items: Invitation[]; totalCount: number }

export const TRAINER_PAGE_SIZE = 20;
export const INVITATION_PAGE_SIZE = 25;

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const opaqueId = (value: unknown) => {
  if (typeof value !== 'string' || !value.trim() || value.length > 450) throw new Error('Invalid id');
  return value;
};
const timestamp = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};
/** Nullable timestamp; absent fields from older responses read as null. */
export const optionalTimestamp = (value: unknown): string | null => (value === null || value === undefined ? null : timestamp(value));

export function parseTrainerPage(value: unknown): TrainerPage {
  const p = record(value);
  if (!Array.isArray(p.items) || !Number.isSafeInteger(p.page) || !Number.isSafeInteger(p.pageSize) || !Number.isSafeInteger(p.totalCount) ||
    (p.totalCount as number) < 0) throw new Error('Invalid page');
  const items = p.items.map((item: unknown) => {
    const t = record(item);
    if (typeof t.email !== 'string' || typeof t.isEnabled !== 'boolean' || typeof t.emailConfirmed !== 'boolean') throw new Error('Invalid trainer');
    return { accountId: opaqueId(t.accountId), email: t.email,
      firstName: typeof t.firstName === 'string' ? t.firstName : '', lastName: typeof t.lastName === 'string' ? t.lastName : '', isEnabled: t.isEnabled, emailConfirmed: t.emailConfirmed,
      activatedAt: optionalTimestamp(t.activatedAt), lastInvitedAt: optionalTimestamp(t.lastInvitedAt),
      deactivatedAt: optionalTimestamp(t.deactivatedAt) };
  });
  return { items, page: p.page as number, pageSize: p.pageSize as number, totalCount: p.totalCount as number };
}

export function parseInvitationPage(value: unknown): InvitationPage {
  const p = record(value);
  if (!Array.isArray(p.items) || !Number.isSafeInteger(p.totalCount) || (p.totalCount as number) < 0) throw new Error('Invalid page');
  const items = p.items.map((item: unknown) => {
    const i = record(item);
    if (typeof i.email !== 'string' || ![1, 2, 3].includes(i.role as number) || !['Pending', 'Expired', 'Cancelled'].includes(i.status as string)) {
      throw new Error('Invalid invitation');
    }
    return {
      accountId: opaqueId(i.accountId), email: i.email, role: i.role as TenantRole, status: i.status as InvitationStatus,
      queuedAt: timestamp(i.queuedAt), expiresAt: timestamp(i.expiresAt), nextResendAt: timestamp(i.nextResendAt),
      revokedAt: optionalTimestamp(i.revokedAt),
    };
  });
  return { items, totalCount: p.totalCount as number };
}

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

const ALL_PAGE_SIZE = 100;
const ALL_MAX_PAGES = 10;

/** Every Trainer membership of the gym (bounded pages of 100), used to name and pick a ficha's assigned trainer. */
export function useAllTrainers(enabled = true) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['trainers', 'all', ...identity],
    queryFn: async ({ signal }) => {
      const all: Trainer[] = [];
      for (let page = 1; page <= ALL_MAX_PAGES; page += 1) {
        const result = parseTrainerPage(await session.privateGet(`/trainers?page=${page}&pageSize=${ALL_PAGE_SIZE}`, signal));
        all.push(...result.items);
        if (result.items.length < ALL_PAGE_SIZE || all.length >= result.totalCount) break;
      }
      return all;
    },
    enabled,
  });
}

export function useTrainers(page: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['trainers', 'list', ...identity, page],
    queryFn: async ({ signal }) => parseTrainerPage(await session.privateGet(`/trainers?page=${page}&pageSize=${TRAINER_PAGE_SIZE}`, signal)),
    placeholderData: keepPreviousData,
  });
}

/** Latest invitation state per pending Trainer account (GET /api/accounts/invitations?role=2). */
export function useTrainerInvitations() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['trainers', 'invitations', ...identity],
    queryFn: async ({ signal }) =>
      parseInvitationPage(await session.privateGet(`/accounts/invitations?role=${Role.Trainer}&offset=0&pageSize=${INVITATION_PAGE_SIZE}`, signal)),
  });
}

const encode = (accountId: string) => encodeURIComponent(accountId);

/** Trainer enablement and invitation lifecycle writes; every success refreshes trainer and invitation queries. */
export function useTrainerMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => Promise.all([
    queryClient.invalidateQueries({ queryKey: ['trainers'] }),
    queryClient.invalidateQueries({ queryKey: ['invitations'] }),
  ]);
  const deactivate = useMutation({
    mutationFn: async (accountId: string) => { await session.privatePatch(`/trainers/${encode(accountId)}/deactivate`); },
    onSuccess: refresh,
  });
  const reactivate = useMutation({
    mutationFn: async (accountId: string) => { await session.privatePatch(`/trainers/${encode(accountId)}/reactivate`); },
    onSuccess: refresh,
  });
  const resend = useMutation({
    mutationFn: async (accountId: string) => { await session.privatePost(`/accounts/invitations/${encode(accountId)}/resend?role=${Role.Trainer}`, undefined); },
    onSuccess: refresh,
  });
  const cancel = useMutation({
    mutationFn: async (accountId: string) => { await session.privatePost(`/accounts/invitations/${encode(accountId)}/cancel?role=${Role.Trainer}`, undefined); },
    onSuccess: refresh,
  });
  return { deactivate, reactivate, resend, cancel };
}

/** Trainer full name; empty for legacy accounts created before names were required. */
export const trainerName = (trainer: Pick<Trainer, 'firstName' | 'lastName'>) => `${trainer.firstName} ${trainer.lastName}`.trim();

/** Sets a same-gym Trainer's first and last name (CSRF PATCH /api/trainers/{id}/name); refreshes trainer and inventory queries. */
export function useRenameTrainer() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { accountId: string; firstName: string; lastName: string }) => {
      await session.privatePatch(`/trainers/${encode(input.accountId)}/name`, { firstName: input.firstName, lastName: input.lastName });
    },
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['trainers'] }),
      queryClient.invalidateQueries({ queryKey: ['invitations'] }),
    ]),
  });
}
