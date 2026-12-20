import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, empty, json, mockApi } from './api-mock';

const BUSINESS_DATE = '2026-12-03';
const row = (id: number, nombre: string, appAccessState: string, extra: Record<string, unknown> = {}) => ({
  id, nombre, apellido: 'Test', email: `${nombre.toLowerCase()}@example.com`, activo: true, paymentStatus: 'NoPayments',
  paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState, registered: false, accountLinked: false, ...extra,
});
const page = (items: unknown[]) => ({ items, page: 1, pageSize: 20, totalCount: items.length, businessDate: BUSINESS_DATE });

const FICHAS = [
  row(1, 'Libre', 'NoAccount'),
  row(2, 'Invitada', 'PendingInvitation', { accountLinked: true }),
  row(3, 'Inactiva', 'InactiveFicha', { activo: false }),
];
const STUDENTS = [
  row(4, 'Ana', 'Active', { registered: true, accountLinked: true }),
  row(5, 'Baja', 'AccessSuspended', { registered: true, accountLinked: true, activo: false, accessRestorable: true }),
];

function lifecycleApi() {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-token' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: ADMIN.role }]),
    'GET /api/trainers': () => json({ items: [], page: 1, pageSize: 100, totalCount: 0 }),
    'GET /api/students/roster': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      if (params.get('pageSize') === '1') return json({ ...page([]), totalCount: 1 });
      return json(page(params.get('registered') === 'true' ? STUDENTS : FICHAS));
    },
    'PATCH /api/students/1/deactivate': () => json({ ...FICHAS[0], activo: false }),
    'DELETE /api/students/1': () => empty(),
    'PATCH /api/students/4/unenroll': () => json({ ...STUDENTS[0], activo: false }),
  });
}

const menuFor = async (name: string) => {
  await userEvent.click(await screen.findByRole('button', { name: `Más acciones para ${name} Test` }));
  const labels = screen.getAllByRole('menuitem').map((item) => item.textContent);
  await userEvent.keyboard('{Escape}');
  return labels;
};

afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

describe('ficha and student lifecycle actions', () => {
  it('offers each ficha state its own actions', async () => {
    window.history.pushState({}, '', '/fichas');
    lifecycleApi();
    render(<App session={createSession()} />);
    await screen.findByText('Libre Test');

    const free = await menuFor('Libre');
    expect(free).toEqual(expect.arrayContaining(['Desactivar ficha', 'Eliminar ficha']));
    expect(free).not.toContain('Dar de baja');
    const invited = await menuFor('Invitada');
    expect(invited).toContain('Desactivar ficha');
    expect(invited).not.toContain('Eliminar ficha');
    const inactive = await menuFor('Inactiva');
    expect(inactive).toEqual(expect.arrayContaining(['Reactivar ficha', 'Eliminar ficha']));
    expect(inactive).not.toContain('Desactivar ficha');
  });

  it('offers Dar de baja to a registered student and Reactivar alumno once unenrolled, never Desactivar ficha', async () => {
    window.history.pushState({}, '', '/students');
    lifecycleApi();
    render(<App session={createSession()} />);
    await screen.findByText('Ana Test');

    const active = await menuFor('Ana');
    expect(active).toContain('Dar de baja');
    expect(active).not.toContain('Desactivar ficha');
    expect(active).not.toContain('Eliminar ficha');
    const unenrolled = await menuFor('Baja');
    expect(unenrolled).toContain('Reactivar alumno');
    expect(unenrolled).not.toContain('Dar de baja');
    expect(unenrolled).not.toContain('Desactivar ficha');
    expect(screen.getAllByText('Dado de baja').length).toBeGreaterThan(0);
  });

  it('confirms Desactivar ficha and Eliminar ficha with distinct dialogs and endpoints', async () => {
    window.history.pushState({}, '', '/fichas');
    const { calls } = lifecycleApi();
    render(<App session={createSession()} />);
    await screen.findByText('Libre Test');

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Libre Test' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Desactivar ficha' }));
    const deactivate = await screen.findByRole('dialog', { name: '¿Desactivar la ficha de Libre Test?' });
    expect(within(deactivate).getByText(/No se le pueden registrar pagos ni ingresos/)).toBeInTheDocument();
    await userEvent.click(within(deactivate).getByRole('button', { name: 'Desactivar ficha' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'PATCH' && call.path === '/api/students/1/deactivate')).toBe(true));
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Libre Test' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Eliminar ficha' }));
    const remove = await screen.findByRole('dialog', { name: '¿Eliminar la ficha de Libre Test?' });
    expect(within(remove).getByText(/Sus pagos registrados se conservan/)).toBeInTheDocument();
    await userEvent.click(within(remove).getByRole('button', { name: 'Eliminar ficha' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'DELETE' && call.path === '/api/students/1')).toBe(true));
  });

  it('explains that Dar de baja also leaves the ficha inactive', async () => {
    window.history.pushState({}, '', '/students');
    const { calls } = lifecycleApi();
    render(<App session={createSession()} />);
    await screen.findByText('Ana Test');
    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Ana Test' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Dar de baja' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Dar de baja a Ana Test?' });
    expect(within(dialog).getByText('Ana Test ya no va a poder entrar a la app y su ficha queda inactiva.')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de baja' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'PATCH' && call.path === '/api/students/4/unenroll')).toBe(true));
  });
});
