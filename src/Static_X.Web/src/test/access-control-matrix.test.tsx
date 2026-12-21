import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen } from '@testing-library/react';
import { MemberPermissionsModal } from '@/features/access-control/components/AccessControlModals';
import { permissionSummary } from '@/features/access-control/components/PermissionMatrix';

const CATALOG = [{ module: 1, actions: [1, 5] }, { module: 2, actions: [1, 2, 5] }, { module: 6, actions: [1] }];
const GROUPS = [{ id: 2, name: 'Recepción', isDefault: false, memberCount: 1, permissions: [{ module: 2, action: 1 }] }];
const MEMBER = { accountId: 'a2', email: 'lucas@fenix.com', firstName: 'Lucas', lastName: 'Romero', role: 2 as const, isEnabled: true, isAccepted: true,
  isBlocked: false, isSelf: false, usesDefaultGroup: false, groupIds: [2], directPermissions: [{ module: 1, action: 1 }] };

afterEach(cleanup);

it('summarizes permissions by module, with Total on its own', () => {
  expect(permissionSummary([{ module: 2, action: 2 }, { module: 1, action: 5 }, { module: 2, action: 1 }]).map((item) => item.text))
    .toEqual(['Alumnos: Total', 'Cobros: Consultar, Alta']);
});

it('shows what the checked groups grant as fixed boxes and disables the actions that do not apply', () => {
  render(<MemberPermissionsModal member={MEMBER} groups={GROUPS} catalog={CATALOG} busy={false} onSave={vi.fn()} onClose={vi.fn()} />);
  expect(screen.getByRole('checkbox', { name: 'Recepción' })).toBeChecked();
  const inherited = screen.getByRole('checkbox', { name: 'Consultar en Cobros, otorgado por Recepción' });
  expect(inherited).toBeChecked();
  expect(inherited).toBeDisabled();
  expect(screen.getByRole('checkbox', { name: 'Consultar en Alumnos' })).toBeChecked();
  expect(screen.getByRole('checkbox', { name: 'Total en Auditoría: no aplica' })).toBeDisabled();
});
