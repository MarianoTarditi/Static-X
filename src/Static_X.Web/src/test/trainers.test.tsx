import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseTrainerPage } from '@/features/trainers/api';
import { ADMIN, json, mockApi } from './api-mock';

const trainer = (accountId: string, firstName: string, overrides: Record<string, unknown>) => ({
  accountId, email: `${accountId}@example.com`, firstName, lastName: 'Gómez', isEnabled: false, emailConfirmed: true,
  activatedAt: null, lastInvitedAt: null, deactivatedAt: null, assignedStudentCount: 0, isAccepted: false, isBlocked: false, ...overrides,
});
const TRAINERS = [
  trainer('ana', 'Ana', { isAccepted: true, isEnabled: true, activatedAt: '2026-10-05T13:00:00Z', assignedStudentCount: 4 }),
  trainer('beto', 'Beto', { isAccepted: true, isBlocked: true, activatedAt: '2026-09-01T13:00:00Z', deactivatedAt: '2026-11-20T13:00:00Z', assignedStudentCount: 1 }),
  // Pending: not accepted yet, even though the membership row reports enablement.
  trainer('caro', 'Caro', { isEnabled: true, lastInvitedAt: '2026-12-01T13:00:00Z' }),
];
const INVITATION = { accountId: 'caro', email: 'caro@example.com', role: 2, status: 'Pending', queuedAt: '2026-12-01T13:00:00Z',
  expiresAt: '2026-12-08T13:00:00Z', nextResendAt: '2026-12-01T14:00:00Z', revokedAt: null };

function renderTrainers() {
  window.history.pushState({}, '', '/entrenadores');
  mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-token' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/trainers': () => json({ items: TRAINERS, page: 1, pageSize: 100, totalCount: TRAINERS.length }),
    'GET /api/accounts/invitations': () => json({ items: [INVITATION], totalCount: 1 }),
    'GET /api/students/roster': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      const items = params.get('trainer') === 'ana' && params.get('pageSize') !== '1' ? [ROSTER_ROW] : [];
      return json({ items, page: 1, pageSize: 20, totalCount: params.get('trainer') === 'ana' ? 2 : 0, businessDate: '2026-12-03' });
    },
  });
  render(<App session={createSession()} />);
}
const ROSTER_ROW = { id: 1, nombre: 'Julieta', apellido: 'Paz', email: 'julieta@example.com', activo: true, paymentStatus: 'NoPayments',
  paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState: 'Active', registered: true };
const rosterCalls = () => vi.mocked(fetch).mock.calls.map(([input]) => new URL(String(input), 'https://localhost'))
  .filter((url) => url.pathname === '/api/students/roster');
const rowOf = async (name: string) => (await screen.findByText(name)).closest('tr')!;
const menuItems = () => screen.getAllByRole('menuitem').map((item) => item.textContent);

afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

describe('TrainersScreen', () => {
  it('shows assigned students, registration date and last event columns', async () => {
    renderTrainers();
    const table = await screen.findByRole('table', { name: 'Entrenadores' });
    const headers = within(table).getAllByRole('columnheader').map((header) => header.textContent);
    expect(headers).toEqual(expect.arrayContaining(['Entrenador', 'Estado de la cuenta', 'Alumnos asignados', 'Fecha de registro', 'Último evento']));
    const ana = await rowOf('Ana Gómez');
    expect(within(ana).getByText('4')).toBeInTheDocument();
    expect(within(ana).getAllByText('05/10/2026').length).toBeGreaterThan(0);
    expect(within(await rowOf('Caro Gómez')).getByText('Pendiente')).toBeInTheDocument();
    expect(within(await rowOf('Beto Gómez')).getByText('01/09/2026')).toBeInTheDocument();
    expect(screen.queryByText('No disponible')).not.toBeInTheDocument();
  });

  it('labels pending, active and suspended trainers consistently', async () => {
    renderTrainers();
    expect(within(await rowOf('Ana Gómez')).getByText('Activo')).toBeInTheDocument();
    expect(within(await rowOf('Beto Gómez')).getByText('Suspendido')).toBeInTheDocument();
    expect(within(await rowOf('Caro Gómez')).getByText('Invitación pendiente')).toBeInTheDocument();
  });

  it('offers only the actions that match each state, also on right click', async () => {
    renderTrainers();
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para Ana Gómez' }));
    expect(menuItems()).toEqual(['Ver alumnos asignados', 'Desactivar acceso']);
    await userEvent.keyboard('{Escape}');

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Beto Gómez' }));
    expect(menuItems()).toEqual(['Ver alumnos asignados', 'Reactivar acceso']);
    await userEvent.keyboard('{Escape}');

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Caro Gómez' }));
    expect(menuItems()).toEqual(['Ver alumnos asignados', 'Reenviar invitación', 'Cancelar invitación']);
    await userEvent.keyboard('{Escape}');

    fireEvent.contextMenu(within(await rowOf('Caro Gómez')).getByText('caro@example.com'));
    expect(menuItems()).not.toContain('Desactivar acceso');
    expect(menuItems()).not.toContain('Reactivar acceso');
    expect(menuItems()).toContain('Ver alumnos asignados');
  });

  it('opens the roster filtered by the trainer from the assigned count and removes the chip', async () => {
    renderTrainers();
    await userEvent.click(await screen.findByRole('link', { name: 'Ver 4 alumnos asignados a Ana Gómez' }));
    expect(await screen.findByRole('heading', { name: 'Alumnos', level: 1 })).toBeInTheDocument();
    expect(window.location.search).toBe('?entrenador=ana');
    const chip = await screen.findByRole('button', { name: 'Quitar filtro Entrenador: Ana Gómez' });
    expect(await screen.findByRole('link', { name: /Ver la ficha de Julieta Paz/ })).toBeInTheDocument();
    expect(rosterCalls().filter((url) => url.searchParams.get('pageSize') !== '1').every((url) => url.searchParams.get('trainer') === 'ana')).toBe(true);
    expect(screen.getByRole('button', { name: 'Ver 2 en Fichas' })).toBeInTheDocument();

    const before = rosterCalls().length;
    await userEvent.click(chip);
    await waitFor(() => expect(window.location.search).toBe(''));
    expect(screen.queryByRole('button', { name: /Quitar filtro Entrenador/ })).not.toBeInTheDocument();
    await waitFor(() => expect(rosterCalls().slice(before).some((url) => !url.searchParams.has('trainer'))).toBe(true));
  });

  it('opens the filtered roster from the row menu', async () => {
    renderTrainers();
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para Beto Gómez' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Ver alumnos asignados' }));
    await waitFor(() => expect(window.location.pathname + window.location.search).toBe('/students?entrenador=beto'));
  });
});

describe('parseTrainerPage', () => {
  const page = (assignedStudentCount: unknown) => ({ items: [{ ...TRAINERS[0], assignedStudentCount }], page: 1, pageSize: 20, totalCount: 1 });
  it.each([-1, 1.5, '3'])('rejects an invalid assigned student count (%s)', (count) => {
    expect(() => parseTrainerPage(page(count))).toThrow('Invalid assigned student count');
  });
  it('accepts a valid or missing count', () => {
    expect(parseTrainerPage(page(2)).items[0]?.assignedStudentCount).toBe(2);
    expect(parseTrainerPage(page(null)).items[0]?.assignedStudentCount).toBeNull();
  });
});
