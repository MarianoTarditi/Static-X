import type { IconName } from '@/components/ui/Icon';
import { access } from '@/app/access';
import type { Account } from '@/app/session';
import { Action, Module, type Permission } from '@/features/access-control/api';

export interface NavItem {
  to: string; label: string; icon: IconName; visible: (account: Account) => boolean;
  /** Permission a trainer needs to see the entry; the API enforces it on its own. */
  permission?: Permission;
}
export interface NavSection { label: string; items: NavItem[] }

const view = (module: number): Permission => ({ module, action: Action.View });

/** Sidebar entries, only for features the API exposes, filtered by the selected role. "Mi cuenta" lives in the top bar user menu. */
export const NAV_SECTIONS: NavSection[] = [
  {
    label: 'Día a día',
    items: [
      { to: '/dashboard', label: 'Panel', icon: 'home', visible: access.staff },
      { to: '/recepcion', label: 'Check-in', icon: 'scan', visible: access.staff, permission: view(Module.Reception) },
      { to: '/payments', label: 'Cobros', icon: 'card', visible: access.staff, permission: view(Module.Payments) },
    ],
  },
  {
    label: 'Personas',
    items: [
      { to: '/students', label: 'Alumnos', icon: 'users', visible: access.staff, permission: view(Module.Students) },
      { to: '/fichas', label: 'Fichas', icon: 'file', visible: access.staff, permission: view(Module.Students) },
      { to: '/entrenadores', label: 'Entrenadores', icon: 'dumbbell', visible: access.gymAdmin },
      { to: '/invitaciones', label: 'Invitaciones', icon: 'userCheck', visible: access.staff, permission: view(Module.Invitations) },
    ],
  },
  {
    label: 'Administración',
    items: [
      { to: '/reportes', label: 'Reportes', icon: 'chart', visible: access.gymAdmin },
      { to: '/auditoria', label: 'Auditoría', icon: 'eye', visible: access.staff, permission: view(Module.Audit) },
      { to: '/usuarios', label: 'Usuarios y permisos', icon: 'key', visible: access.gymAdmin },
      { to: '/configuracion', label: 'Configuración', icon: 'settings', visible: access.gymAdmin },
    ],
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
];

/** Entries of the account's role whose permission `can` confirms; while permissions are unknown the gated entries stay hidden. */
export function visibleSections(account: Account, can: (module: number, action: number) => boolean): NavSection[] {
  return NAV_SECTIONS
    .map((section) => ({ ...section, items: section.items.filter((item) => item.visible(account) &&
      (!item.permission || can(item.permission.module, item.permission.action))) }))
    .filter((section) => section.items.length > 0);
}
