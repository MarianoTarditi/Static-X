import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/auth/provider';
import { accountKey } from '@/auth/session';

export interface Membership { gymId: number; gymName: string; role: 1 | 2 | 3 }

export function parseMemberships(value: unknown): Membership[] {
  if (!Array.isArray(value)) throw new Error('Invalid memberships');
  const ids = new Set<number>();
  return value.map((item: unknown) => {
    if (!item || typeof item !== 'object') throw new Error('Invalid membership');
    const m = item as Record<string, unknown>;
    if (!Number.isSafeInteger(m.gymId) || (m.gymId as number) <= 0 || typeof m.gymName !== 'string' || !m.gymName.trim() ||
      ![1, 2, 3].includes(m.role as number) || ids.has(m.gymId as number)) throw new Error('Invalid membership');
    ids.add(m.gymId as number);
    return { gymId: m.gymId as number, gymName: m.gymName, role: m.role as Membership['role'] };
  });
}

export function useMemberships() {
  const { session, state } = useSession();
  return useQuery({ queryKey: ['memberships', ...(state.status === 'authenticated' ? accountKey(state.account) : [])],
    enabled: state.status === 'authenticated' && !state.busy,
    queryFn: async ({ signal }) => parseMemberships(await session.privateGet('/account/memberships', signal)) });
}
