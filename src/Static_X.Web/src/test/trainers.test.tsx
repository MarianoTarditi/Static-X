import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINERS = [
  { accountId: 'acc-carla', email: 'CARLA@GMAIL.COM', isEnabled: true, emailConfirmed: true },
  { accountId: 'acc-sergio', email: 'sergio@gmail.com', isEnabled: true, emailConfirmed: false },
];
const INVITATIONS = [{
  accountId: 'acc-sergio', email: 'SERGIO@GMAIL.COM', role: 2, status: 'Pending',
  queuedAt: '2026-12-01T12:00:00Z', expiresAt: '2026-12-08T12:00:00Z', nextResendAt: '2026-12-01T13:00:00Z',
}];

function trainersApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/trainers': () => json({ items: TRAINERS, page: 1, pageSize: 20, totalCount: 2 }),
    'GET /api/accounts/invitations': () => json({ items: INVITATIONS, totalCount: 1 }),
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/trainers'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('TrainersScreen', () => {
  it('lists trainers with their app state and the pending Trainer invitations', async () => {
    const { calls } = trainersApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    expect(await within(main).findByText('carla@gmail.com')).toBeInTheDocument();
    expect(within(main).getByText('Activa')).toBeInTheDocument();
    expect(within(main).getByText('Invitación enviada')).toBeInTheDocument();
    expect(await within(main).findByRole('button', { name: 'Reenviar la invitación de sergio@gmail.com' })).toBeEnabled();
    expect(calls.some((call) => call.path === '/api/accounts/invitations?role=2&offset=0&pageSize=25')).toBe(true);
    expect(document.title).toBe('Entrenadores, Static-X');
  });

  it('deactivates access only after confirmation and offers undo', async () => {
    const { calls } = trainersApi({
      'PATCH /api/trainers/acc-carla/deactivate': () => empty(204),
      'PATCH /api/trainers/acc-carla/reactivate': () => empty(204),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Acciones para carla@gmail.com' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Desactivar acceso' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Desactivar el acceso de carla@gmail.com?' });
    expect(calls.some((call) => call.method === 'PATCH')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Desactivar acceso' }));
    expect(await screen.findByText('Acceso desactivado')).toBeInTheDocument();
    const patch = calls.find((call) => call.method === 'PATCH')!;
    expect(patch.path).toBe('/api/trainers/acc-carla/deactivate');
    expect(patch.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    await userEvent.click(screen.getByRole('button', { name: 'Deshacer' }));
    expect(await screen.findByText('Acceso reactivado')).toBeInTheDocument();
  });

  it('invites a trainer by email with role 2 and an opaque request key', async () => {
    const { calls } = trainersApi({ 'POST /api/accounts/invitations': () => json({ accountId: 'acc-new' }) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Invitar entrenador' }));
    const dialog = await screen.findByRole('dialog', { name: 'Invitar entrenador' });
    await userEvent.type(within(dialog).getByLabelText('Email'), 'nuevo');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(within(dialog).getByText('Ingresá un email válido. Por ejemplo: carla@gmail.com')).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Email'), '@gmail.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar invitación' }));
    expect(await screen.findByText('Invitación enviada', { selector: 'strong' })).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/accounts/invitations')!;
    expect(post.body).toMatchObject({ email: 'nuevo@gmail.com', role: 2 });
    expect((post.body as { key: string }).key.length).toBeGreaterThan(0);
  });
});
