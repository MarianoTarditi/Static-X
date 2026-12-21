import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Role, type TenantRole } from '@/app/roles';

/** MembershipResponse contract: { gymId, gymName, role } with numeric role. */
export interface Membership { gymId: number; gymName: string; role: TenantRole }

export function parseMemberships(value: unknown): Membership[] {
  if (!Array.isArray(value)) throw new Error('Invalid memberships');
  const ids = new Set<number>();
  return value.map((item: unknown) => {
    if (!item || typeof item !== 'object') throw new Error('Invalid membership');
    const m = item as Record<string, unknown>;
    if (!Number.isSafeInteger(m.gymId) || (m.gymId as number) <= 0 || typeof m.gymName !== 'string' || !m.gymName.trim() ||
      ![1, 2, 3].includes(m.role as number) || ids.has(m.gymId as number)) throw new Error('Invalid membership');
    ids.add(m.gymId as number);
    return { gymId: m.gymId as number, gymName: m.gymName, role: m.role as TenantRole };
  });
}

export const membershipsKey = ['memberships'] as const;

/** Lists the person's usable memberships; the key is bound to the current identity. */
export function useMemberships() {
  const { session, state } = useSession();
  return useQuery({
    queryKey: [...membershipsKey, ...(state.status === 'authenticated' ? accountKey(state.account) : [])],
    enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => parseMemberships(await session.privateGet('/account/memberships', signal)),
  });
}

/** Name of the currently selected gym, when the membership list is loaded. */
export function useCurrentGymName(): string | null {
  const { state } = useSession();
  const memberships = useMemberships();
  if (state.status !== 'authenticated' || state.account.gymId === null) return null;
  return memberships.data?.find((membership) => membership.gymId === state.account.gymId)?.gymName ?? null;
}

export type UnavailableStatus = 'PendingActivation' | 'Suspended';

/** UnavailableMembershipResponse contract: accepted membership in a gym that is not live; never selectable. */
export interface UnavailableMembership { gymId: number; gymName: string; role: TenantRole; status: UnavailableStatus }

export function parseUnavailableMemberships(value: unknown): UnavailableMembership[] {
  if (!Array.isArray(value)) throw new Error('Invalid unavailable memberships');
  return value.map((item: unknown) => {
    if (!item || typeof item !== 'object') throw new Error('Invalid unavailable membership');
    const m = item as Record<string, unknown>;
    if (!Number.isSafeInteger(m.gymId) || (m.gymId as number) <= 0 || typeof m.gymName !== 'string' || !m.gymName.trim() ||
      ![1, 2, 3].includes(m.role as number) || (m.status !== 'PendingActivation' && m.status !== 'Suspended')) {
      throw new Error('Invalid unavailable membership');
    }
    return { gymId: m.gymId as number, gymName: m.gymName, role: m.role as TenantRole, status: m.status };
  });
}

/** Lists the person's accepted memberships in gyms pending activation or suspended (informational only). */
export function useUnavailableMemberships() {
  const { session, state } = useSession();
  return useQuery({
    queryKey: [...membershipsKey, 'unavailable', ...(state.status === 'authenticated' ? accountKey(state.account) : [])],
    enabled: state.status === 'authenticated' && !state.busy,
    retry: false,
    queryFn: async ({ signal }) => parseUnavailableMemberships(await session.privateGet('/account/memberships/unavailable', signal)),
  });
}

/**
 * Workspace options derived from both membership lists: whether the person can open /memberships to switch or review gyms,
 * and whether it administers at least one gym (so it may create another one of its own).
 */
export function useWorkspaceOptions(): { canSwitch: boolean; canCreateGym: boolean } {
  const { state } = useSession();
  const memberships = useMemberships();
  const unavailable = useUnavailableMemberships();
  if (state.status !== 'authenticated' || state.account.isPlatformAdministrator) return { canSwitch: false, canCreateGym: false };
  const live = memberships.data ?? [];
  const pending = unavailable.data ?? [];
  const canCreateGym = [...live, ...pending].some((membership) => membership.role === Role.GymAdmin);
  return { canSwitch: live.length > 1 || pending.length > 0 || canCreateGym, canCreateGym };
}

/** Creates another gym owned by the signed-in administrator; it stays pending until Static-X enables it. */
export function useCreateOwnGym() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (input: { key: string; gymName: string }) => {
      const value = await session.privatePost('/account/gyms', input);
      if (!Number.isSafeInteger(value) || (value as number) <= 0) throw new Error('Invalid gym');
      return value as number;
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: membershipsKey }),
  });
}
