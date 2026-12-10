import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { addDays, businessToday, monthEnd, monthStart } from '@/lib/dates';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const methods = (transfer: number, cash: number, card: number) => [
  { method: 1, validCount: 1, validCents: cash, voidCount: 0, voidCents: 0 },
  { method: 2, validCount: 1, validCents: transfer, voidCount: 0, voidCents: 0 },
  { method: 3, validCount: 1, validCents: card, voidCount: 1, voidCents: 100_000 },
];
const summary = (from: string, to: string, factor: number) => ({
  businessDate: businessToday(), from, to, methods: methods(300_000_000 * factor, 200_000_000 * factor, 100_000_000 * factor),
  validCount: 30 * factor, validCents: 600_000_000 * factor, voidCount: 2, voidCents: 400_000,
});

/** Builds a report response whose months are clipped to the requested range. */
function report(call: RecordedCall) {
  const params = new URL(call.path, 'https://localhost').searchParams;
  const from = params.get('from')!;
  const to = params.get('to')!;
  const months = [];
  for (let start = from; start <= to; start = monthStart(start, 1)) {
    const end = monthEnd(start) < to ? monthEnd(start) : to;
    months.push({ from: start, to: end, totalCents: 6_000_000, methods: methods(3_000_000, 2_000_000, 1_000_000) });
  }
  return json({ current: summary(from, to, 1), previous: summary(addDays(from, -10), addDays(from, -1), 0.5), collectedCentsChange: 300_000_000, months });
}

function api(role = 1) {
  return mockApi({
    'GET /api/account/me': () => json({ ...ADMIN, role }),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role }]),
    'GET /api/payments/summary': () => json({
      businessDate: businessToday(), activeStudents: 1, noValidPayment: 0, expired: 0, dueSoon: 0, current: 1, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/payments/collections/report': report,
    'GET /api/payments/collections': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      return json(summary(params.get('from')!, params.get('to')!, 1));
    },
    'GET /api/payments/transactions': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments/prices': () => json([]),
    'GET /api/payments/cash/preview': () => json({ businessDate: businessToday(), methods: methods(0, 0, 0), expectedCashCents: 0, totalCollectedCents: 0 }),
    'GET /api/payments/cash/closings': () => json({ items: [], page: 1, pageSize: 3, totalCount: 0 }),
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('ReportsScreen', () => {
  it('shows six months of collections by method with the previous-period comparison', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Reportes', level: 1 })).toBeInTheDocument();
    const today = businessToday();
    await waitFor(() => expect(calls.some((call) => call.path === `/api/payments/collections/report?from=${monthStart(today, -5)}&to=${today}`)).toBe(true));
    expect(await screen.findByText('$ 6 M')).toBeInTheDocument();
    expect(screen.getByText('+100,0 % vs. los 6 meses anteriores')).toBeInTheDocument();
    expect(screen.getByText('Transferencia es el medio más usado: 50 % de lo cobrado en el período.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Reportes' })).toHaveAttribute('aria-current', 'page');
    expect(document.title).toBe('Reportes, Static-X');
  });

  it('switches period, chart type and legend, and drills into a month', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    const today = businessToday();
    await userEvent.click(await screen.findByRole('button', { name: '3 meses' }));
    await waitFor(() => expect(calls.some((call) => call.path === `/api/payments/collections/report?from=${monthStart(today, -2)}&to=${today}`)).toBe(true));

    await userEvent.click(await screen.findByRole('button', { name: 'Tabla' }));
    const table = await screen.findByRole('table');
    expect(within(table).getAllByRole('row')).toHaveLength(4);
    expect(within(table).getAllByText('$ 30.000').length).toBeGreaterThan(0);

    const efectivo = screen.getByRole('button', { name: 'Efectivo', pressed: true });
    await userEvent.click(efectivo);
    expect(screen.getByRole('button', { name: 'Efectivo', pressed: false })).toBeInTheDocument();
    expect(within(screen.getByRole('table')).queryByRole('columnheader', { name: 'Efectivo' })).not.toBeInTheDocument();

    const detail = screen.getByRole('complementary', { name: 'Detalle' });
    await userEvent.click(within(detail).getByRole('button', { name: /Ver los pagos de/ }));
    await screen.findByRole('heading', { name: 'Cobros', level: 1 });
    await waitFor(() => expect(calls.some((call) => call.path.startsWith(`/api/payments/transactions?from=${monthStart(today)}&to=${today}&voidState=valid`))).toBe(true));
  });

  it('validates a custom range before requesting it', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: /Elegir fechas/ }));
    const from = screen.getByLabelText('Desde');
    await userEvent.clear(from);
    await userEvent.type(from, '2024-01-01');
    expect(screen.getByRole('alert')).toHaveTextContent('hasta 366 días');
    expect(screen.getByRole('button', { name: 'Aplicar' })).toBeDisabled();
    await userEvent.clear(from);
    await userEvent.type(from, '2026-01-01');
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar' }));
    await waitFor(() => expect(calls.some((call) => call.path.startsWith('/api/payments/collections/report?from=2026-01-01&to='))).toBe(true));
  });

  it('is GymAdmin only', async () => {
    const { calls } = api(2);
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Reportes', level: 1 })).not.toBeInTheDocument());
    expect(screen.queryByRole('link', { name: 'Reportes' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/payments/collections/report'))).toBe(false);
  });
});
