import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseReceipt } from '@/features/reception/api';
import { coverageHeadline, resultBadge } from '@/features/reception/labels';
import { FeeStatus } from '@/components/ui/Badge';
import { CSRF_HEADER } from '@/lib/http';
import { clearReceptionWindowStates, receptionWindowKey } from '@/features/reception/floating/windowStorage';
import { ADMIN, ALL_PERMISSIONS, empty, json, mockApi, type RecordedCall } from './api-mock';

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const TRAINER_WINDOW_KEY = receptionWindowKey(TRAINER.id, TRAINER.gymId);

const receipt = (reason: string, admitted: boolean, id = 42) => ({
  id, gymId: 7, studentId: 51, actorId: 'person-1', occurredAt: '2026-12-03T14:48:00+00:00', businessDate: '2026-12-03', admitted, reason,
});
const HISTORY = {
  businessDate: '2026-12-03', page: 1, pageSize: 20, totalCount: 3,
  items: [
    { id: 3, studentId: 51, studentName: 'Martina Giménez', occurredAt: '2026-12-03T14:48:00+00:00', actorId: 'x', admitted: true, reason: 'PaidCoverage' },
    { id: 2, studentId: 52, studentName: 'Julieta Paz', occurredAt: '2026-12-03T14:41:00+00:00', actorId: 'x', admitted: false, reason: 'CoverageExpired' },
    { id: 1, studentId: 53, studentName: 'Tomás Aguirre', occurredAt: '2026-12-03T14:30:00+00:00', actorId: 'x', admitted: true, reason: 'CoverageExpiringSoon' },
  ],
};
const SUMMARY = {
  businessDate: '2026-12-03', totalAttempts: 3, admittedAttempts: 2, coverageExpiredDenials: 1, inactiveStudentDenials: 0,
  noPaymentDenials: 0, coverageNotStartedDenials: 0,
};
const REPORT = {
  from: '2026-12-03', to: '2026-12-03', totalAdmittedVisits: 2, previousFrom: '2026-12-02', previousTo: '2026-12-02',
  previousTotalAdmittedVisits: 1, admittedVisitsChange: 1, days: [{ businessDate: '2026-12-03', admittedVisits: 2 }],
  hours: Array.from({ length: 24 }, (_, hour) => ({ hour, admittedVisits: hour === 11 ? 2 : 0 })), weekdayHours: [],
};
const ROSTER_ROW = {
  id: 51, nombre: 'Martina', apellido: 'Giménez', email: 'm@example.com', activo: true, paymentStatus: 'NoPayments',
  paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState: 'Active',
};

function staffApi(account: typeof ADMIN, extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(account),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-staff' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: account.role }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 0, noValidPayment: 0, expired: 0, dueSoon: 0, current: 0, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/reception/attempts': () => json(HISTORY),
    'GET /api/reception/summary': () => json(SUMMARY),
    'GET /api/reception/report': () => json(REPORT),
    'GET /api/reception/settings/warning': () => json({ warningDays: 0 }),
    'GET /api/students/roster': () => json({ items: [ROSTER_ROW], page: 1, pageSize: 6, totalCount: 1, businessDate: '2026-12-03' }),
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
    expect(resultBadge({ reason: 'CoverageExpired' })).toEqual({ tone: 'danger', label: 'No entró' });
  });

  it('uses the approved cuota words with covered days', () => {
    expect(coverageHeadline(FeeStatus.Current, '2026-12-27', '2026-12-03').title).toBe('Al día, 24 días');
    expect(coverageHeadline(FeeStatus.ExpiringSoon, '2026-12-05', '2026-12-03').title).toBe('Por vencer, 2 días');
    expect(coverageHeadline(FeeStatus.Expired, '2026-11-29', '2026-12-03').title).toBe('Vencida, hace 5 días');
    expect(coverageHeadline(FeeStatus.NoPayments, null, '2026-12-03').title).toBe('Sin pagos');
  });



});

describe('ReceptionScreen', () => {
  it('shows the admin panel with metrics, today history and rules', async () => {
    window.history.pushState({}, '', '/recepcion');
    staffApi(ADMIN);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Check-in y control de acceso' })).toBeInTheDocument();
    expect(await screen.findByText('Julieta Paz')).toBeInTheDocument();
    expect(screen.getByText('No entró')).toBeInTheDocument();
    expect(screen.getByText('Entró con aviso')).toBeInTheDocument();
    expect(screen.queryByText('En el gimnasio ahora')).not.toBeInTheDocument();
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

  it('saves the warning days', async () => {
    window.history.pushState({}, '', '/recepcion');
    const { calls } = staffApi(ADMIN, { 'PUT /api/reception/settings/warning': () => json({ warningDays: 2 }) });
    render(<App session={createSession()} />);
    const rules = await screen.findByRole('region', { name: 'Reglas de ingreso' });
    await userEvent.click(await within(rules).findByRole('button', { name: '2 días' }));
    await userEvent.click(within(rules).getByRole('button', { name: 'Guardar reglas' }));
    expect(await screen.findByText('Reglas guardadas')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'PUT')!.body).toEqual({ warningDays: 2 });
  });

  it('gives trainers with the permission the same history, hours and rules', async () => {
    window.history.pushState({}, '', '/recepcion');
    staffApi(TRAINER);
    render(<App session={createSession()} />);
    expect(await screen.findByRole('button', { name: 'Ingreso manual' })).toBeInTheDocument();
    expect(await screen.findByText('Julieta Paz')).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Guardar reglas' })).toBeInTheDocument();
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
