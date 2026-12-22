import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { Role, type RoleValue } from '@/app/roles';

/** PermissionModule catalog values (machine contract). */
export const Module = { Students: 1, Payments: 2, Reception: 3, Routines: 4, Invitations: 5, Audit: 6 } as const;
/** PermissionAction catalog values (machine contract); Full grants every action of the module. */
export const Action = { View: 1, Create: 2, Update: 3, Delete: 4, Full: 5 } as const;

export interface Permission { module: number; action: number }
/** `implications` lists what each action brings along; the server computes them, so they are never saved. */
export interface CatalogModule { module: number; actions: number[]; implications?: { action: number; implies: Permission[] }[] }
export interface PermissionGroup { id: number; name: string; isDefault: boolean; memberCount: number; permissions: Permission[] }
export interface StaffMember {
  accountId: string; email: string; firstName: string; lastName: string; role: RoleValue; isEnabled: boolean; isAccepted: boolean;
  isBlocked: boolean; isSelf: boolean; usesDefaultGroup: boolean; groupIds: number[]; directPermissions: Permission[];
}
export interface PlatformMembership { gymId: number; gymName: string; role: RoleValue; isEnabled: boolean; isBlocked: boolean }
export interface PlatformUser {
  accountId: string; email: string; firstName: string; lastName: string; isEnabled: boolean; emailConfirmed: boolean;
  isPlatformAdministrator: boolean; isSelf: boolean; memberships: PlatformMembership[];
}
export interface PlatformUserPage { items: PlatformUser[]; page: number; pageSize: number; totalCount: number }

export const permissionKey = (permission: Permission) => `${permission.module}:${permission.action}`;

function array(value: unknown): unknown[] {
  if (!Array.isArray(value)) throw new Error('Invalid response');
  return value;
}
function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid response');
  return value as Record<string, unknown>;
}
const text = (value: unknown) => (typeof value === 'string' ? value : '');
const permissions = (value: unknown): Permission[] => array(value).map((item) => {
  const p = record(item);
  if (!Number.isSafeInteger(p.module) || !Number.isSafeInteger(p.action)) throw new Error('Invalid permission');
  return { module: p.module as number, action: p.action as number };
});

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** Modules and the actions that apply to each one (GET /api/permission-groups/catalog). */
export function usePermissionCatalog() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['access-control', 'catalog', ...identity],
    queryFn: async ({ signal }) => array(await session.privateGet('/permission-groups/catalog', signal)).map((item) => {
      const m = record(item);
      return {
        module: m.module as number, actions: array(m.actions).map((action) => action as number),
        implications: array(m.implications ?? []).map((entry) => {
          const implication = record(entry);
          return { action: implication.action as number, implies: permissions(implication.implies) };
        }),
      } satisfies CatalogModule;
    }),
    staleTime: Infinity,
  });
}

/** Gym permission groups; the first read creates the default "Entrenadores" group. */
export function usePermissionGroups() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['access-control', 'groups', ...identity],
    queryFn: async ({ signal }) => array(await session.privateGet('/permission-groups', signal)).map((item) => {
      const g = record(item);
      return { id: g.id as number, name: text(g.name), isDefault: g.isDefault === true, memberCount: (g.memberCount as number) ?? 0,
        permissions: permissions(g.permissions) } satisfies PermissionGroup;
    }),
  });
}

/** Active gym administrators and trainers with their groups and direct permissions. */
export function useGymStaff() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['access-control', 'staff', ...identity],
    queryFn: async ({ signal }) => array(await session.privateGet('/gym-users', signal)).map((item) => {
      const s = record(item);
      return {
        accountId: text(s.accountId), email: text(s.email), firstName: text(s.firstName), lastName: text(s.lastName), role: s.role as RoleValue,
        isEnabled: s.isEnabled === true, isAccepted: s.isAccepted === true, isBlocked: s.isBlocked === true, isSelf: s.isSelf === true,
        usesDefaultGroup: s.usesDefaultGroup === true, groupIds: array(s.groupIds).map((id) => id as number),
        directPermissions: permissions(s.directPermissions),
      } satisfies StaffMember;
    }),
    // Access is managed in other screens, so a deactivated person must leave the list on the next visit.
    staleTime: 0,
  });
}

/** Group and assignment writes; every success refreshes groups and staff. */
export function useAccessControlMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['access-control'] });
  const saveGroup = useMutation({
    mutationFn: async ({ id, name, permissions: list }: { id?: number; name: string; permissions: Permission[] }) => {
      const body = { name, permissions: list };
      if (id) await session.privatePut(`/permission-groups/${id}`, body);
      else await session.privatePost('/permission-groups', body);
    },
    onSuccess: refresh,
  });
  const deleteGroup = useMutation({
    mutationFn: async (id: number) => { await session.privateDelete(`/permission-groups/${id}`); },
    onSuccess: refresh,
  });
  const assign = useMutation({
    mutationFn: async ({ accountId, groupIds, permissions: list }: { accountId: string; groupIds: number[]; permissions: Permission[] }) => {
      await session.privatePut(`/gym-users/${encodeURIComponent(accountId)}/permissions`, { groupIds, permissions: list });
    },
    onSuccess: refresh,
  });
  return { saveGroup, deleteGroup, assign };
}

/**
 * Effective permissions of the selected membership (GET /api/account/permissions), implied ones included.
 * Screens read them through useCan, which also covers administrators and the loading state.
 */
export function useMyPermissions(enabled: boolean) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['access-control', 'mine', ...identity],
    queryFn: async ({ signal }) => new Set(permissions(await session.privateGet('/account/permissions', signal)).map(permissionKey)),
    enabled,
  });
}

/** People on the platform, filtered by email or name (GET /api/platform/users). */
export function usePlatformUsers(search: string, page: number, pageSize: number) {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['platform-users', ...identity, search, page, pageSize],
    queryFn: async ({ signal }) => {
      const query = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
      if (search) query.set('search', search);
      const p = record(await session.privateGet(`/platform/users?${query.toString()}`, signal));
      const items = array(p.items).map((item) => {
        const u = record(item);
        return {
          accountId: text(u.accountId), email: text(u.email), firstName: text(u.firstName), lastName: text(u.lastName),
          isEnabled: u.isEnabled === true, emailConfirmed: u.emailConfirmed === true, isPlatformAdministrator: u.isPlatformAdministrator === true,
          isSelf: u.isSelf === true, memberships: array(u.memberships).map((entry) => {
            const m = record(entry);
            return { gymId: m.gymId as number, gymName: text(m.gymName), role: m.role as RoleValue, isEnabled: m.isEnabled === true, isBlocked: m.isBlocked === true };
          }),
        } satisfies PlatformUser;
      });
      return { items, page: p.page as number, pageSize: p.pageSize as number, totalCount: p.totalCount as number } satisfies PlatformUserPage;
    },
  });
}

/** Platform-wide blocking and platform administrator grants. */
export function usePlatformUserMutations() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: ['platform-users'] });
  const setEnabled = useMutation({
    mutationFn: async ({ accountId, enabled }: { accountId: string; enabled: boolean }) => {
      await session.privatePatch(`/platform/users/${encodeURIComponent(accountId)}/${enabled ? 'unblock' : 'block'}`);
    },
    onSuccess: refresh,
  });
  const setAdministrator = useMutation({
    mutationFn: async ({ accountId, grant }: { accountId: string; grant: boolean }) => {
      await session.privatePatch(`/platform/users/${encodeURIComponent(accountId)}/platform-admin/${grant ? 'grant' : 'revoke'}`);
    },
    onSuccess: refresh,
  });
  return { setEnabled, setAdministrator };
}

export const isAdministrator = (member: Pick<StaffMember, 'role'>) => member.role === Role.GymAdmin;
