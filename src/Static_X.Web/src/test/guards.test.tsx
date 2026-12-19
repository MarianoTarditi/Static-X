import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { access } from '@/app/access';
import { RequireAccess, RequireSession } from '@/app/guards';
import { homePath, safeNext } from '@/app/routing';
import { parseAccount, type Account } from '@/app/session';
import { SessionProvider } from '@/app/SessionProvider';
import { createSession } from '@/app/session';
import { ADMIN, json, mockApi } from './api-mock';

afterEach(() => { vi.unstubAllGlobals(); });

const account = (overrides: Partial<Account>): Account => ({ ...parseAccount(ADMIN), ...overrides });

describe('landing routes', () => {
  it('lands platform admins on /gyms, admins on /students, trainers on /dashboard and Students on /app', () => {
    expect(homePath(account({ isPlatformAdministrator: true, gymId: null, role: 4, membershipRevision: null }))).toBe('/gyms');
    expect(homePath(account({ isPlatformAdministrator: true }))).toBe('/gyms');
    expect(homePath(account({ gymId: null, role: null, membershipRevision: null }))).toBe('/memberships');
    expect(homePath(account({ role: 1 }))).toBe('/students');
    expect(homePath(account({ role: 2 }))).toBe('/dashboard');
    expect(homePath(account({ role: 3 }))).toBe('/app');
  });

  it('accepts only same-app relative destinations', () => {
    expect(safeNext('/students?search=ana')).toBe('/students?search=ana');
    expect(safeNext('//evil.example')).toBeNull();
    expect(safeNext('https://evil.example')).toBeNull();
    expect(safeNext('/\\evil')).toBeNull();
    expect(safeNext('/login')).toBeNull();
  });

  it('rejects identities that break the API contract', () => {
    expect(() => parseAccount({ ...ADMIN, role: 3, gymId: null })).toThrow();
    expect(() => parseAccount({ ...ADMIN, membershipRevision: 'nope' })).toThrow();
  });
});

function renderGuarded(path: string) {
  const session = createSession();
  render(
    <SessionProvider session={session}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/login" element={<p>Pantalla de ingreso</p>} />
          <Route path="/app" element={<p>App del alumno</p>} />
          <Route element={<RequireSession />}>
            <Route element={<RequireAccess allow={access.staff} />}>
              <Route path="/students" element={<p>Listado de alumnos</p>} />
            </Route>
          </Route>
        </Routes>
      </MemoryRouter>
    </SessionProvider>,
  );
}

describe('route guards', () => {
  it('sends anonymous visitors to the login screen', async () => {
    mockApi({ 'GET /api/account/me': () => json({}, 401) });
    renderGuarded('/students');
    expect(await screen.findByText('Pantalla de ingreso')).toBeInTheDocument();
  });

  it('lets staff in and sends students to their landing route', async () => {
    mockApi({ 'GET /api/account/me': () => json(ADMIN), 'GET /api/account/csrf': () => json({ token: 't' }) });
    renderGuarded('/students');
    expect(await screen.findByText('Listado de alumnos')).toBeInTheDocument();
  });

  it('redirects a Student role away from staff routes', async () => {
    mockApi({ 'GET /api/account/me': () => json({ ...ADMIN, role: 3 }), 'GET /api/account/csrf': () => json({ token: 't' }) });
    renderGuarded('/students');
    expect(await screen.findByText('App del alumno')).toBeInTheDocument();
  });

  it('shows a Spanish reconnect screen when the identity cannot be confirmed', async () => {
    mockApi({ 'GET /api/account/me': () => json({}, 500) });
    renderGuarded('/students');
    expect(await screen.findByRole('heading', { name: 'No pudimos confirmar tu sesión' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Probar de nuevo' })).toBeInTheDocument();
  });
});
