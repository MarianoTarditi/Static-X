import type { IconName } from '@/components/ui/Icon';
import { access } from '@/app/access';
import type { Account } from '@/app/session';

export interface NavItem { to: string; label: string; icon: IconName; visible: (account: Account) => boolean }
export interface NavSection { label: string; items: NavItem[] }

/** Sidebar entries, only for features the API exposes, filtered by the selected role. */
export const NAV_SECTIONS: NavSection[] = [
  {
    label: 'Paneles',
    items: [
      { to: '/dashboard', label: 'Panel', icon: 'home', visible: access.staff },
      { to: '/reportes', label: 'Reportes', icon: 'chart', visible: access.gymAdmin },
    ],
  },
  {
    label: 'Gestión',
    items: [
      { to: '/fichas', label: 'Fichas', icon: 'file', visible: access.staff },
      { to: '/students', label: 'Alumnos', icon: 'users', visible: access.staff },
      { to: '/entrenadores', label: 'Entrenadores', icon: 'dumbbell', visible: access.gymAdmin },
      { to: '/invitaciones', label: 'Invitaciones', icon: 'userCheck', visible: access.gymAdmin },
      { to: '/payments', label: 'Cobros', icon: 'card', visible: access.staff },
      { to: '/videos', label: 'Biblioteca de videos', icon: 'video', visible: access.trainer },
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
