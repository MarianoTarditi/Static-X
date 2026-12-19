import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { addDays, businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

/** Minimal XMLHttpRequest double for privateUpload (logo bytes and Excel multipart). */
class FakeXhr {
  static sent: FakeXhr[] = [];
  static respond: (xhr: FakeXhr) => void = () => {};
  method = ''; url = ''; headers: Record<string, string> = {}; body: FormData | Blob | null = null;
  status = 0; responseText = '';
  upload: { onprogress: ((event: { lengthComputable: boolean; loaded: number; total: number }) => void) | null } = { onprogress: null };
  onload: (() => void) | null = null; onerror: (() => void) | null = null; onabort: (() => void) | null = null;
  open(method: string, url: string) { this.method = method; this.url = url; }
  setRequestHeader(name: string, value: string) { this.headers[name] = value; }
  send(body: FormData | Blob) { this.body = body; FakeXhr.sent.push(this); FakeXhr.respond(this); }
  abort() { this.onabort?.(); }
}
const reply = (xhr: FakeXhr, status: number, body?: unknown) => {
  xhr.status = status;
  xhr.responseText = body === undefined ? '' : JSON.stringify(body);
  xhr.onload?.();
};

const today = businessToday();
const LIMITS_LOGO = 1_048_576;
const PROFILE = { displayName: null, effectiveDisplayName: 'Fénix Training Club', address: 'Av. del Parque 123', phone: null, contactEmail: null };

function settingsApi(options: { extra?: Record<string, (call: RecordedCall) => Response> } = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({ businessDate: today, activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    'GET /api/payments/prices': () => json([{ id: 4, amountCents: 4_200_000, effectiveFrom: addDays(today, -30) }]),
    'GET /api/gym/settings/profile': () => json(PROFILE),
    'PUT /api/gym/settings/profile': (call) => json({ ...(call.body as object), effectiveDisplayName: (call.body as { displayName: string | null }).displayName ?? 'Fénix Training Club' }),
    ...options.extra,
  });
}

beforeEach(() => {
  FakeXhr.sent = [];
  FakeXhr.respond = () => {};
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
});
afterEach(() => { vi.unstubAllGlobals(); });

describe('SettingsScreen', () => {
  it('saves the gym profile with CSRF, clearing blank fields, and shows the logo only through the authorized endpoint', async () => {
    const { calls } = settingsApi();
    window.history.pushState({}, '', '/configuracion');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Configuración', level: 1 })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Configuración' })).toHaveAttribute('aria-current', 'page');
    expect(document.title).toBe('Configuración, Static-X');
    const logo = await screen.findByRole('img', { name: 'Logo de Fénix Training Club' });
    expect(logo).toHaveAttribute('src', '/api/gym/settings/profile/logo');
    fireEvent.error(logo);
    expect(screen.getByText('Sin logo. PNG, JPEG o WebP')).toBeInTheDocument();

    const name = await screen.findByLabelText('Nombre del gimnasio');
    expect(name).toHaveAttribute('placeholder', 'Fénix Training Club');
    expect(screen.getByText('Es el nombre que ven tus alumnos y tu equipo.')).toBeInTheDocument();
    await userEvent.type(name, '  Fénix Club ');
    await userEvent.clear(screen.getByLabelText('Dirección'));
    await userEvent.type(screen.getByLabelText('Teléfono'), '12');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }));
    expect(await screen.findByText('Ingresá entre 7 y 15 dígitos. Por ejemplo: +54 9 341 555-0187')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);

    await userEvent.clear(screen.getByLabelText('Teléfono'));
    await userEvent.type(screen.getByLabelText('Teléfono'), '+54 9 341 555-0187');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }));
    expect(await screen.findByText('Datos del gimnasio guardados')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT' && call.path === '/api/gym/settings/profile')!;
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(put.body).toEqual({ displayName: 'Fénix Club', address: null, phone: '+54 9 341 555-0187', contactEmail: null });
  });

  it('uploads the logo as raw image bytes with CSRF and maps a rejected image to safe copy', async () => {
    settingsApi();
    window.history.pushState({}, '', '/configuracion');
    render(<App session={createSession()} />);
    const input = await screen.findByLabelText('Elegir la imagen del logo');
    FakeXhr.respond = (xhr) => reply(xhr, 400, { title: 'Invalid PNG chunk' });
    await userEvent.upload(input, new File([new Uint8Array(64)], 'logo.png', { type: 'image/png' }));
    expect(await screen.findByText('El logo tiene que ser una imagen PNG, JPEG o WebP válida de hasta 1024 × 1024 píxeles.')).toBeInTheDocument();
    expect(screen.queryByText(/Invalid PNG/)).not.toBeInTheDocument();
    const xhr = FakeXhr.sent[0]!;
    expect(xhr.method).toBe('PUT');
    expect(xhr.url).toBe('/api/gym/settings/profile/logo');
    expect(xhr.headers[CSRF_HEADER]).toBe('csrf-admin');
    expect(xhr.headers['Content-Type']).toBe('application/octet-stream');
    expect(xhr.body).toBeInstanceOf(Blob);
    expect(xhr.body).not.toBeInstanceOf(FormData);

    FakeXhr.respond = (next) => reply(next, 204);
    await userEvent.upload(input, new File([new Uint8Array(64)], 'logo.webp', { type: 'image/webp' }));
    expect(await screen.findByText('Logo guardado')).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Logo de Fénix Training Club' })).toHaveAttribute('src', '/api/gym/settings/profile/logo?v=1');

    await userEvent.upload(input, new File([new Uint8Array(LIMITS_LOGO + 1)], 'grande.png', { type: 'image/png' }));
    expect(await screen.findByText('El logo pesa más de 1 MB. Elegí una imagen más liviana.')).toBeInTheDocument();
    expect(FakeXhr.sent).toHaveLength(2);
  });

  it('shows only the gym/logo and tariff sections, with the general tariff under Tarifas', async () => {
    settingsApi();
    window.history.pushState({}, '', '/configuracion?seccion=tarifas');
    render(<App session={createSession()} />);
    const nav = await screen.findByRole('navigation', { name: 'Secciones de configuración' });
    const links = within(nav).getAllByRole('link');
    expect(links.map((link) => link.textContent)).toEqual(['Gimnasio y logo', 'Tarifas']);
    expect(within(nav).getByRole('link', { name: 'Tarifas' })).toHaveAttribute('aria-current', 'page');
    expect(within(nav).queryByRole('link', { name: /Planes|Cobros/ })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Nombre del gimnasio')).not.toBeInTheDocument();
  });

  it('falls back to the gym/logo section for removed or unknown sections', async () => {
    const { calls } = settingsApi();
    window.history.pushState({}, '', '/configuracion?seccion=planes');
    render(<App session={createSession()} />);
    expect(await screen.findByLabelText('Nombre del gimnasio')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Gimnasio y logo' })).toHaveAttribute('aria-current', 'page');
    expect(calls.some((call) => call.path.startsWith('/api/gym/settings/plans'))).toBe(false);
  });

  it('is only available to a selected GymAdmin', async () => {
    mockApi({
      'GET /api/account/me': () => json({ ...ADMIN, role: 2 }),
      'GET /api/account/csrf': () => json({ token: 'csrf-trainer' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }]),
      'GET /api/payments/summary': () => json({ businessDate: today, activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    });
    window.history.pushState({}, '', '/configuracion');
    render(<App session={createSession()} />);
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Configuración', level: 1 })).not.toBeInTheDocument());
    expect(screen.queryByRole('link', { name: 'Configuración' })).not.toBeInTheDocument();
  });
});
