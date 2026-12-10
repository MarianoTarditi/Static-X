import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi } from './api-mock';

/** Minimal XMLHttpRequest double for the multipart Excel uploads. */
class FakeXhr {
  static sent: FakeXhr[] = [];
  static respond: (xhr: FakeXhr) => void = () => {};
  method = ''; url = ''; headers: Record<string, string> = {}; body: FormData | null = null;
  status = 0; responseText = '';
  upload: { onprogress: ((event: { lengthComputable: boolean; loaded: number; total: number }) => void) | null } = { onprogress: null };
  onload: (() => void) | null = null; onerror: (() => void) | null = null; onabort: (() => void) | null = null;
  open(method: string, url: string) { this.method = method; this.url = url; }
  setRequestHeader(name: string, value: string) { this.headers[name] = value; }
  send(body: FormData) { this.body = body; FakeXhr.sent.push(this); FakeXhr.respond(this); }
  abort() { this.onabort?.(); }
}
const reply = (xhr: FakeXhr, status: number, body?: unknown) => {
  xhr.status = status;
  xhr.responseText = body === undefined ? '' : JSON.stringify(body);
  xhr.onload?.();
};

const today = businessToday();
const PREVIEW_ROWS = [
  { row: 2, firstName: 'Lucas', lastName: 'Romano', email: 'lucas@example.com', status: 'Ready', studentId: null },
  { row: 3, firstName: 'Brenda', lastName: 'Sosa', email: 'brenda', status: 'InvalidEmail', studentId: null },
  { row: 4, firstName: 'Carla', lastName: 'Benítez', email: 'carla@example.com', status: 'AlreadyExists', studentId: null },
];

function setupApi(step: string) {
  let current = step;
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/prices': () => json([]),
    'GET /api/gym/settings/profile': () => json({ displayName: null, effectiveDisplayName: 'Fénix Training Club', address: null, phone: null, contactEmail: null }),
    'PUT /api/gym/settings/profile': () => json({ displayName: null, effectiveDisplayName: 'Fénix Training Club', address: 'Calle 1', phone: null, contactEmail: null }),
    'GET /api/gym/settings/setup': () => json({ step: current, updatedAt: '2026-12-09T15:00:00Z' }),
    'PUT /api/gym/settings/setup': (call) => { current = (call.body as { step: string }).step; return json({ step: current, updatedAt: '2026-12-10T15:00:00Z' }); },
    'GET /api/gym/settings/student-payments': () => json({ enrollmentFeeCents: 1_000_000, cashDiscountBasisPoints: 1000 }),
    'PUT /api/gym/settings/student-payments': (call) => json(call.body),
    'GET /api/gym/settings/plans': () => json([{ id: 1, name: 'Pase libre', description: null, archivedAt: null }]),
    'GET /api/gym/settings/plans/1/prices': () => json([{ id: 10, amountCents: 4_500_000, effectiveFrom: today, currency: 'ARS' }]),
    'GET /api/payments/summary': () => json({ businessDate: today, activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null }),
  });
}

const workbook = () => new File([new Uint8Array([80, 75, 3, 4, 1, 2])], 'alumnos.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });

beforeEach(() => {
  FakeXhr.sent = [];
  FakeXhr.respond = () => {};
  vi.stubGlobal('XMLHttpRequest', FakeXhr);
});
afterEach(() => { vi.unstubAllGlobals(); });

describe('SetupScreen', () => {
  it('resumes at the saved step and only saves the cursor when it advances', async () => {
    const { calls } = setupApi('Plans');
    window.history.pushState({}, '', '/setup');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Planes y precios', level: 1 })).toBeInTheDocument();
    expect(screen.getByText('Paso 2 de 5')).toBeInTheDocument();
    expect(document.title).toBe('Configuración inicial, Static-X');
    expect(await screen.findAllByText('1 plan activo')).toHaveLength(2);
    // Future steps cannot be opened from the rail; reached ones can.
    expect(screen.getByRole('button', { name: /Tu gimnasio/ })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Cobros Inscripción/ })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Siguiente: cobros' }));
    expect(await screen.findByRole('heading', { name: 'Cobros', level: 1 })).toBeInTheDocument();
    const saves = () => calls.filter((call) => call.method === 'PUT' && call.path === '/api/gym/settings/setup');
    expect(saves()).toHaveLength(1);
    expect(saves()[0]!.body).toEqual({ step: 'Payments' });
    expect(saves()[0]!.headers.get(CSRF_HEADER)).toBe('csrf-admin');

    await userEvent.click(screen.getByRole('button', { name: 'Atrás' }));
    expect(await screen.findByRole('heading', { name: 'Planes y precios', level: 1 })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Siguiente: cobros' }));
    expect(await screen.findByRole('heading', { name: 'Cobros', level: 1 })).toBeInTheDocument();
    expect(saves()).toHaveLength(1);

    // The payments form is submitted from the footer before the cursor moves on.
    await userEvent.click(screen.getByRole('button', { name: 'Siguiente: alumnos' }));
    expect(await screen.findByRole('heading', { name: 'Tus alumnos', level: 1 })).toBeInTheDocument();
    const paymentsPut = calls.findIndex((call) => call.method === 'PUT' && call.path === '/api/gym/settings/student-payments');
    const reviewPut = calls.findIndex((call) => call.method === 'PUT' && (call.body as { step?: string } | undefined)?.step === 'Review');
    expect(paymentsPut).toBeGreaterThan(-1);
    expect(reviewPut).toBeGreaterThan(paymentsPut);
    expect(calls[paymentsPut]!.body).toEqual({ enrollmentFeeCents: 1_000_000, cashDiscountBasisPoints: 1000 });
  });

  it('previews the Excel rows, confirms with the same file and token, then completes setup', async () => {
    const { calls } = setupApi('Review');
    window.history.pushState({}, '', '/setup');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Tus alumnos', level: 1 })).toBeInTheDocument();
    FakeXhr.respond = (xhr) => {
      if (xhr.url.endsWith('/preview')) reply(xhr, 200, { rows: PREVIEW_ROWS, previewToken: 'token-1' });
      else reply(xhr, 200, { rows: [{ ...PREVIEW_ROWS[0], status: 'Created', studentId: 41 }, PREVIEW_ROWS[1], PREVIEW_ROWS[2]], previewToken: null });
    };
    const file = workbook();
    await userEvent.upload(screen.getByLabelText('Elegir el archivo de Excel'), file);

    expect(await screen.findByText('Correo no válido')).toBeInTheDocument();
    expect(screen.getByText('Ya tiene ficha')).toBeInTheDocument();
    expect(screen.getByText('Listo para importar')).toBeInTheDocument();
    const preview = FakeXhr.sent[0]!;
    expect(preview.method).toBe('POST');
    expect(preview.url).toBe('/api/students/import/preview');
    expect(preview.headers[CSRF_HEADER]).toBe('csrf-admin');
    expect((preview.body!.get('file') as File).name).toBe(file.name);
    expect(preview.body!.has('previewToken')).toBe(false);

    await userEvent.click(screen.getByRole('button', { name: 'Importar 1 alumno' }));
    expect(await screen.findByText('Importamos 1 alumno')).toBeInTheDocument();
    const confirm = FakeXhr.sent[1]!;
    expect(confirm.url).toBe('/api/students/import/confirm');
    expect((confirm.body!.get('file') as File).name).toBe(file.name);
    expect(confirm.body!.get('previewToken')).toBe('token-1');
    expect(screen.getByText('Importado')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Importar 1 alumno' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Terminar configuración' }));
    expect(await screen.findByRole('heading', { name: 'Fénix Training Club ya puede cobrar' })).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT' && call.path === '/api/gym/settings/setup')!.body).toEqual({ step: 'Completed' });
    expect(screen.getByText('alumno importado')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Invitá a tu equipo/ })).toHaveAttribute('href', '/trainers');
  });

  it('re-reviews the file when the confirmation no longer matches the preview', async () => {
    setupApi('Completed');
    window.history.pushState({}, '', '/setup?paso=alumnos');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Tus alumnos', level: 1 })).toBeInTheDocument();
    let previews = 0;
    FakeXhr.respond = (xhr) => {
      if (xhr.url.endsWith('/preview')) { previews += 1; reply(xhr, 200, { rows: PREVIEW_ROWS, previewToken: `token-${previews}` }); }
      else reply(xhr, 409, { title: 'El archivo no coincide' });
    };
    await userEvent.upload(screen.getByLabelText('Elegir el archivo de Excel'), workbook());
    await userEvent.click(await screen.findByRole('button', { name: 'Importar 1 alumno' }));
    expect(await screen.findByText('El archivo no coincide con la vista previa. Lo revisamos de nuevo: confirmá otra vez.')).toBeInTheDocument();
    await waitFor(() => expect(previews).toBe(2));
    expect(await screen.findByRole('button', { name: 'Importar 1 alumno' })).toBeEnabled();
    await userEvent.click(screen.getByRole('button', { name: 'Importar 1 alumno' }));
    await waitFor(() => expect(FakeXhr.sent.filter((xhr) => xhr.url.endsWith('/confirm'))).toHaveLength(2));
    expect(FakeXhr.sent[3]!.body!.get('previewToken')).toBe('token-2');
    // Completed setups keep the import available without saving the cursor again.
    expect(screen.getByRole('button', { name: 'Volver al resumen' })).toBeInTheDocument();
  });

  it('rejects a non-Excel file before uploading', async () => {
    setupApi('Review');
    window.history.pushState({}, '', '/setup');
    render(<App session={createSession()} />);
    const input = await screen.findByLabelText('Elegir el archivo de Excel');
    await userEvent.upload(input, new File(['a,b'], 'alumnos.csv', { type: 'text/csv' }), { applyAccept: false });
    expect(within(await screen.findByRole('alert')).getByText('Elegí un archivo de Excel .xlsx.')).toBeInTheDocument();
    expect(FakeXhr.sent).toHaveLength(0);
  });
});
