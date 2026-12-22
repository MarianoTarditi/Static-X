import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseRecentPayments } from '@/features/payments/api';
import { addDays, businessToday } from '@/lib/dates';
import { ADMIN, ALL_PERMISSIONS, json, mockApi } from './api-mock';

const today = businessToday();
const methods = [1, 2, 3].map((method) => ({ method, validCount: 0, validCents: 0, voidCount: 0, voidCents: 0 }));
const recent = (items: unknown[]) => ({ businessDate: today, page: 1, pageSize: 5, totalCount: items.length, items });
const RECENT = [
  { id: 31, studentId: 4, studentName: 'Camila Sosa', amountCents: 4_200_000, method: 1, paidOn: today, registeredAt: `${today}T13:57:00Z`, isVoid: false, operatorDisplay: 'nico' },
  { id: 30, studentId: 5, studentName: 'Lautaro Fernández', amountCents: 4_200_000, method: 2, paidOn: addDays(today, -2), registeredAt: `${today}T13:15:00Z`, isVoid: false, operatorDisplay: null },
  { id: 29, studentId: 6, studentName: 'Sofía Benítez', amountCents: 3_800_000, method: 3, paidOn: today, registeredAt: `${today}T12:14:00Z`, isVoid: true, operatorDisplay: null },
  { id: 28, studentId: 7, studentName: 'Bruno Díaz', amountCents: 3_800_000, method: 2, paidOn: addDays(today, -3), registeredAt: `${addDays(today, -3)}T13:00:00Z`, isVoid: false, operatorDisplay: null },
];

function api(items: unknown[] = RECENT, overrides: Record<string, () => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/dashboard': () => json({ students: { total: 10, active: 8, inactive: 2, activeWithoutAccount: 0 } }),
    'GET /api/payments/summary': () => json({
      businessDate: today, activeStudents: 8, noValidPayment: 0, expired: 0, dueSoon: 0, current: 8, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/payments/collections': () => json({ businessDate: today, from: today, to: today, methods, validCount: 0, validCents: 0, voidCount: 0, voidCents: 0 }),
    'GET /api/payments': () => json({ items: [], page: 1, pageSize: 5, totalCount: 0 }),
    'GET /api/payments/recent': () => json(recent(items)),
    ...overrides,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('recent payments contract', () => {
  it('parses operator display, void state and the business date', () => {
    const page = parseRecentPayments(recent(RECENT));
    expect(page.businessDate).toBe(today);
    expect(page.items.map((item) => [item.id, item.operatorDisplay, item.isVoid])).toEqual([[31, 'nico', false], [30, null, false], [29, null, true], [28, null, false]]);
  });

  it('rejects items without an explicit void flag or with an invalid method', () => {
    expect(() => parseRecentPayments(recent([{ ...RECENT[0], isVoid: undefined }]))).toThrow();
    expect(() => parseRecentPayments(recent([{ ...RECENT[0], method: 9 }]))).toThrow();
    expect(() => parseRecentPayments({ ...recent(RECENT), businessDate: 'hoy' })).toThrow();
  });
});

describe('DashboardScreen latest payments', () => {
  it('lists the latest payments with registration date and time plus receipt number only', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const card = (await screen.findByRole('heading', { name: 'Últimos pagos' })).closest('.sx-card') as HTMLElement;
    expect(await within(card).findByText('Camila Sosa')).toBeInTheDocument();
    expect(within(card).getByText('Los 6 más recientes')).toBeInTheDocument();
    expect(within(card).getByText(/^Hoy \d{2}:\d{2} · recibo N° 31$/)).toBeInTheDocument();
    expect(within(card).getByText(/^Hoy \d{2}:\d{2} · recibo N° 30$/)).toBeInTheDocument();
    expect(within(card).getByText(/^\d{2}\/\d{2}(\/\d{4})? \d{2}:\d{2} · recibo N° 28$/)).toBeInTheDocument();
    expect(card.textContent).not.toContain('registró');
    expect(card.textContent).not.toContain('con fecha');
    expect(card.textContent).toContain('recibo\u00a0N°\u00a031');
    expect(within(card).getByText('Anulado')).toBeInTheDocument();
    expect(within(card).getByText('Efectivo')).toBeInTheDocument();
    expect(within(card).queryByText('Tarjeta')).not.toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/payments/recent?page=1&pageSize=6&scope=latest')).toBe(true);
    expect(screen.queryByRole('region', { name: 'La puerta, ahora' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/reception/'))).toBe(false);
    expect(calls.some((call) => call.path.startsWith('/api/payments/transactions'))).toBe(false);
  });

  it('renders all six latest rows without an inner scroll list cap', async () => {
    const six = [...RECENT, ...[26, 25, 24].map((id) => ({ ...RECENT[0], id, studentId: id, studentName: `Alumno ${id}` }))].filter((item) => item.id !== 28);
    api(six);
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const card = (await screen.findByRole('heading', { name: 'Últimos pagos' })).closest('.sx-card') as HTMLElement;
    const table = await within(card).findByRole('table');
    expect(within(table).getAllByRole('row')).toHaveLength(7);
  });

  it('shows the empty state when no payment was ever registered', async () => {
    api([]);
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    expect(await screen.findByText('Todavía no hay pagos registrados.')).toBeInTheDocument();
    const card = screen.getByRole('heading', { name: 'Últimos pagos' }).closest('.sx-card') as HTMLElement;
    expect(within(card).getByRole('link', { name: 'Ver todos los pagos del mes' })).toHaveAttribute('href', '/payments?periodo=mes');
    expect(within(card).queryByRole('table')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver todos los pagos del mes por medio de pago' })).toHaveAttribute('href', '/payments?periodo=mes');
  });
});

const OVERDUE = { studentId: 11, fullName: 'Martín Gómez', active: true, pricePer30DaysCents: 3_500_000, lastPayment: null, businessDate: today,
  paidThrough: addDays(today, -10), coverageEndExclusive: addDays(today, -9), status: 3 };

describe('DashboardScreen overdue fees and summary', () => {
  it('asks the server for active expired fichas and counts the link from the same query', async () => {
    const { calls } = api(RECENT, {
      'GET /api/payments': () => json({ items: [OVERDUE], page: 1, pageSize: 5, totalCount: 7 }),
      'GET /api/payments/summary': () => json({
        businessDate: today, activeStudents: 8, noValidPayment: 0, expired: 9, dueSoon: 0, current: 0, estimatedRenewalCount: 3, estimatedRenewalCents: null,
      }),
    });
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const card = (await screen.findByRole('heading', { name: 'Cuotas vencidas', level: 3 })).closest('.sx-card') as HTMLElement;
    expect(await within(card).findByText('Martín Gómez')).toBeInTheDocument();
    expect(within(card).getByRole('link', { name: 'Ver todas las cuotas vencidas (7)' })).toHaveAttribute('href', '/payments?vista=cuotas&cuota=vencidas');
    expect(within(card).getByRole('region', { name: 'Lista de cuotas vencidas' })).toHaveAttribute('data-testid', 'panel-list');
    expect(calls.some((call) => call.path === '/api/payments?page=1&pageSize=20&status=3&active=true')).toBe(true);
    expect(screen.getByRole('img', { name: /^8 alumnos activos: 0 al día \(0\u00a0%\), 0 por vencer/ })).toBeInTheDocument();
  });
});

describe('DashboardScreen tables', () => {
  it('renders overdue fees and latest payments as data tables linking to the student record', async () => {
    api(RECENT, { 'GET /api/payments': () => json({ items: [OVERDUE], page: 1, pageSize: 5, totalCount: 1 }) });
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const overdueCard = (await screen.findByRole('heading', { name: 'Cuotas vencidas', level: 3 })).closest('.sx-card') as HTMLElement;
    const overdueTable = await within(overdueCard).findByRole('table');
    expect(within(overdueTable).getAllByRole('columnheader').map((th) => th.textContent)).toEqual(['Alumno', 'Tarifa', 'Acciones']);
    expect(within(overdueTable).getByRole('link', { name: 'Ver la ficha de Martín Gómez' })).toHaveAttribute('href', '/students/11');
    expect(within(overdueTable).getByRole('button', { name: 'Registrar pago de Martín Gómez' })).toBeInTheDocument();

    const recentCard = screen.getByRole('heading', { name: 'Últimos pagos' }).closest('.sx-card') as HTMLElement;
    const recentTable = await within(recentCard).findByRole('table');
    expect(within(recentTable).getAllByRole('columnheader').map((th) => th.textContent)).toEqual(['Alumno', 'Medio', 'Monto']);
    expect(within(recentTable).getByRole('link', { name: 'Ver la ficha de Camila Sosa' })).toHaveAttribute('href', '/students/4');
    expect(within(recentTable).getAllByRole('row')).toHaveLength(RECENT.length + 1);
  });

  it('opens the student record when a row is clicked', async () => {
    api();
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const recentCard = (await screen.findByRole('heading', { name: 'Últimos pagos' })).closest('.sx-card') as HTMLElement;
    const cell = await within(recentCard).findByText('Efectivo');
    fireEvent.click(cell);
    await waitFor(() => expect(window.location.pathname).toBe('/students/4'));
  });
});

const TRAINER = { ...ADMIN, id: 'person-2', email: 'diego@example.com', role: 2 };
const rosterRow = (id: number, nombre: string, appAccessState = 'Active') => ({
  id, nombre, apellido: 'Paz', email: `${nombre.toLowerCase()}@example.com`, activo: true, paymentStatus: 'Current',
  paidThrough: null, lastPaidOn: null, lastPaymentMethod: null, appAccessState,
});

function trainerApi(roster: (params: URLSearchParams) => unknown) {
  return mockApi({
    'GET /api/account/me': () => json(TRAINER),
    'GET /api/account/permissions': () => json(ALL_PERMISSIONS),
    'GET /api/account/csrf': () => json({ token: 'csrf-trainer' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }]),
    'GET /api/students/roster': (call) => json(roster(new URL(call.path, 'https://localhost').searchParams)),
  });
}
const rosterPage = (items: unknown[], totalCount = items.length) => ({ items, page: 1, pageSize: 5, totalCount, businessDate: today });

describe('Trainer panel', () => {
  it('renders for trainers at /dashboard without redirecting and only reads the trainer roster', async () => {
    const { calls } = trainerApi((params) => {
      if (params.get('pageSize') === '1') return rosterPage([], 12);
      if (params.get('routineReviewDue') === 'true') return rosterPage([rosterRow(21, 'Julieta')], 3);
      return rosterPage([rosterRow(22, 'Bruno', 'NoAccount')], 2);
    });
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Panel', level: 1 })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/dashboard');
    expect(screen.getByRole('link', { name: 'Panel' })).toHaveAttribute('href', '/dashboard');
    const review = (await screen.findByRole('heading', { name: 'Rutinas por revisar', level: 3 })).closest('.sx-card') as HTMLElement;
    expect(await within(review).findByRole('link', { name: 'Ver la ficha de Julieta Paz' })).toHaveAttribute('href', '/students/21');
    expect(within(review).getByRole('link', { name: 'Ver las rutinas de Julieta Paz' })).toHaveAttribute('href', '/students/21?tab=rutina');
    expect(within(review).getByRole('link', { name: 'Ver las 3' })).toBeInTheDocument();
    const noApp = screen.getByRole('heading', { name: 'Alumnos sin cuenta en la app' }).closest('.sx-card') as HTMLElement;
    expect(await within(noApp).findByText('Bruno Paz')).toBeInTheDocument();
    expect(await screen.findByText('12')).toBeInTheDocument();
    // Only the sidebar badge (shared by all staff) reads the payment summary; the panel itself reads no payment data.
    expect(calls.filter((call) => call.path.startsWith('/api/payments') || call.path.startsWith('/api/dashboard')).map((call) => call.path)).toEqual(['/api/payments/summary']);
    expect(calls.some((call) => call.path.includes('routineReviewDue=true') && call.path.includes('activo=true'))).toBe(true);
    expect(calls.some((call) => call.path.includes('appAccessState=NoAccount'))).toBe(true);
  });

  it('shows voseo empty states when the gym has no active students', async () => {
    trainerApi(() => rosterPage([], 0));
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    expect(await screen.findByText(/Todavía no hay alumnos activos en el gimnasio\./)).toBeInTheDocument();
    expect(screen.getByText('Todos los alumnos activos ya tienen cuenta o una invitación en curso.')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/dashboard');
  });
});
