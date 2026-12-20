import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseReceipt } from '@/features/reception/api';
import { DEVICE_LINK_KEY, parseDeviceLink, readDeviceLink } from '@/features/reception/deviceLink';
import { qrPath } from '@/features/reception/components/QrCode';
import { coverageHeadline, resultBadge } from '@/features/reception/labels';
import { FeeStatus } from '@/components/ui/Badge';
import { CSRF_HEADER } from '@/lib/http';
import { clearReceptionWindowStates, receptionWindowKey } from '@/features/reception/floating/windowStorage';
import { ADMIN, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const TRAINER_WINDOW_KEY = receptionWindowKey(TRAINER.id, TRAINER.gymId);
const STUDENT = { ...ADMIN, id: 'person-3', email: 'martu@example.com', role: 3 };
const DEVICE_ID = '5b1f0c8e-2a3d-4e6f-9a1b-3c5d7e9f1a2b';

const receipt = (reason: string, admitted: boolean, id = 42) => ({
  id, gymId: 7, studentId: 51, actorId: 'person-1', occurredAt: '2026-12-03T14:48:00+00:00', businessDate: '2026-12-03', admitted, reason,
});
const HISTORY = {
  businessDate: '2026-12-03', page: 1, pageSize: 20, totalCount: 3,
  items: [
    { id: 3, studentId: 51, studentName: 'Martina Giménez', occurredAt: '2026-12-03T14:48:00+00:00', actorId: 'x', admitted: true, reason: 'PaidCoverage', linkedPaymentId: null },
    { id: 2, studentId: 52, studentName: 'Julieta Paz', occurredAt: '2026-12-03T14:41:00+00:00', actorId: 'x', admitted: false, reason: 'CoverageExpired', linkedPaymentId: null },
    { id: 1, studentId: 53, studentName: 'Tomás Aguirre', occurredAt: '2026-12-03T14:30:00+00:00', actorId: 'x', admitted: true, reason: 'CoverageExpiringSoon', linkedPaymentId: null },
  ],
};
const SUMMARY = {
  businessDate: '2026-12-03', totalAttempts: 3, admittedAttempts: 2, coverageExpiredDenials: 1, inactiveStudentDenials: 0,
  noPaymentDenials: 0, coverageNotStartedDenials: 0, doorCollectedCents: 4_200_000, currentOccupancy: 2,
};
const REPORT = {
  from: '2026-12-03', to: '2026-12-03', totalAdmittedVisits: 2, previousFrom: '2026-12-02', previousTo: '2026-12-02',
  previousTotalAdmittedVisits: 1, admittedVisitsChange: 1, days: [{ businessDate: '2026-12-03', admittedVisits: 2 }],
  hours: Array.from({ length: 24 }, (_, hour) => ({ hour, admittedVisits: hour === 11 ? 2 : 0 })), weekdayHours: [],
};
const OCCUPANTS = [{ visitId: 900, studentId: 51, studentName: 'Martina Giménez', enteredAt: '2026-12-03T14:48:00+00:00' }];
const COVERAGE_ROW = {
  studentId: 51, fullName: 'Martina Giménez', active: true, pricePer30DaysCents: 4_200_000, lastPayment: null,
  businessDate: '2026-12-03', paidThrough: null, coverageEndExclusive: null, status: 0,
};

function staffApi(account: typeof ADMIN, extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/csrf': () => json({ token: 'csrf-staff' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: account.role }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/reception/attempts': () => json(HISTORY),
    'GET /api/reception/summary': () => json(SUMMARY),
    'GET /api/reception/report': () => json(REPORT),
    'GET /api/reception/occupants': () => json(OCCUPANTS),
    'GET /api/reception/settings/grace-period': () => json({ graceDays: 0, warningDays: 0 }),
    'GET /api/reception/devices': () => json([{ id: DEVICE_ID, name: 'Recepción principal', lastContactAt: '2026-12-03T14:50:00+00:00', revokedAt: null, isOnline: true }]),
    'GET /api/reception/offline-records': () => json([]),
    'GET /api/payments': () => json({ items: [COVERAGE_ROW], page: 1, pageSize: 6, totalCount: 1 }),
    'GET /api/students/51': () => json({ id: 51, nombre: 'Martina', apellido: 'Giménez', email: 'm@example.com', activo: true }),
    'GET /api/payments/students/51': () => json([]),
    ...extra,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('reception contracts', () => {
  it('rejects receipts whose admission contradicts the reason and maps history badges', () => {
    expect(parseReceipt(receipt('PaidCoverage', true)).reason).toBe('PaidCoverage');
    expect(() => parseReceipt(receipt('CoverageExpired', true))).toThrow();
    expect(() => parseReceipt(receipt('Unknown', false))).toThrow();
    expect(resultBadge({ reason: 'CoverageExpired', linkedPaymentId: null })).toEqual({ tone: 'danger', label: 'No entró' });
    expect(resultBadge({ reason: 'CoverageExpired', linkedPaymentId: 9 }).label).toBe('Pagó en la puerta');
  });

  it('uses the approved cuota words with covered days', () => {
    expect(coverageHeadline(FeeStatus.Current, '2026-12-27', '2026-12-03').title).toBe('Al día, 24 días');
    expect(coverageHeadline(FeeStatus.ExpiringSoon, '2026-12-05', '2026-12-03').title).toBe('Por vencer, 2 días');
    expect(coverageHeadline(FeeStatus.Expired, '2026-11-29', '2026-12-03').title).toBe('Vencida, hace 5 días');
    expect(coverageHeadline(FeeStatus.NoPayments, null, '2026-12-03').title).toBe('Sin pagos');
  });



  it('encodes QR modules with a quiet zone', () => {
    const { size, path } = qrPath('pase-opaco');
    expect(size).toBe(21 + 8);
    expect(path.startsWith('M4 4h1v1h-1z')).toBe(true);
  });
});

describe('ReceptionScreen', () => {
  it('shows the admin panel with metrics, today history, rules and the tablet state', async () => {
    window.history.pushState({}, '', '/recepcion');
    staffApi(ADMIN);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Check-in y control de acceso' })).toBeInTheDocument();
    expect(await screen.findByText('Julieta Paz')).toBeInTheDocument();
    expect(screen.getByText('No entró')).toBeInTheDocument();
    expect(screen.getByText('Entró con aviso')).toBeInTheDocument();
    expect(screen.getByText('$ 42.000')).toBeInTheDocument();
    expect(await screen.findByText(/Conectada, último contacto/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Check-in' })).toHaveAttribute('aria-current', 'page');
    expect(document.title).toBe('Check-in, Static-X');
    for (const removed of [/vs\. ayer/, /Pagos registrados a quien no pudo entrar/, /lo último primero/i, /inflar la ocupación/, /Nadie quedó afuera/]) {
      expect(screen.queryByText(removed)).not.toBeInTheDocument();
    }
  });

  it('records a manual attempt without a body and shows the server decision', async () => {
    window.history.pushState({}, '', '/recepcion');
    const { calls } = staffApi(ADMIN, {
      'POST /api/reception/students/51/attempts': () => json(receipt('NoPayment', false)),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Ingreso manual' }));
    const dialog = await screen.findByRole('dialog', { name: 'Ingreso manual' });
    await userEvent.type(within(dialog).getByRole('searchbox', { name: 'Buscar alumno' }), 'Martina');
    await userEvent.click(await within(dialog).findByRole('button', { name: 'Registrar el ingreso de Martina Giménez' }));
    expect(await within(dialog).findByText('No pasa')).toBeInTheDocument();
    expect(within(dialog).getByText('Sin pagos')).toBeInTheDocument();
    expect(within(dialog).getByRole('button', { name: 'Cobrar cuota' })).toBeInTheDocument();
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/reception/students/51/attempts')!;
    expect(post.body).toBeUndefined();
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-staff');
  });

  it('saves only the warning days and keeps grace days at zero', async () => {
    window.history.pushState({}, '', '/recepcion');
    const { calls } = staffApi(ADMIN, { 'PUT /api/reception/settings/grace-period': () => json({ graceDays: 0, warningDays: 2 }) });
    render(<App session={createSession()} />);
    const rules = await screen.findByRole('region', { name: 'Reglas de ingreso' });
    await userEvent.click(await within(rules).findByRole('button', { name: '2 días' }));
    await userEvent.click(within(rules).getByRole('button', { name: 'Guardar reglas' }));
    expect(await screen.findByText('Reglas guardadas')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT')!.body).toEqual({ graceDays: 0, warningDays: 2 });
  });

  it('gives trainers entry and exit without the admin-only reads', async () => {
    window.history.pushState({}, '', '/recepcion');
    const { calls } = staffApi(TRAINER, { 'PUT /api/reception/visits/900/exit': () => empty(204) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar la salida de Martina Giménez' }));
    expect(await screen.findByText('Salida registrada')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.path).toBe('/api/reception/visits/900/exit');
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-staff');
    expect(calls.some((call) => /\/api\/reception\/(attempts|summary|report|devices|settings)/.test(call.path))).toBe(false);
  });
});

describe('ReceptionDevicesScreen', () => {
  it('registers a tablet showing its credential once and revokes after confirmation', async () => {
    window.history.pushState({}, '', '/recepcion/tablets');
    const { calls } = staffApi(ADMIN, {
      'POST /api/reception/devices': () => json({ id: '7c9e6679-7425-40de-944b-e07fc1f90ae7', token: 'tablet-secret-token' }, 201),
      [`DELETE /api/reception/devices/${DEVICE_ID}`]: () => empty(204),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar tablet' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar tablet' });
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Recepción planta alta');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Registrar tablet' }));
    expect(await screen.findByText('tablet-secret-token')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'POST')!.body).toEqual({ name: 'Recepción planta alta' });
    await userEvent.click(screen.getByRole('button', { name: 'Listo, ya la guardé' }));

    await userEvent.click(screen.getByRole('button', { name: 'Más acciones para Recepción principal' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Revocar tablet' }));
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    const confirm = await screen.findByRole('dialog', { name: '¿Revocar Recepción principal?' });
    await userEvent.click(within(confirm).getByRole('button', { name: 'Revocar tablet' }));
    expect(await screen.findByText('Tablet revocada')).toBeInTheDocument();
  });

  it('reviews a pending offline record', async () => {
    window.history.pushState({}, '', '/recepcion/tablets');
    const pending = {
      id: 5, deviceId: DEVICE_ID, eventId: '0e7a2a4c-9b1d-4c2e-8f3a-6b5c4d3e2f1a', studentId: 51, kind: 'Entry',
      capturedAt: '2026-12-03T13:00:00+00:00', receivedAt: '2026-12-03T13:05:00+00:00', disposition: null, reviewedAt: null,
    };
    const { calls } = staffApi(TRAINER, {
      'GET /api/reception/offline-records': () => json([pending]),
      'PUT /api/reception/offline-records/5/review': () => json({ ...pending, disposition: 'Discarded', reviewedAt: '2026-12-03T15:00:00+00:00' }),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByText('Martina Giménez')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Registrar tablet' })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Descartar el registro 5' }));
    expect(await screen.findByText('Registro descartado')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT')!.body).toEqual({ disposition: 'Discarded' });
  });
});

describe('floating reception window', () => {
  afterEach(() => { window.localStorage.clear(); });

  it('opens from /recepcion/modo, submits a DNI with Enter, clears the field, and shows only the verdict', async () => {
    window.history.pushState({}, '', '/recepcion/modo');
    const { calls } = staffApi(TRAINER, { 'POST /api/reception/dni/attempts': () => json({ admitted: true, reason: 'PaidCoverage', message: 'x', firstName: 'Ana' }) });
    render(<App session={createSession()} />);
    const windowEl = await screen.findByRole('dialog', { name: /Modo recepción/ });
    await waitFor(() => expect(window.location.pathname).toBe('/recepcion'));
    const input = within(windowEl).getByLabelText('DNI');
    await userEvent.type(input, '12345678{Enter}');
    expect(await within(windowEl).findByText('Ingreso registrado')).toBeInTheDocument();
    expect(within(windowEl).getByText('Bienvenido/a, Ana')).toBeInTheDocument();
    expect(input).toHaveValue('');
    expect(input).toHaveFocus();
    expect(calls.find((call) => call.path === '/api/reception/dni/attempts')?.body).toEqual({ dni: '12345678' });
  });

  it.each([
    ['DniNotFound', 'DNI no encontrado'],
    ['InactiveStudent', 'Ficha inactiva'],
    ['NoPayment', 'Sin pagos registrados'],
    ['CoverageExpired', 'Cuota vencida'],
    ['CoverageNotStarted', 'La cuota todavía no empezó'],
  ])('shows the %s rejection reason without any name', async (reason, copy) => {
    window.history.pushState({}, '', '/recepcion/modo');
    staffApi(TRAINER, { 'POST /api/reception/dni/attempts': () => json({ admitted: false, reason, message: 'x', firstName: 'Ana' }) });
    render(<App session={createSession()} />);
    const windowEl = await screen.findByRole('dialog', { name: /Modo recepción/ });
    await userEvent.type(within(windowEl).getByLabelText('DNI'), '12345678{Enter}');
    expect(await within(windowEl).findByText(copy)).toBeInTheDocument();
    expect(within(windowEl).getByText('Consultá en recepción.')).toBeInTheDocument();
    expect(within(windowEl).queryByText(/Ana/)).not.toBeInTheDocument();
    expect(within(windowEl).queryByText('Ingreso registrado')).not.toBeInTheDocument();
  });

  it('admits with an expiry warning and the first name', async () => {
    window.history.pushState({}, '', '/recepcion/modo');
    staffApi(TRAINER, { 'POST /api/reception/dni/attempts': () => json({ admitted: true, reason: 'CoverageExpiringSoon', message: 'x', firstName: 'Bea' }) });
    render(<App session={createSession()} />);
    const windowEl = await screen.findByRole('dialog', { name: /Modo recepción/ });
    await userEvent.type(within(windowEl).getByLabelText('DNI'), '12345678{Enter}');
    expect(await within(windowEl).findByText('Cuota por vencer')).toBeInTheDocument();
    expect(within(windowEl).getByText('Bienvenido/a, Bea')).toBeInTheDocument();
  });

  it('does not confirm admission when the request fails', async () => {
    window.history.pushState({}, '', '/recepcion/modo');
    staffApi(TRAINER, { 'POST /api/reception/dni/attempts': () => empty(503) });
    render(<App session={createSession()} />);
    await userEvent.type(await screen.findByLabelText('DNI'), '12345678{Enter}');
    expect(await screen.findByText('Consultá en recepción')).toBeInTheDocument();
    expect(screen.queryByText('Ingreso registrado')).not.toBeInTheDocument();
  });

  it('opens from the reception screen, minimizes, restores, persists and closes without blocking the page', async () => {
    window.history.pushState({}, '', '/recepcion');
    staffApi(TRAINER);
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Abrir modo recepción' }));
    const windowEl = await screen.findByRole('dialog', { name: /Modo recepción/ });
    expect(windowEl).toHaveAttribute('aria-modal', 'false');
    expect(JSON.parse(window.localStorage.getItem(TRAINER_WINDOW_KEY)!)).toMatchObject({ open: true, minimized: false });

    await userEvent.click(within(windowEl).getByRole('button', { name: 'Minimizar el modo recepción' }));
    expect(within(windowEl).queryByLabelText('DNI')).not.toBeInTheDocument();
    expect(JSON.parse(window.localStorage.getItem(TRAINER_WINDOW_KEY)!)).toMatchObject({ open: true, minimized: true });

    // The page behind stays usable and the window survives navigation.
    await userEvent.click(screen.getByRole('link', { name: 'Alumnos' }));
    await waitFor(() => expect(window.location.pathname).toBe('/students'));
    const kept = screen.getByRole('dialog', { name: /Modo recepción/ });
    await userEvent.click(within(kept).getByRole('button', { name: 'Restaurar el modo recepción' }));
    expect(within(kept).getByLabelText('DNI')).toBeInTheDocument();

    await userEvent.click(within(kept).getByRole('button', { name: 'Cerrar el modo recepción' }));
    expect(screen.queryByRole('dialog', { name: /Modo recepción/ })).not.toBeInTheDocument();
    expect(JSON.parse(window.localStorage.getItem(TRAINER_WINDOW_KEY)!)).toMatchObject({ open: false });
  });

  it('restores the persisted open, minimized state and position after a reload', async () => {
    window.localStorage.setItem(TRAINER_WINDOW_KEY, JSON.stringify({ open: true, minimized: true, position: { x: 40, y: 60 } }));
    window.history.pushState({}, '', '/recepcion');
    staffApi(TRAINER);
    render(<App session={createSession()} />);
    const windowEl = await screen.findByRole('dialog', { name: /Modo recepción/ });
    expect(within(windowEl).getByRole('button', { name: 'Restaurar el modo recepción' })).toBeInTheDocument();
    expect(windowEl.style.left).toBe('40px');
    expect(windowEl.style.top).toBe('60px');
  });

  it('ignores the legacy global key and another person or gym state', async () => {
    window.localStorage.setItem('sx.receptionWindow', JSON.stringify({ open: true, minimized: false, position: null }));
    window.localStorage.setItem(receptionWindowKey('person-9', 7), JSON.stringify({ open: true, minimized: false, position: null }));
    window.localStorage.setItem(receptionWindowKey(TRAINER.id, 99), JSON.stringify({ open: true, minimized: false, position: null }));
    window.history.pushState({}, '', '/recepcion');
    staffApi(TRAINER);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('button', { name: 'Abrir modo recepción' })).toBeInTheDocument();
    expect(screen.queryByRole('dialog', { name: /Modo recepción/ })).not.toBeInTheDocument();
    expect(window.localStorage.getItem('sx.receptionWindow')).toBeNull();
  });

  it('clears every persisted window state on sign-out', () => {
    window.localStorage.setItem('sx.receptionWindow', '{}');
    window.localStorage.setItem(TRAINER_WINDOW_KEY, '{}');
    window.localStorage.setItem('sx.other', 'kept');
    clearReceptionWindowStates();
    expect(window.localStorage.getItem('sx.receptionWindow')).toBeNull();
    expect(window.localStorage.getItem(TRAINER_WINDOW_KEY)).toBeNull();
    expect(window.localStorage.getItem('sx.other')).toBe('kept');
  });

  it('keeps the floating window above menus but below modals and toasts', async () => {
    const fs = await import('node:fs');
    const read = (path: string) => fs.readFileSync(new URL(path, import.meta.url), 'utf8');
    const z = (css: string, selector: string) => Number(new RegExp(`\\${selector} \\{[^}]*z-index: (\\d+)`).exec(css)![1]);
    const windowZ = z(read('../features/reception/floating/ReceptionWindow.module.css'), '.window');
    expect(windowZ).toBeGreaterThan(z(read('../components/ui/Menu.module.css'), '.menu'));
    expect(windowZ).toBeLessThan(z(read('../components/ui/Modal.module.css'), '.overlay'));
    expect(windowZ).toBeLessThan(z(read('../components/ui/Toast.module.css'), '.region'));
  });
});

describe('StudentPassScreen', () => {
  function studentApi(pass: () => Response) {
    return mockApi({
      'GET /api/account/me': () => json(STUDENT),
      'GET /api/account/csrf': () => json({ token: 'csrf-student' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 3 }]),
      'GET /api/student/me/profile': () => json({ id: 31, nombre: 'Martina', apellido: 'Gómez', email: 'martu@example.com', activo: true }),
      'GET /api/student/me/coverage': () => json({ ...COVERAGE_ROW, studentId: 31, fullName: 'Martina Gómez' }),
      'POST /api/student/me/reception/pass': pass,
    });
  }

  it('redirects an old pass bookmark without requesting a QR', async () => {
    window.history.pushState({}, '', '/app/pase');
    const { calls } = studentApi(() => json({ pass: 'opaque-pass', expiresAt: new Date(Date.now() + 30_000).toISOString() }));
    render(<App session={createSession()} />);
    await waitFor(() => expect(window.location.pathname).toBe('/app'));
    expect(calls.some((call) => call.path === '/api/student/me/reception/pass')).toBe(false);
    expect(screen.queryByRole('img', { name: 'Código QR de tu pase de ingreso' })).not.toBeInTheDocument();
  });
});

describe('reception tablet link', () => {
  const TOKEN = 'A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90';
  afterEach(() => { window.localStorage.clear(); });

  it('normalizes pasted values and refuses malformed credentials', () => {
    expect(parseDeviceLink(` ${DEVICE_ID.toUpperCase()} `, `${TOKEN.slice(0, 32)} ${TOKEN.slice(32)}`)).toEqual({ id: DEVICE_ID, token: TOKEN });
    expect(parseDeviceLink(DEVICE_ID, 'tablet-secret-token')).toBeNull();
    expect(parseDeviceLink('not-a-guid', TOKEN)).toBeNull();
  });

  it('links the kiosk and sends the bearer heartbeat without cookies or CSRF', async () => {
    window.history.pushState({}, '', '/recepcion/tablets');
    const { calls, fetchMock } = staffApi(TRAINER, { [`POST /api/reception/devices/${DEVICE_ID}/heartbeat`]: () => empty(204) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Vincular tablet' }));
    const dialog = await screen.findByRole('dialog', { name: 'Vincular esta tablet' });
    await userEvent.type(within(dialog).getByLabelText('Identificador'), DEVICE_ID);
    await userEvent.type(within(dialog).getByLabelText('Credencial'), 'corta');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Vincular' }));
    expect(within(dialog).getByText(/Revisá el identificador y la credencial/)).toBeInTheDocument();
    expect(calls.some((call) => call.path.endsWith('/heartbeat'))).toBe(false);

    await userEvent.clear(within(dialog).getByLabelText('Credencial'));
    await userEvent.type(within(dialog).getByLabelText('Credencial'), TOKEN);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Vincular' }));
    expect(await screen.findByRole('button', { name: 'Tablet conectada' })).toBeInTheDocument();
    const beat = calls.find((call) => call.path === `/api/reception/devices/${DEVICE_ID}/heartbeat`)!;
    expect(beat.method).toBe('POST');
    expect(beat.headers.get('Authorization')).toBe(`Bearer ${TOKEN}`);
    expect(beat.headers.has(CSRF_HEADER)).toBe(false);
    const init = fetchMock.mock.calls.find(([input]) => String(input).endsWith('/heartbeat'))![1] as RequestInit;
    expect(init.credentials).toBe('omit');
    expect(JSON.parse(window.localStorage.getItem(DEVICE_LINK_KEY)!)).toEqual({ id: DEVICE_ID, token: TOKEN });
  });

  it('reports a revoked credential and lets staff unlink the tablet', async () => {
    window.localStorage.setItem(DEVICE_LINK_KEY, JSON.stringify({ id: DEVICE_ID, token: TOKEN }));
    window.history.pushState({}, '', '/recepcion/tablets');
    staffApi(TRAINER, { [`POST /api/reception/devices/${DEVICE_ID}/heartbeat`]: () => empty(401) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Credencial rechazada' }));
    const dialog = await screen.findByRole('dialog', { name: 'Tablet vinculada' });
    expect(within(dialog).getByRole('alert')).toHaveTextContent('La credencial no es válida o la tablet fue revocada.');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Desvincular' }));
    expect(await screen.findByRole('button', { name: 'Vincular tablet' })).toBeInTheDocument();
    expect(window.localStorage.getItem(DEVICE_LINK_KEY)).toBeNull();
  });

  it('stores a freshly registered tablet on this device from the registration dialog', async () => {
    window.history.pushState({}, '', '/recepcion/tablets');
    staffApi(ADMIN, { 'POST /api/reception/devices': () => json({ id: DEVICE_ID, token: TOKEN }, 201) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar tablet' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar tablet' });
    await userEvent.type(within(dialog).getByLabelText('Nombre'), 'Recepción');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Registrar tablet' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Usar en este dispositivo' }));
    expect(screen.getByRole('button', { name: 'Vinculada a este dispositivo' })).toBeDisabled();
    expect(readDeviceLink()).toEqual({ id: DEVICE_ID, token: TOKEN });
  });
});

describe('reception list pagination', () => {
  const occupant = (index: number) => ({ visitId: 1000 + index, studentId: 100 + index, studentName: `Persona ${index}`, enteredAt: '2026-12-03T14:48:00+00:00' });
  const device = (index: number) => ({ id: `5b1f0c8e-2a3d-4e6f-9a1b-${String(index).padStart(12, '0')}`, name: `Tablet ${index}`, lastContactAt: null, revokedAt: null, isOnline: false });
  const offline = (index: number) => ({
    id: index, deviceId: DEVICE_ID, eventId: `0e7a2a4c-9b1d-4c2e-8f3a-${String(index).padStart(12, '0')}`, studentId: 51, kind: 'Entry',
    capturedAt: '2026-12-03T13:00:00+00:00', receivedAt: '2026-12-03T13:05:00+00:00', disposition: null, reviewedAt: null,
  });

  it('pages the people inside 10 at a time instead of appending with «Ver más»', async () => {
    window.history.pushState({}, '', '/recepcion');
    const all = Array.from({ length: 55 }, (_, index) => occupant(index + 1));
    const { calls } = staffApi(ADMIN, {
      'GET /api/reception/occupants': (call) => json(call.path.endsWith('afterStudentId=0') ? all.slice(0, 50) : all.slice(50)),
    });
    render(<App session={createSession()} />);
    const card = within(await screen.findByRole('region', { name: 'En el gimnasio ahora' }));
    expect(await card.findByText(/Mostrando 1–10 de 55/)).toBeInTheDocument();
    expect(card.getAllByRole('button', { name: /Registrar la salida/ })).toHaveLength(10);
    expect(card.queryByRole('button', { name: 'Ver más' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/reception/occupants?afterStudentId=150')).toBe(true);
    await userEvent.click(card.getByRole('button', { name: 'Página 6' }));
    expect(card.getByText('Persona 55')).toBeInTheDocument();
    expect(card.queryByText('Persona 1')).not.toBeInTheDocument();
  });

  it('pages tablets and offline records 10 at a time', async () => {
    window.history.pushState({}, '', '/recepcion/tablets');
    staffApi(ADMIN, {
      'GET /api/reception/devices': () => json(Array.from({ length: 12 }, (_, index) => device(index + 1))),
      'GET /api/reception/offline-records': () => json(Array.from({ length: 13 }, (_, index) => offline(index + 1))),
    });
    render(<App session={createSession()} />);
    const tablets = within(await screen.findByRole('region', { name: 'Tablets' }));
    expect(await tablets.findByText(/Mostrando 1–10 de 12 tablets/)).toBeInTheDocument();
    await userEvent.click(tablets.getByRole('button', { name: 'Página 2' }));
    expect(tablets.getByText('Tablet 12')).toBeInTheDocument();
    expect(tablets.queryByText('Tablet 1')).not.toBeInTheDocument();
    const records = within(screen.getByRole('region', { name: 'Registros sin conexión' }));
    expect(await records.findByText(/Mostrando 1–10 de 13 registros/)).toBeInTheDocument();
    expect(records.queryByRole('button', { name: 'Ver más' })).not.toBeInTheDocument();
    await userEvent.click(records.getByRole('button', { name: 'Página 2' }));
    expect(records.getByRole('button', { name: 'Confirmar el registro 13' })).toBeInTheDocument();
  });
});
