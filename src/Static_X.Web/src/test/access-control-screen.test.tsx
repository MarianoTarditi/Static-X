import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, empty, json, mockApi } from './api-mock';

const TRAINER = { accountId: 'person-2', email: 'lucas@example.com', firstName: 'Lucas', lastName: 'Romero', role: 2, isEnabled: true, isAccepted: true,
  isBlocked: false, isSelf: false, usesDefaultGroup: false, groupIds: [2], directPermissions: [] };

afterEach(() => { cleanup(); vi.unstubAllGlobals(); });

it('only offers managing the groups of the listed trainer, without state or blocking', async () => {
  window.history.pushState({}, '', '/usuarios');
  mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/gym-users': () => json([TRAINER]),
    'GET /api/permission-groups': () => json([{ id: 2, name: 'Recepción', isDefault: false, memberCount: 1, permissions: [{ module: 3, action: 1 }] }]),
    'GET /api/permission-groups/catalog': () => json([{ module: 3, actions: [1, 5] }]),
  });
  render(<App session={createSession()} />);
  const table = await screen.findByRole('table', { name: 'Usuarios del gimnasio' });
  expect(await within(table).findByText('Recepción')).toBeVisible();
  expect(within(table).queryByRole('columnheader', { name: 'Estado' })).not.toBeInTheDocument();
  await userEvent.click(within(table).getByRole('button', { name: 'Más acciones para Lucas Romero' }));
  expect(screen.getAllByRole('menuitem').map((item) => item.textContent)).toEqual(['Editar permisos']);
});

const group = (id: number, memberCount = 0) => ({ id, name: `Grupo ${id}`, isDefault: false, memberCount, permissions: [{ module: 3, action: 1 }] });

/** Twelve trainers and eleven groups: both tables need a second page. */
function fullApi() {
  let groups = Array.from({ length: 11 }, (_, index) => group(index + 1, index === 0 ? 2 : 0));
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/gym-users': () => json(Array.from({ length: 12 }, (_, index) => ({ ...TRAINER, accountId: `t-${index + 1}`, firstName: 'Persona', lastName: `N${index + 1}`, email: `n${index + 1}@example.com`, groupIds: [] }))),
    'GET /api/permission-groups': () => json(groups),
    'GET /api/permission-groups/catalog': () => json([{ module: 3, actions: [1, 5] }]),
    'DELETE /api/permission-groups/11': () => { groups = groups.filter((item) => item.id !== 11); return empty(); },
  });
}
const bodyRows = (table: HTMLElement) => within(table).getAllByRole('row').slice(1);

it('pages users ten at a time and returns to the first page when searching', async () => {
  window.history.pushState({}, '', '/usuarios');
  fullApi();
  render(<App session={createSession()} />);
  const table = await screen.findByRole('table', { name: 'Usuarios del gimnasio' });
  expect(await within(table).findByText('Persona N1')).toBeVisible();
  expect(bodyRows(table)).toHaveLength(10);
  await userEvent.click(screen.getByRole('button', { name: /^(Página )?2$/ }));
  expect(bodyRows(table)).toHaveLength(2);
  expect(within(table).getByText('Persona N12')).toBeVisible();
  await userEvent.type(screen.getByRole('searchbox', { name: /Buscar usuario/ }), 'persona');
  expect(within(table).getByText('Persona N1')).toBeVisible();
  expect(bodyRows(table)).toHaveLength(10);
});

it('pages groups, explains why one in use cannot be deleted and goes back a page when the last one empties', async () => {
  window.history.pushState({}, '', '/usuarios');
  const { calls } = fullApi();
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('tab', { name: /Grupos/ }));
  const table = await screen.findByRole('table', { name: /Grupos/ });
  expect(await within(table).findByText('Grupo 1')).toBeVisible();
  expect(bodyRows(table)).toHaveLength(10);
  expect(screen.queryByText(/El grupo predeterminado lo usan|Un grupo con usuarios no se puede/)).not.toBeInTheDocument();

  await userEvent.click(within(table).getByRole('button', { name: 'Más acciones para Grupo 1' }));
  await userEvent.click(screen.getByRole('menuitem', { name: 'Eliminar' }));
  expect(await screen.findByText('No se puede eliminar Grupo 1')).toBeVisible();
  expect(screen.getByText(/los inactivos también cuentan/)).toBeVisible();
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: /^(Página )?2$/ }));
  expect(bodyRows(table)).toHaveLength(1);
  await userEvent.click(within(table).getByRole('button', { name: 'Más acciones para Grupo 11' }));
  await userEvent.click(screen.getByRole('menuitem', { name: 'Eliminar' }));
  await userEvent.click(within(await screen.findByRole('dialog')).getByRole('button', { name: /Eliminar/ }));
  expect(await within(table).findByText('Grupo 1')).toBeVisible();
  expect(bodyRows(table)).toHaveLength(10);
  expect(calls.filter((call) => call.method === 'DELETE').map((call) => call.path)).toEqual(['/api/permission-groups/11']);
});
