import { access } from '@/app/access';
import { useSession } from '@/app/SessionProvider';
import { permissionKey, useMyPermissions } from './api';

export interface Permissions {
  /** True when the current account holds the action; false while unknown, so nothing flashes nor requests what would be refused. */
  can: (module: number, action: number) => boolean;
  /** The trainer's permissions are still loading. */
  pending: boolean;
  /** They could not be loaded: nothing is granted until `retry` succeeds. */
  failed: boolean;
  retry: () => void;
}

/**
 * Permissions of the current account, the only source screens use to show options and enable requests.
 * Administrators hold everything; trainers what their groups grant, implied permissions included. The API checks every request on its own.
 */
export function useCan(): Permissions {
  const { state } = useSession();
  const account = state.status === 'authenticated' ? state.account : null;
  const isAdmin = account !== null && access.gymAdmin(account);
  const isTrainer = account !== null && access.trainer(account);
  const mine = useMyPermissions(isTrainer);
  return {
    can: (module, action) => isAdmin || (isTrainer && mine.data?.has(permissionKey({ module, action })) === true),
    pending: isTrainer && mine.isPending,
    failed: isTrainer && mine.isError && mine.data === undefined,
    retry: () => void mine.refetch(),
  };
}
