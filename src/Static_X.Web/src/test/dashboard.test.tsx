import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseRecentPayments } from '@/features/payments/api';
import { addDays, businessToday } from '@/lib/dates';
import { ADMIN, json, mockApi } from './api-mock';

const today = businessToday();
const methods = [1, 2, 3].map((method) => ({ method, validCount: 0, validCents: 0, voidCount: 0, voidCents: 0 }));
const recent = (items: unknown[]) => ({ businessDate: today, page: 1, pageSize: 5, totalCount: items.length, items });
const RECENT = [
  { id: 31, studentId: 4, studentName: 'Camila Sosa', amountCents: 4_200_000, method: 1, paidOn: today, registeredAt: `${today}T13:57:00Z`, isVoid: false, operatorDisplay: 'nico' },
  { id: 30, studentId: 5, studentName: 'Lautaro Fernández', amountCents: 4_200_000, method: 2, paidOn: addDays(today, -2), registeredAt: `${today}T13:15:00Z`, isVoid: false, operatorDisplay: null },
  { id: 29, studentId: 6, studentName: 'Sofía Benítez', amountCents: 3_800_000, method: 3, paidOn: today, registeredAt: `${today}T12:14:00Z`, isVoid: true, operatorDisplay: null },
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
    expect(page.items.map((item) => [item.id, item.operatorDisplay, item.isVoid])).toEqual([[31, 'nico', false], [30, null, false], [29, null, true]]);
  });

  it('rejects items without an explicit void flag or with an invalid method', () => {
    expect(() => parseRecentPayments(recent([{ ...RECENT[0], isVoid: undefined }]))).toThrow();
    expect(() => parseRecentPayments(recent([{ ...RECENT[0], method: 9 }]))).toThrow();
    expect(() => parseRecentPayments({ ...recent(RECENT), businessDate: 'hoy' })).toThrow();
  });
});

describe('DashboardScreen latest payments', () => {
  it('lists payments registered today with operator, backdated date and voided state', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    const card = (await screen.findByRole('heading', { name: 'Últimos pagos' })).closest('.sx-card') as HTMLElement;
    expect(await within(card).findByText('Camila Sosa')).toBeInTheDocument();
    expect(within(card).getByText(/^Hoy \d{2}:\d{2}, registró nico, recibo N° 31$/)).toBeInTheDocument();
    expect(within(card).getByText(/^Hoy \d{2}:\d{2}, con fecha \d{2}\/\d{2}(\/\d{4})?, recibo N° 30$/)).toBeInTheDocument();
    expect(card.textContent).toContain('recibo\u00a0N°\u00a031');
    expect(within(card).getByText('Anulado')).toBeInTheDocument();
    expect(within(card).getByText('Efectivo')).toBeInTheDocument();
    expect(within(card).queryByText('Tarjeta')).not.toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/payments/recent?page=1&pageSize=5')).toBe(true);
    expect(screen.queryByRole('region', { name: 'La puerta, ahora' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/reception/'))).toBe(false);
    expect(calls.some((call) => call.path.startsWith('/api/payments/transactions'))).toBe(false);
  });

  it('shows the empty state when nothing was registered today', async () => {
    api([]);
    window.history.pushState({}, '', '/dashboard');
    render(<App session={createSession()} />);
    expect(await screen.findByText('Todavía no hay pagos hoy.')).toBeInTheDocument();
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
    expect(within(card).getByRole('link', { name: 'Ver las 7' })).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/payments?page=1&pageSize=5&status=3&active=true')).toBe(true);
    expect(screen.getByRole('img', { name: /^8 alumnos activos: 0 al día \(0\u00a0%\), 0 por vencer/ })).toBeInTheDocument();
  });
});
