import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { empty, json, mockApi } from './api-mock';

const anonymous = { 'GET /api/account/me': () => json({}, 401), 'GET /api/account/csrf': () => json({ token: 't' }) };

afterEach(() => { vi.unstubAllGlobals(); });

describe('ForgotPasswordScreen', () => {
  it('requests a recovery link and shows the neutral confirmation', async () => {
    window.history.pushState({}, '', '/forgot-password');
    const { calls } = mockApi({ ...anonymous, 'POST /api/account/forgot-password': () => empty(202) });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: '¿Olvidaste tu contraseña?' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Enviar enlace' }));
    expect(screen.getByText('Ingresá un correo válido. Por ejemplo: usuario@ejemplo.com')).toBeInTheDocument();
    await userEvent.type(screen.getByLabelText('Correo electrónico'), 'lucia@example.com');
    await userEvent.click(screen.getByRole('button', { name: 'Enviar enlace' }));
    expect(await screen.findByRole('heading', { name: 'Revisá tu correo.' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('El enlace vence en 30 minutos.');
    expect(calls.find((call) => call.path === '/api/account/forgot-password')!.body).toEqual({ email: 'lucia@example.com' });
    expect(screen.getByRole('button', { name: '← Volver a iniciar sesión' })).toBeInTheDocument();
  });
});

describe('ResetPasswordScreen', () => {
  it('shows the invalid-link state when the URL carries no token', async () => {
    window.history.pushState({}, '', '/reset-password');
    mockApi(anonymous);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Este enlace ya no sirve.' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('Los enlaces vencen a los 30 minutos.');
    expect(screen.getByRole('button', { name: 'Pedir un enlace nuevo' })).toBeInTheDocument();
  });

  it('validates the confirmation, saves the new password and offers the way back to login', async () => {
    window.history.pushState({}, '', '/reset-password#reset-password=envelope-ok');
    const { calls } = mockApi({ ...anonymous, 'POST /api/account/reset-password': () => empty(204) });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Creá una contraseña nueva.' })).toBeInTheDocument();
    expect(window.location.hash).toBe('');
    await userEvent.type(screen.getByLabelText('Contraseña nueva'), 'Secreta1!');
    await userEvent.type(screen.getByLabelText('Repetí la contraseña nueva'), 'Secreta2!');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }));
    expect(screen.getByText('Las contraseñas no coinciden.')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/account/reset-password')).toBe(false);
    await userEvent.clear(screen.getByLabelText('Repetí la contraseña nueva'));
    await userEvent.type(screen.getByLabelText('Repetí la contraseña nueva'), 'Secreta1!');
    expect(screen.getByText('Las contraseñas coinciden')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }));
    expect(await screen.findByRole('heading', { name: 'Contraseña actualizada.' })).toBeInTheDocument();
    expect(calls.find((call) => call.path === '/api/account/reset-password')!.body).toEqual({ token: 'envelope-ok', newPassword: 'Secreta1!' });
    expect(screen.getByRole('button', { name: 'Ir a iniciar sesión' })).toBeInTheDocument();
  });

  it('keeps the link and shows the requirement message when only the password is rejected', async () => {
    window.history.pushState({}, '', '/reset-password#reset-password=envelope-ok');
    const { calls } = mockApi({ ...anonymous, 'POST /api/account/reset-password': () => new Response(
      JSON.stringify({ type: 'urn:static-x:password-rejected', title: 'x', status: 400 }), { status: 400, headers: { 'Content-Type': 'application/problem+json' } }) });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('Contraseña nueva'), 'Secreta1ñ');
    await userEvent.type(screen.getByLabelText('Repetí la contraseña nueva'), 'Secreta1ñ');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }));
    expect(await screen.findByText('La contraseña no cumple los requisitos.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Creá una contraseña nueva.' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }));
    await waitFor(() => expect(calls.filter((call) => call.path === '/api/account/reset-password')).toHaveLength(2));
    expect(calls.filter((call) => call.path === '/api/account/reset-password').every((call) => (call.body as { token: string }).token === 'envelope-ok')).toBe(true);
  });

  it('turns a rejected token into the expired-link state', async () => {
    window.history.pushState({}, '', '/reset-password#reset-password=envelope-old');
    mockApi({ ...anonymous, 'POST /api/account/reset-password': () => json({ title: 'Invalid token.' }, 400) });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('Contraseña nueva'), 'Secreta1!');
    await userEvent.type(screen.getByLabelText('Repetí la contraseña nueva'), 'Secreta1!');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar contraseña' }));
    expect(await screen.findByRole('heading', { name: 'Este enlace ya no sirve.' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('El enlace venció o ya se usó.');
  });
});
