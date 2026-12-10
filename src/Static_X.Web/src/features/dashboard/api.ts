import { useQuery } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';

/** DashboardResponse contract: persisted student ficha counts for the selected GymAdmin's gym. */
export interface DashboardStudents { total: number; active: number; inactive: number; activeWithoutAccount: number }

export function parseDashboard(value: unknown): DashboardStudents {
  if (!value || typeof value !== 'object') throw new Error('Invalid dashboard');
  const students = (value as Record<string, unknown>).students;
  if (!students || typeof students !== 'object') throw new Error('Invalid dashboard');
  const s = students as Record<string, unknown>;
  const count = (field: unknown) => { if (!Number.isSafeInteger(field) || (field as number) < 0) throw new Error('Invalid dashboard'); return field as number; };
  return { total: count(s.total), active: count(s.active), inactive: count(s.inactive), activeWithoutAccount: count(s.activeWithoutAccount) };
}

export function useDashboard() {
  const { session, state } = useSession();
  return useQuery({
    queryKey: ['dashboard', ...(state.status === 'authenticated' ? accountKey(state.account) : [])],
    queryFn: async ({ signal }) => parseDashboard(await session.privateGet('/dashboard', signal)),
  });
}
