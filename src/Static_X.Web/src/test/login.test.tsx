import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi } from './api-mock';

beforeEach(() => { window.history.pushState({}, '', '/login'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('LoginScreen', () => {
  it('renders the Spanish sign-in form with the page title', async () => {
    mockApi({ 'GET /api/account/me': () => json({}, 401) });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Hola de nuevo' })).toBeInTheDocument();
    expect(screen.getByLabelText('Correo electrónico')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '¿Olvidaste tu contraseña?' })).toBeInTheDocument();
    expect(document.title).toBe('Ingresar, Static-X');
  });

  it('validates empty fields before calling the API', async () => {
    const { calls } = mockApi({ 'GET /api/account/me': () => json({}, 401) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Iniciar sesión' }));
    expect(screen.getByText('Ingresá tu correo electrónico.')).toBeInTheDocument();
    expect(screen.getByText('Ingresá tu contraseña.')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/account/login')).toBe(false);
  });

  it('signs in with the English contract and CSRF header, then lands staff on Alumnos', async () => {
    let csrfCount = 0;
    const { calls } = mockApi({
      'GET /api/account/me': () => json({}, 401),
      'GET /api/account/csrf': () => json({ token: `token-${++csrfCount}` }),
      'POST /api/account/login': () => json(ADMIN),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
      'GET /api/students/roster': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0, businessDate: '2026-12-03' }),
    });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('Correo electrónico'), 'agus@example.com');
    await userEvent.type(screen.getByLabelText('Contraseña'), 'Secreta1!');
    await userEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));

    expect(await screen.findByRole('heading', { name: 'Alumnos', level: 1 })).toBeInTheDocument();
    const login = calls.find((call) => call.path === '/api/account/login')!;
    expect(login.body).toEqual({ email: 'agus@example.com', password: 'Secreta1!' });
    expect(login.headers.get(CSRF_HEADER)).toBe('token-1');
    // The anonymous token is replaced after the identity changes.
    expect(csrfCount).toBeGreaterThanOrEqual(2);
  });

  it('shows a safe Spanish error for rejected credentials', async () => {
    mockApi({
      'GET /api/account/me': () => json({}, 401),
      'GET /api/account/csrf': () => json({ token: 't' }),
      'POST /api/account/login': () => json({ title: 'Invalid credentials.' }, 401),
    });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('Correo electrónico'), 'agus@example.com');
    await userEvent.type(screen.getByLabelText('Contraseña'), 'mala');
    await userEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos iniciar sesión. Revisá el correo y la contraseña.');
    expect(screen.queryByText(/Invalid credentials/)).not.toBeInTheDocument();
  });

  it('shows the unenrolled message when the gym removed the person', async () => {
    mockApi({
      'GET /api/account/me': () => json({}, 401),
      'GET /api/account/csrf': () => json({ token: 't' }),
      'POST /api/account/login': () => new Response(JSON.stringify({ type: 'urn:static-x:account-unenrolled', title: 'x', status: 403 }),
        { status: 403, headers: { 'Content-Type': 'application/problem+json' } }),
    });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('Correo electrónico'), 'agus@example.com');
    await userEvent.type(screen.getByLabelText('Contraseña'), 'Secreta1!');
    await userEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Tu cuenta fue dada de baja en el gimnasio. Consultá con la administración.');
  });
});
