import { Icon, type IconName } from '@/components/ui/Icon';
import type { AppAccessState } from '../api';

const ACCESS: Record<AppAccessState, { label: string; icon: IconName; className: string }> = {
  Active: { label: 'Activa', icon: 'success', className: 'sx-access is-on' },
  PendingInvitation: { label: 'Invitación enviada', icon: 'mail', className: 'sx-access is-pending' },
  NoAccount: { label: 'Sin cuenta', icon: 'user', className: 'sx-access' },
  InactiveFicha: { label: 'Ficha inactiva', icon: 'ban', className: 'sx-access' },
  AccessSuspended: { label: 'Acceso suspendido', icon: 'lock', className: 'sx-access is-warning' },
  InvitationExpired: { label: 'Invitación vencida', icon: 'clock', className: 'sx-access is-warning' },
};

/** Spanish labels for the app admission filter and badges (machine values stay in English). */
export const APP_ACCESS_LABEL: Record<AppAccessState, string> = {
  Active: 'Activa', PendingInvitation: 'Invitación enviada', NoAccount: 'Sin cuenta',
  InactiveFicha: 'Ficha inactiva', AccessSuspended: 'Acceso suspendido', InvitationExpired: 'Invitación vencida',
};

/** Alumnos wording: a registered student whose access is suspended reads «Dado de baja». */
export const UNENROLLED_LABEL = 'Dado de baja';

/** App admission state with its icon (sx-access), never color alone; registered students read «Dado de baja» when suspended. */
export function AppAccess({ state, registered = false, label: override }: { state: AppAccessState; registered?: boolean; label?: string }) {
  const access = ACCESS[state];
  const label = override ?? (registered && (state === 'AccessSuspended' || state === 'InactiveFicha') ? UNENROLLED_LABEL : access.label);
  return <span className={access.className}><Icon name={access.icon} />{label}</span>;
}
