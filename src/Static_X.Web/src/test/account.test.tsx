import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

// The real code is a protected token several hundred characters long.
const LONG_CODE = 'CfDJ8' + 'x'.repeat(600);

const CURRENT_ID = '0b1c2d3e-4f50-4a61-8b72-93a4b5c6d7e8';
const OTHER_ID = '1c2d3e4f-5061-4b72-8c83-a4b5c6d7e8f9';
const SESSIONS = [
  { id: CURRENT_ID, createdAt: '2026-12-03T13:05:00Z', expiresAt: '2026-12-17T13:05:00Z', isCurrent: true, deviceLabel: 'Chrome · Windows' },
  { id: OTHER_ID, createdAt: '2026-11-28T22:30:00Z', expiresAt: '2026-12-12T22:30:00Z', isCurrent: false },
];

function accountApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  let signedIn = true;
  const api = mockApi({
    'GET /api/account/me': () => (signedIn ? json(ADMIN) : empty(401)),
    'GET /api/account/csrf': () => json({ token: signedIn ? 'csrf-admin' : 'csrf-anon' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/account/profile': () => json({ firstName: '', lastName: '' }),
    'GET /api/account/sessions': () => json(SESSIONS),
    ...extra,
  });
  return { ...api, signOut: () => { signedIn = false; } };
}

beforeEach(() => { window.history.pushState({}, '', '/account'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('AccountScreen', () => {
  it('has no display name field and names the single gym inside the profile card', async () => {
    accountApi({ 'GET /api/account/profile': () => json({ firstName: 'Agustina', lastName: 'Ríos' }) });
    render(<App session={createSession()} />);
    expect(await screen.findByDisplayValue('Agustina')).toBeInTheDocument();
    expect(screen.queryByLabelText('Nombre visible')).not.toBeInTheDocument();
    expect(screen.getByText('Agustina Ríos')).toBeInTheDocument();
    expect(await screen.findByText('Gimnasio: Fénix Training Club · Rol: Administrador')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Tus gimnasios' })).not.toBeInTheDocument();
  });

  it('shows the gym switcher only with two or more memberships', async () => {
    accountApi({ 'GET /api/account/memberships': () => json([
      { gymId: 7, gymName: 'Fénix Training Club', role: 1 }, { gymId: 9, gymName: 'Norte Gym', role: 2 }]) });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Tus gimnasios' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cambiar a Norte Gym' })).toBeInTheDocument();
    expect(screen.queryByText(/^Gimnasio: /)).not.toBeInTheDocument();
  });

  it('saves the person first and last name through the self endpoint', async () => {
    const { calls } = accountApi({ 'PUT /api/account/profile/name': (call) => json(call.body) });
    render(<App session={createSession()} />);
    const first = await screen.findByLabelText('Nombre');
    const save = screen.getByRole('button', { name: 'Guardar cambios' });
    expect(save).toBeDisabled();
    await userEvent.type(first, ' Agustina ');
    await userEvent.click(save);
    expect(await screen.findByText(/Completá nombre y apellido/)).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Apellido'), 'Ríos');
    await userEvent.click(save);
    expect(await screen.findByText('Guardamos Agustina Ríos.')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.path).toBe('/api/account/profile/name');
    expect(put.body).toEqual({ firstName: 'Agustina', lastName: 'Ríos' });
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('lists active sessions with the current one marked and closes another after confirmation', async () => {
    const { calls } = accountApi({ [`DELETE /api/account/sessions/${OTHER_ID}`]: () => empty(204) });
    render(<App session={createSession()} />);
    expect(await screen.findByText('Actual')).toBeInTheDocument();
    expect(screen.getByText('Este dispositivo')).toBeInTheDocument();
    const sessionList = screen.getByRole('region', { name: 'Lista de dispositivos conectados' });
    expect(within(sessionList).getByText('Este dispositivo')).toBeInTheDocument();
    expect(sessionList).not.toContainElement(screen.getByRole('heading', { name: 'Dispositivos conectados' }));
    const securityCard = screen.getByRole('heading', { name: 'Seguridad' }).closest('.sx-card');
    const sessionsCard = screen.getByRole('heading', { name: 'Dispositivos conectados' }).closest('.sx-card');
    expect(sessionsCard).not.toBe(securityCard);
    expect(sessionsCard?.parentElement).not.toBe(securityCard?.parentElement);
    expect(securityCard?.parentElement).toBe(screen.getByRole('heading', { name: 'Tus datos' }).closest('.sx-card')?.parentElement);
    expect(screen.queryByText('Cerrás sesión en este dispositivo. Tus otros dispositivos siguen conectados.')).not.toBeInTheDocument();
    expect(screen.getByText('Inició el 03/12/2026 a las 10:05. Vence el 17/12/2026 a las 10:05.')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/account/sessions?page=1')).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: 'Cerrar la sesión iniciada el 28/11/2026 a las 19:30' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Cerrar esta sesión?' });
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cerrar sesión' }));
    expect(await screen.findByText('Sesión cerrada')).toBeInTheDocument();
    const remove = calls.find((call) => call.method === 'DELETE')!;
    expect(remove.path).toBe(`/api/account/sessions/${OTHER_ID}`);
    expect(remove.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(calls.filter((call) => call.path === '/api/account/sessions?page=1').length).toBeGreaterThan(1);
  });

  it('ends the local session cleanly when the current session is closed', async () => {
    const api = accountApi({ [`DELETE /api/account/sessions/${CURRENT_ID}`]: () => { api.signOut(); return empty(204); } });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Cerrar la sesión actual' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Cerrar la sesión actual?' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cerrar sesión' }));
    expect(await screen.findByText('Cerraste la sesión de este dispositivo.')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Mi cuenta' })).not.toBeInTheDocument();
  });

  it('shows fixed copy for rate limits and invitation conflicts when requesting an email change', async () => {
    let status = 429;
    accountApi({ 'POST /api/account/login-email/request': () => empty(status) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Cambiar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cambiar el correo de inicio de sesión' });
    await userEvent.type(within(dialog).getByLabelText('Correo nuevo'), 'nueva@example.com');
    await userEvent.type(within(dialog).getByLabelText('Contraseña actual'), 'Secreta-123');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar código' }));
    expect(await within(dialog).findByText('Pediste muchos códigos seguidos. Esperá 15 minutos y probá de nuevo.')).toBeInTheDocument();
    status = 409;
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar código' }));
    expect(await within(dialog).findByText(/Si tenés una invitación pendiente a un gimnasio, aceptala o pedí que la cancelen/)).toBeInTheDocument();
  });

  it('confirms the verified email and asks to sign in again with the new address', async () => {
    const api = accountApi({
      'POST /api/account/login-email/request': () => empty(204),
      'POST /api/account/login-email/confirm': (call) => {
        if ((call.body as { code: string }).code !== LONG_CODE) return empty(400);
        api.signOut();
        return empty(204);
      },
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Cambiar' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cambiar el correo de inicio de sesión' });
    await userEvent.type(within(dialog).getByLabelText('Correo nuevo'), 'Nueva@Example.com');
    await userEvent.type(within(dialog).getByLabelText('Contraseña actual'), 'Secreta-123');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Enviar código' }));
    const request = api.calls.find((call) => call.path === '/api/account/login-email/request')!;
    expect(request.body).toEqual({ newEmail: 'Nueva@Example.com', currentPassword: 'Secreta-123' });
    expect(request.headers.get(CSRF_HEADER)).toBe('csrf-admin');

    await userEvent.type(await within(dialog).findByLabelText('Código'), '000000');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Confirmar correo' }));
    expect(await within(dialog).findByText('El código no es válido o ya venció. Revisalo o pedí uno nuevo.')).toBeInTheDocument();
    await userEvent.clear(within(dialog).getByLabelText('Código'));
    await userEvent.click(within(dialog).getByLabelText('Código'));
    await userEvent.paste(LONG_CODE);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Confirmar correo' }));
    expect(await screen.findByText('Confirmaste tu nuevo correo. Ingresá con nueva@example.com.')).toBeInTheDocument();
  });

  it('labels each device and closes every other session after confirmation', async () => {
    const { calls } = accountApi({ 'POST /api/account/sessions/revoke-others': () => empty(204) });
    render(<App session={createSession()} />);
    const list = await screen.findByRole('region', { name: 'Lista de dispositivos conectados' });
    expect(await within(list).findByText(/Chrome · Windows/)).toBeInTheDocument();
    expect(within(list).getByText('Navegador desconocido')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cerrar las demás sesiones' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Cerrar las demás sesiones?' });
    expect(calls.some((call) => call.method === 'POST' && call.path.endsWith('revoke-others'))).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cerrar las demás' }));
    expect(await screen.findByText('Sesiones cerradas')).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/account/sessions/revoke-others')!;
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
  });

  it('disables closing other sessions when this is the only device', async () => {
    accountApi({ 'GET /api/account/sessions': () => json([SESSIONS[0]]) });
    render(<App session={createSession()} />);
    expect(await screen.findByText('Este dispositivo')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cerrar las demás sesiones' })).toBeDisabled();
  });
});
