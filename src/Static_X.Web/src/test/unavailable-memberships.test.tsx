import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { ADMIN, empty, json, mockApi } from './api-mock';

const PERSON = { ...ADMIN, gymId: null, role: null, membershipRevision: null };

function personApi(memberships: unknown[], unavailable: unknown[] | null, account: unknown = PERSON) {
  return mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/csrf': () => json({ token: 'csrf-person' }),
    'GET /api/account/memberships': () => json(memberships),
    'GET /api/account/memberships/unavailable': () => (unavailable ? json(unavailable) : empty(503)),
    'POST /api/account/logout': () => empty(204),
  });
}

beforeEach(() => { window.history.pushState({}, '', '/memberships'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('MembershipSelectionScreen unavailable gyms', () => {
  it('explains a gym pending activation and refetches on Actualizar', async () => {
    const { calls } = personApi([], [{ gymId: 4, gymName: 'Prueba Gym', role: 1, status: 'PendingActivation' }]);
    render(<App session={createSession()} />);
    expect(await screen.findByText('Tu gimnasio «Prueba Gym» todavía no está habilitado')).toBeInTheDocument();
    expect(screen.getByText(/precio y habilitación/)).toBeInTheDocument();
    expect(screen.queryByText('Todavía no tenés gimnasios disponibles')).not.toBeInTheDocument();
    const before = calls.filter((call) => call.path === '/api/account/memberships/unavailable').length;
    await userEvent.click(screen.getByRole('button', { name: 'Actualizar' }));
    await vi.waitFor(() => expect(calls.filter((call) => call.path === '/api/account/memberships/unavailable').length).toBeGreaterThan(before));
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toBeInTheDocument();
  });

  it('explains a suspended gym and signs out', async () => {
    const { calls } = personApi([], [{ gymId: 5, gymName: 'Norte Gym', role: 2, status: 'Suspended' }]);
    render(<App session={createSession()} />);
    expect(await screen.findByText('El gimnasio «Norte Gym» está suspendido')).toBeInTheDocument();
    expect(screen.getByText(/Comunicate con Static-X para reactivarlo/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cerrar sesión' }));
    await vi.waitFor(() => expect(calls.some((call) => call.method === 'POST' && call.path === '/api/account/logout')).toBe(true));
  });

  it('keeps the generic empty state when there is nothing at all, even if the unavailable list fails', async () => {
    personApi([], null);
    render(<App session={createSession()} />);
    expect(await screen.findByText('Todavía no tenés gimnasios disponibles')).toBeInTheDocument();
  });

  it('lists unavailable gyms as disabled rows below selectable ones', async () => {
    personApi([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }, { gymId: 8, gymName: 'Sur Gym', role: 2 }],
      [{ gymId: 4, gymName: 'Prueba Gym', role: 1, status: 'PendingActivation' }, { gymId: 5, gymName: 'Norte Gym', role: 2, status: 'Suspended' }]);
    render(<App session={createSession()} />);
    expect(await screen.findByText('Pendiente de habilitación')).toBeInTheDocument();
    expect(screen.getByText('Suspendido')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Fénix Training Club/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Prueba Gym/ })).not.toBeInTheDocument();
    expect(screen.getByText('Prueba Gym').closest('[aria-disabled="true"]')).not.toBeNull();
  });
});

describe('MembershipSelectionScreen create gym', () => {
  it('lets a gym administrator create another gym and refreshes the lists', async () => {
    const { calls } = mockApi({
      'GET /api/account/me': () => json(PERSON),
      'GET /api/account/csrf': () => json({ token: 'csrf-person' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
      'GET /api/account/memberships/unavailable': () => json([]),
      'POST /api/account/gyms': () => json(12),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Crear gimnasio' }));
    const before = calls.filter((call) => call.path === '/api/account/memberships').length;
    await userEvent.click(screen.getAllByRole('button', { name: 'Crear gimnasio' }).at(-1)!);
    expect(await screen.findByText(/Escribí el nombre del gimnasio/)).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Nombre del gimnasio'), '  Sede Norte ');
    await userEvent.click(screen.getAllByRole('button', { name: 'Crear gimnasio' }).at(-1)!);
    expect(await screen.findByText('Gimnasio creado. Static-X lo va a habilitar en breve.')).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/account/gyms');
    expect(post?.body).toMatchObject({ gymName: 'Sede Norte' });
    expect(typeof (post?.body as { key?: unknown }).key).toBe('string');
    await vi.waitFor(() => expect(calls.filter((call) => call.path === '/api/account/memberships').length).toBeGreaterThan(before));
  });

  it('hides the create button from people without an administrator membership', async () => {
    personApi([{ gymId: 8, gymName: 'Sur Gym', role: 2 }, { gymId: 9, gymName: 'Oeste Gym', role: 3 }], []);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('button', { name: /Sur Gym/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Crear gimnasio' })).not.toBeInTheDocument();
  });
});
