import { describe, expect, it } from 'vitest';
import { visibleSections } from '@/components/layout/nav';
import { toPermissions } from '@/features/access-control/components/PermissionMatrix';
import type { Account } from '@/app/session';

const trainer: Account = { id: 't', gymId: 1, email: 't@example.com', role: 2, isPlatformAdministrator: false, membershipRevision: '0f8fad5b-d9cb-469f-a165-70867728950e' };
const admin: Account = { ...trainer, id: 'a', role: 1 };
const holding = (...permissions: string[]) => (module: number, action: number) => permissions.includes(`${module}:${action}`);
const everything = () => true;
const labels = (account: Account, can: (module: number, action: number) => boolean) =>
  visibleSections(account, can).flatMap((section) => section.items.map((item) => item.label));

describe('permission matrix', () => {
  it('drops actions already covered by Total', () => {
    expect(toPermissions(new Set(['4:1', '4:5', '2:1', '2:2']))).toEqual([
      { module: 4, action: 5 }, { module: 2, action: 1 }, { module: 2, action: 2 },
    ]);
  });
});

describe('navigation gating', () => {
  it('groups the administrator entries by daily work, people and administration', () => {
    expect(visibleSections(admin, everything).map((section) => [section.label, section.items.map((item) => item.to)])).toEqual([
      ['Día a día', ['/dashboard', '/recepcion', '/payments']],
      ['Personas', ['/students', '/fichas', '/entrenadores', '/invitaciones']],
      ['Administración', ['/reportes', '/auditoria', '/usuarios', '/configuracion']],
    ]);
  });

  it('drops the sections a trainer without permissions would see empty', () => {
    expect(visibleSections(trainer, holding()).map((section) => [section.label, section.items.map((item) => item.label)]))
      .toEqual([['Día a día', ['Panel']]]);
  });

  it('hides trainer entries their groups do not allow', () => {
    const visible = labels(trainer, holding('1:1', '4:1'));
    expect(visible).toContain('Alumnos');
    expect(visible).not.toContain('Cobros');
    expect(visible).not.toContain('Check-in');
  });

  it('offers a trainer with every permission the shared sections, never the administration ones', () => {
    expect(labels(trainer, everything)).toEqual(['Panel', 'Check-in', 'Cobros', 'Alumnos', 'Fichas', 'Invitaciones', 'Auditoría']);
    expect(labels(admin, everything)).toContain('Usuarios y permisos');
  });
});
