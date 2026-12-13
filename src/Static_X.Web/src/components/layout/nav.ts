import type { IconName } from '@/components/ui/Icon';
import { access } from '@/app/access';
import type { Account } from '@/app/session';

export interface NavItem { to: string; label: string; icon: IconName; visible: (account: Account) => boolean }
export interface NavSection { label: string; items: NavItem[] }

/** Sidebar entries, only for features the API exposes, filtered by the selected role. */
export const NAV_SECTIONS: NavSection[] = [
  {
    label: 'Gestión',
    items: [
      { to: '/dashboard', label: 'Panel', icon: 'home', visible: access.gymAdmin },
      { to: '/students', label: 'Alumnos', icon: 'users', visible: access.staff },
      { to: '/payments', label: 'Cobros', icon: 'card', visible: access.staff },
      { to: '/clases', label: 'Clases', icon: 'calendar', visible: access.gymAdmin },
      { to: '/agenda', label: 'Mi agenda', icon: 'calendar', visible: access.trainer },
      { to: '/videos', label: 'Biblioteca de videos', icon: 'video', visible: access.trainer },
      { to: '/trainers', label: 'Entrenadores', icon: 'userCheck', visible: access.gymAdmin },
      { to: '/reportes', label: 'Reportes', icon: 'chart', visible: access.gymAdmin },
      { to: '/recordatorios', label: 'Recordatorios', icon: 'bell', visible: access.gymAdmin },
    ],
  },
  {
    label: 'Recepción',
    items: [{ to: '/recepcion', label: 'Check-in', icon: 'scan', visible: access.staff }],
  },
  {
    label: 'Mi entrenamiento',
    items: [
      { to: '/app', label: 'Mi rutina y cuota', icon: 'dumbbell', visible: access.student },
      { to: '/app/clases', label: 'Clases', icon: 'calendar', visible: access.student },
      { to: '/videos', label: 'Biblioteca de videos', icon: 'video', visible: access.student },
    ],
  },
  {
    label: 'Plataforma',
    items: [{ to: '/gyms', label: 'Gimnasios', icon: 'building', visible: access.platform }],
  },
  {
    label: 'Cuenta',
    items: [
      { to: '/configuracion', label: 'Configuración', icon: 'settings', visible: access.gymAdmin },
      { to: '/account', label: 'Mi cuenta', icon: 'user', visible: () => true },
    ],
  },
];

export function visibleSections(account: Account): NavSection[] {
  return NAV_SECTIONS
    .map((section) => ({ ...section, items: section.items.filter((item) => item.visible(account)) }))
    .filter((section) => section.items.length > 0);
}
