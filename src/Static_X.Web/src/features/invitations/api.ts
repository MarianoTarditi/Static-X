import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Role } from '@/app/roles';
import { parseRosterPage, rosterPath, type RosterStudent } from '@/features/students/api';
import { parseInvitationPage, parseTrainerPage, type Invitation, type Trainer } from '@/features/trainers/api';

const PAGE_SIZE = 100;

/**
 * Reads complete paged gym inventories without mistaking an email for an account identity.
 * Trainer accounts and their invitations are administrative, so `includeTrainers` is only for administrators.
 */
export function useInvitationInventory(includeTrainers: boolean) {
  const { session, state } = useSession();
  const identity = state.status === 'authenticated' ? accountKey(state.account) : [];
  return useQuery({
    queryKey: ['invitations', 'inventory', ...identity, includeTrainers],
    queryFn: async ({ signal }) => {
      const trainers: Trainer[] = [];
      const students: RosterStudent[] = [];
      const invitations: Invitation[] = [];
      const trainerRequest = async () => {
        for (let page = 1; ; page += 1) {
          const batch = parseTrainerPage(await session.privateGet(`/trainers?page=${page}&pageSize=${PAGE_SIZE}`, signal));
          trainers.push(...batch.items);
          if (trainers.length >= batch.totalCount || batch.items.length === 0) break;
        }
      };
      const studentRequest = async () => {
        for (let page = 1; ; page += 1) {
          const batch = parseRosterPage(await session.privateGet(rosterPath({ page, pageSize: PAGE_SIZE, filter: 'all' }), signal));
          students.push(...batch.items);
          if (students.length >= batch.totalCount || batch.items.length === 0) break;
        }
      };
      const invitationRequest = async (role: typeof Role.Trainer | typeof Role.Student) => {
        for (let offset = 0; ; offset += PAGE_SIZE) {
          const batch = parseInvitationPage(await session.privateGet(`/accounts/invitations?role=${role}&offset=${offset}&pageSize=${PAGE_SIZE}`, signal));
          invitations.push(...batch.items);
          if (offset + batch.items.length >= batch.totalCount || batch.items.length === 0) break;
          if (offset + PAGE_SIZE > 100000) throw new Error('Invitation list exceeds the API paging limit');
        }
      };
      await Promise.all([studentRequest(), invitationRequest(Role.Student), ...(includeTrainers ? [trainerRequest(), invitationRequest(Role.Trainer)] : [])]);
      return { trainers, students, invitations };
    },
  });
}

/** Reissues and revokes only persisted invitation targets with the explicit role. */
export function useInvitationActions() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['invitations'] });
    void queryClient.invalidateQueries({ queryKey: ['trainers'] });
    void queryClient.invalidateQueries({ queryKey: ['students'] });
  };
  const resend = useMutation({
    mutationFn: async (invitation: Invitation) => session.privatePost(`/accounts/invitations/${encodeURIComponent(invitation.accountId)}/resend?role=${invitation.role}`, undefined),
    onSuccess: refresh,
  });
  const revoke = useMutation({
    mutationFn: async (invitation: Invitation) => session.privatePost(`/accounts/invitations/${encodeURIComponent(invitation.accountId)}/cancel?role=${invitation.role}`, undefined),
    onSuccess: refresh,
  });
  const invite = useMutation({
    mutationFn: async (input: InviteUserInput) => {
      const body = input.role === Role.Trainer || input.studentId === undefined
        ? { key: input.key, email: input.email, role: input.role, firstName: input.firstName, lastName: input.lastName,
          ...(input.role === Role.Student && input.dni !== undefined ? { dni: input.dni } : {}) }
        : { key: input.key, email: input.email, role: input.role, studentId: input.studentId };
      await session.privatePost('/accounts/invitations', body);
    },
    onSuccess: refresh,
  });
  return { resend, revoke, invite };
}

/** POST /api/accounts/invitations: a Trainer (names required) or a Student, either an existing ficha or a new one created with its invitation. */
export interface InviteUserInput { key: string; email: string; role: typeof Role.Trainer | typeof Role.Student; firstName?: string; lastName?: string; studentId?: number;
  /** Required only when a Student invitation creates a new ficha; never read back. */
  dni?: string }
