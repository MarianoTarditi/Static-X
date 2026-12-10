import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { addDays, businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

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

function settingsApi(options: { setupStep?: string; extra?: Record<string, (call: RecordedCall) => Response> } = {}) {
  type Plan = { id: number; name: string; description: string | null; archivedAt: string | null };
  let plans: Plan[] = [
    { id: 1, name: 'Pase libre', description: 'Sala libre, 3 clases por semana', archivedAt: null },
    { id: 2, name: 'Solo clases', description: null, archivedAt: null },
  ];
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({ businessDate: today, activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
    'GET /api/payments/prices': () => json([{ id: 4, amountCents: 4_200_000, effectiveFrom: addDays(today, -30) }]),
    'GET /api/gym/settings/profile': () => json(PROFILE),
    'PUT /api/gym/settings/profile': (call) => json({ ...(call.body as object), effectiveDisplayName: (call.body as { displayName: string | null }).displayName ?? 'Fénix Training Club' }),
    'GET /api/gym/settings/setup': () => json({ step: options.setupStep ?? 'Completed', updatedAt: '2026-12-09T15:00:00Z' }),
    'PUT /api/gym/settings/setup': (call) => json({ step: (call.body as { step: string }).step, updatedAt: '2026-12-10T15:00:00Z' }),
    'GET /api/gym/settings/student-payments': () => json({ enrollmentFeeCents: 0, cashDiscountBasisPoints: 0 }),
    'PUT /api/gym/settings/student-payments': (call) => json(call.body),
    'GET /api/gym/settings/plans': (call) => json(call.path.includes('includeArchived=true') ? [...plans, { id: 3, name: 'Trimestral', description: null, archivedAt: '2026-11-01T10:00:00Z' }] : plans),
    'GET /api/gym/settings/plans/1/prices': () => json([
      { id: 10, amountCents: 4_500_000, effectiveFrom: addDays(today, -40), currency: 'ARS' },
      { id: 11, amountCents: 4_600_000, effectiveFrom: addDays(today, 20), currency: 'ARS' },
    ]),
    'GET /api/gym/settings/plans/2/prices': () => json([]),
    'GET /api/gym/settings/plans/9/prices': () => json([]),
    'POST /api/gym/settings/plans': (call) => {
      const created = { id: 9, name: (call.body as { name: string }).name, description: (call.body as { description: string | null }).description, archivedAt: null };
      plans = [...plans, created];
      return json(created, 201);
    },
    'POST /api/gym/settings/plans/9/prices': () => empty(204),
    'DELETE /api/gym/settings/plans/2': () => { plans = plans.map((plan) => (plan.id === 2 ? { ...plan, archivedAt: '2026-12-10T12:00:00Z' } : plan)).filter((plan) => !plan.archivedAt); return empty(204); },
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
    expect(await screen.findByRole('img', { name: 'Logo de Fénix Training Club' })).toHaveAttribute('src', '/api/gym/settings/profile/logo');

    const name = await screen.findByLabelText('Nombre del gimnasio');
    expect(name).toHaveAttribute('placeholder', 'Fénix Training Club');
    await userEvent.type(name, '  Fénix Club ');
    await userEvent.clear(screen.getByLabelText('Dirección'));
    await userEvent.type(screen.getByLabelText('Teléfono o WhatsApp'), '12');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }));
    expect(await screen.findByText('Ingresá entre 7 y 15 dígitos. Por ejemplo: +54 9 341 555-0187')).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);

    await userEvent.clear(screen.getByLabelText('Teléfono o WhatsApp'));
    await userEvent.type(screen.getByLabelText('Teléfono o WhatsApp'), '+54 9 341 555-0187');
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

  it('lists plans with current and scheduled prices, creates a plan with its first price and archives after confirmation', async () => {
    const { calls } = settingsApi();
    window.history.pushState({}, '', '/configuracion?seccion=planes');
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table');
    expect(await within(table).findByText('$ 45.000')).toBeInTheDocument();
    expect(within(table).getByText('$ 46.000')).toBeInTheDocument();
    expect(within(table).getByText('Sin precio')).toBeInTheDocument();
    expect(screen.getByText('Precio nuevo programado para Pase libre')).toBeInTheDocument();
    expect(screen.getByText('Los alumnos sin plan pagan la tarifa general.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Nuevo plan' }));
    const dialog = await screen.findByRole('dialog', { name: 'Nuevo plan' });
    await userEvent.type(within(dialog).getByLabelText('Nombre del plan'), 'Mixto');
    await userEvent.type(within(dialog).getByLabelText('Precio por cuota (opcional)'), '38.500');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Crear plan' }));
    expect(await screen.findByText('Plan creado')).toBeInTheDocument();
    const create = calls.find((call) => call.method === 'POST' && call.path === '/api/gym/settings/plans')!;
    expect(create.body).toEqual({ name: 'Mixto', description: null });
    const price = calls.find((call) => call.method === 'POST' && call.path === '/api/gym/settings/plans/9/prices')!;
    expect(price.body).toEqual({ amountCents: 3_850_000, effectiveFrom: today });
    expect(price.headers.get(CSRF_HEADER)).toBe('csrf-admin');

    await userEvent.click(screen.getByRole('button', { name: 'Opciones de Solo clases' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Archivar' }));
    const confirm = await screen.findByRole('dialog', { name: '¿Archivar Solo clases?' });
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    await userEvent.click(within(confirm).getByRole('button', { name: 'Archivar plan' }));
    expect(await screen.findByText('Plan archivado')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'DELETE')!.path).toBe('/api/gym/settings/plans/2');

    await userEvent.click(screen.getByRole('switch', { name: 'Ver archivados' }));
    expect(await screen.findByText('Trimestral')).toBeInTheDocument();
    expect(screen.getByText('Archivado')).toBeInTheDocument();
  });

  it('rejects a past effective date and maps a duplicate date to Spanish copy', async () => {
    settingsApi({ extra: { 'POST /api/gym/settings/plans/1/prices': () => json({ title: 'Conflict' }, 409) } });
    window.history.pushState({}, '', '/configuracion?seccion=planes');
    render(<App session={createSession()} />);
    await screen.findByText('$ 45.000');
    await userEvent.click(screen.getByRole('button', { name: 'Opciones de Pase libre' }));
    await userEvent.click(screen.getByRole('menuitem', { name: 'Precios' }));
    const dialog = await screen.findByRole('dialog', { name: 'Precios de Pase libre' });
    expect(within(dialog).getByText('Vigente')).toBeInTheDocument();
    expect(within(dialog).getByText('Programado')).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Precio por cuota, en pesos'), '50000');
    const date = within(dialog).getByLabelText('Rige desde');
    await userEvent.clear(date);
    await userEvent.type(date, addDays(today, -1));
    await userEvent.click(within(dialog).getByRole('button', { name: 'Programar precio' }));
    expect(within(dialog).getByText(/Elegí hoy o una fecha posterior/)).toBeInTheDocument();
    await userEvent.clear(date);
    await userEvent.type(date, addDays(today, 20));
    await userEvent.click(within(dialog).getByRole('button', { name: 'Programar precio' }));
    expect(await within(dialog).findByText('Ya hay un precio para esa fecha. Elegí otra fecha.')).toBeInTheDocument();
  });

  it('saves the enrollment fee and the cash discount in cents and basis points', async () => {
    const { calls } = settingsApi();
    window.history.pushState({}, '', '/configuracion?seccion=cobros');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('switch', { name: /Inscripción/ }));
    await userEvent.type(screen.getByLabelText('Monto de la inscripción'), '10.000');
    await userEvent.click(screen.getByRole('switch', { name: /Pago en efectivo/ }));
    await userEvent.type(screen.getByLabelText('Porcentaje de descuento'), '7,5');
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cobros' }));
    expect(await screen.findByText('Cobros guardados')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT' && call.path === '/api/gym/settings/student-payments')!;
    expect(put.body).toEqual({ enrollmentFeeCents: 1_000_000, cashDiscountBasisPoints: 750 });
    expect(screen.getByRole('link', { name: 'Recepción' })).toHaveAttribute('href', '/recepcion');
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

