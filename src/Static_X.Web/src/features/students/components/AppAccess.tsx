import { Icon, type IconName } from '@/components/ui/Icon';
import type { AppAccessState } from '../api';

const ACCESS: Record<AppAccessState, { label: string; icon: IconName; className: string }> = {
  Active: { label: 'Activa', icon: 'success', className: 'sx-access is-on' },
  PendingInvitation: { label: 'Invitación enviada', icon: 'mail', className: 'sx-access is-pending' },
  NoAccount: { label: 'Sin cuenta', icon: 'user', className: 'sx-access' },
  Unavailable: { label: 'No disponible', icon: 'ban', className: 'sx-access' },
};

/** Spanish labels for the app admission filter and badges (machine values stay in English). */
export const APP_ACCESS_LABEL: Record<AppAccessState, string> = {
  Active: 'Activa', PendingInvitation: 'Invitación enviada', NoAccount: 'Sin cuenta', Unavailable: 'No disponible',
};

/** App admission state with its icon (sx-access), never color alone. */
export function AppAccess({ state }: { state: AppAccessState }) {
  const access = ACCESS[state];
  return <span className={access.className}><Icon name={access.icon} />{access.label}</span>;
}
