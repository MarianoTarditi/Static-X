import { describe, expect, it } from 'vitest';
import { visibleSections } from '@/components/layout/nav';
import { toPermissions } from '@/features/access-control/components/PermissionMatrix';
import type { Account } from '@/app/session';

const trainer: Account = { id: 't', gymId: 1, email: 't@example.com', role: 2, isPlatformAdministrator: false, membershipRevision: '0f8fad5b-d9cb-469f-a165-70867728950e' };
const admin: Account = { ...trainer, id: 'a', role: 1 };
const labels = (account: Account, permissions?: Set<string>) =>
  visibleSections(account, permissions).flatMap((section) => section.items.map((item) => item.label));

describe('permission matrix', () => {
  it('drops actions already covered by Total', () => {
    expect(toPermissions(new Set(['4:1', '4:5', '2:1', '2:2']))).toEqual([
      { module: 4, action: 5 }, { module: 2, action: 1 }, { module: 2, action: 2 },
    ]);
  });
});

describe('navigation gating', () => {
  it('hides trainer entries their groups do not allow', () => {
    const visible = labels(trainer, new Set(['1:1', '4:1']));
    expect(visible).toContain('Alumnos');
    expect(visible).not.toContain('Cobros');
    expect(visible).not.toContain('Check-in');
  });

  it('keeps every entry while permissions are unknown and shows the new administration screen only to administrators', () => {
    expect(labels(trainer)).toContain('Cobros');
    expect(labels(trainer)).not.toContain('Usuarios y permisos');
    expect(labels(admin)).toContain('Usuarios y permisos');
  });
});
