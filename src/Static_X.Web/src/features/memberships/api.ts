import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import type { TenantRole } from '@/app/roles';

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
