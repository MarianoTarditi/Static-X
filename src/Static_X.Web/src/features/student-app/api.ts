import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { parseCoverage, parsePayment } from '@/features/payments/api';
import { parseStudent } from '@/features/students/api';

/* Student self-service reads: GET /api/student/me/{profile,coverage,payments} (allowed without live coverage). */

export const MY_PAYMENTS_PAGE_SIZE = 10;

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

export function useMyProfile() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['student-app', 'profile', ...identity],
    queryFn: async ({ signal }) => parseStudent(await session.privateGet('/student/me/profile', signal)),
  });
}

export function useMyCoverage() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['student-app', 'coverage', ...identity],
    queryFn: async ({ signal }) => parseCoverage(await session.privateGet('/student/me/coverage', signal)),
  });
}

/** Own payment history, newest first; internal audit fields are not shown even if present. */
export function useMyPayments(page: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['student-app', 'payments', ...identity, page],
    queryFn: async ({ signal }) => {
      const value = await session.privateGet(`/student/me/payments?page=${page}&pageSize=${MY_PAYMENTS_PAGE_SIZE}`, signal);
      if (!Array.isArray(value)) throw new Error('Invalid history');
      return value.map(parsePayment);
    },
    placeholderData: keepPreviousData,
  });
}

/** Size of the own payment history, so the list can be paginated. */
export function useMyPaymentCount() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['student-app', 'payments-count', ...identity],
    queryFn: async ({ signal }) => {
      const value = await session.privateGet('/student/me/payments/count', signal) as { totalCount?: unknown } | null;
      if (typeof value?.totalCount !== 'number') throw new Error('Invalid count');
      return value.totalCount;
    },
  });
}
