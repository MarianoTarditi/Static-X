import type { IconName } from '@/components/ui/Icon';
import { access } from '@/app/access';
import type { Account } from '@/app/session';

export interface NavItem {
  to: string; label: string; icon: IconName; visible: (account: Account) => boolean;
  /** Permission ("module:action") a trainer needs to see the entry; the API enforces it on its own. */
  permission?: string;
}
export interface NavSection { label: string; items: NavItem[] }

/** Sidebar entries, only for features the API exposes, filtered by the selected role. */
export const NAV_SECTIONS: NavSection[] = [
  {
    label: 'Paneles',
    items: [
      { to: '/dashboard', label: 'Panel', icon: 'home', visible: access.staff },
      { to: '/reportes', label: 'Reportes', icon: 'chart', visible: access.gymAdmin },
      { to: '/auditoria', label: 'Auditoría', icon: 'eye', visible: access.staff, permission: '6:1' },
    ],
  },
  {
    label: 'Gestión',
    items: [
      { to: '/fichas', label: 'Fichas', icon: 'file', visible: access.staff, permission: '1:1' },
      { to: '/students', label: 'Alumnos', icon: 'users', visible: access.staff, permission: '1:1' },
      { to: '/entrenadores', label: 'Entrenadores', icon: 'dumbbell', visible: access.gymAdmin },
      { to: '/invitaciones', label: 'Invitaciones', icon: 'userCheck', visible: access.gymAdmin },
      { to: '/usuarios', label: 'Usuarios y permisos', icon: 'key', visible: access.gymAdmin },
      { to: '/payments', label: 'Cobros', icon: 'card', visible: access.staff, permission: '2:1' },
    ],
  },
  {
    label: 'Recepción',
    items: [{ to: '/recepcion', label: 'Check-in', icon: 'scan', visible: access.staff, permission: '3:2' }],
  },
  {
    label: 'Mi entrenamiento',
    items: [
      { to: '/app', label: 'Inicio', icon: 'home', visible: access.student },
      { to: '/app/rutina', label: 'Mi rutina', icon: 'dumbbell', visible: access.student },
      { to: '/app/pagos', label: 'Mis pagos', icon: 'card', visible: access.student },
    ],
  },
  {
    label: 'Plataforma',
    items: [
      { to: '/gyms', label: 'Gimnasios', icon: 'building', visible: access.platform },
      { to: '/plataforma/usuarios', label: 'Usuarios', icon: 'users', visible: access.platform },
      { to: '/plataforma/auditoria', label: 'Auditoría', icon: 'eye', visible: access.platform },
    ],
  },
  {
    label: 'Cuenta',
    items: [
      { to: '/configuracion', label: 'Configuración', icon: 'settings', visible: access.gymAdmin },
      { to: '/account', label: 'Mi cuenta', icon: 'user', visible: () => true },
    ],
  },
];

/** `permissions` is the trainer's effective set; while unknown (or for other roles) permission-gated entries stay visible. */
export function visibleSections(account: Account, permissions?: Set<string>): NavSection[] {
  return NAV_SECTIONS
    .map((section) => ({ ...section, items: section.items.filter((item) => item.visible(account) &&
      (!item.permission || !permissions || permissions.has(item.permission))) }))
    .filter((section) => section.items.length > 0);
}
