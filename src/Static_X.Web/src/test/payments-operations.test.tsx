import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { parseCashClosing, parsePreview, parseReceipt } from '@/features/payments/api';
import { businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { GUID } from '@/lib/keys';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const methods = (cash: number, transfer: number, card: number) => [
  { method: 1, validCount: cash, validCents: cash * 4_200_000, voidCount: 0, voidCents: 0 },
  { method: 2, validCount: transfer, validCents: transfer * 4_200_000, voidCount: 0, voidCents: 0 },
  { method: 3, validCount: card, validCents: card * 4_200_000, voidCount: 0, voidCents: 0 },
];
const collections = (from: string, to: string, list = methods(3, 2, 1)) => ({
  businessDate: to, from, to, currency: 'ARS', methods: list,
  validCount: list.reduce((sum, item) => sum + item.validCount, 0), validCents: list.reduce((sum, item) => sum + item.validCents, 0),
  voidCount: 0, voidCents: 0,
});
const CASH_PREVIEW = { businessDate: '2026-12-03', methods: methods(3, 2, 1), expectedCashCents: 12_600_000, totalCollectedCents: 25_200_000 };
const closing = (businessDate: string, counted: number, explanation: string | null = null, closedBy = ADMIN.id) => ({
  businessDate, closedBy, closedAt: `${businessDate}T00:05:00Z`, expectedCashCents: 16_800_000, countedCashCents: counted,
  differenceCents: counted - 16_800_000, explanation, methods: methods(4, 0, 0), totalCollectedCents: 16_800_000,
});
const RECEIPT = {
  id: 2870, gymName: 'Fénix Training Club', studentName: 'Camila Sosa', paidOn: '2026-12-03', registeredAt: '2026-12-03T13:57:00Z', method: 1,
  amountCents: 4_780_000, baseAmountCents: 4_200_000, enrollmentFeeCents: 1_000_000, cashDiscountCents: 420_000,
  extensionStart: '2026-12-03', coverageStart: '2026-12-03', coverageEndExclusive: '2027-01-02', isVoid: false,
};

function adminApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', activeStudents: 214, noValidPayment: 17, expired: 17, dueSoon: 31, current: 149, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/payments/collections': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      return json(collections(params.get('from')!, params.get('to')!));
    },
    'GET /api/payments/transactions': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments/prices': () => json([{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01' }]),
    'GET /api/payments/cash/preview': () => json(CASH_PREVIEW),
    'GET /api/payments/cash/closings': (call) => {
      const page = Number(new URL(call.path, 'https://localhost').searchParams.get('page'));
      const items = page === 2 ? [closing('2026-11-20', 16_800_000)] : [closing('2026-12-02', 16_800_000), closing('2026-12-01', 16_600_000, 'Se dio mal un vuelto')];
      return json({ items, page, pageSize: 10, totalCount: 12 });
    },
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/payments'); });
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); });

describe('Cash closing', () => {
  it('shows today by method and closes a matching count with CSRF and a request key', async () => {
    const { calls } = adminApi({ 'POST /api/payments/cash/close': (call) => json({ ...closing('2026-12-03', 12_600_000), ...(call.body as object), differenceCents: 0, expectedCashCents: 12_600_000, countedCashCents: 12_600_000 }) });
    render(<App session={createSession()} />);
    const desk = (await screen.findByRole('heading', { name: 'Caja de hoy' })).closest('.sx-card') as HTMLElement;
    expect(await within(desk).findByText('$ 252.000')).toBeInTheDocument();
    expect(within(desk).getByText('Abierta')).toBeInTheDocument();
    await userEvent.type(within(desk).getByLabelText('Efectivo contado en la caja'), '126.000');
    expect(within(desk).getByText('Coincide con los pagos en efectivo')).toBeInTheDocument();
    await userEvent.click(within(desk).getByRole('button', { name: 'Cerrar caja' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'POST' && call.path === '/api/payments/cash/close')).toBe(true));
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/payments/cash/close')!;
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(post.body).toMatchObject({ businessDate: '2026-12-03', expectedCashCents: 12_600_000, countedCashCents: 12_600_000, explanation: null });
    expect(GUID.test((post.body as { requestKey: string }).requestKey)).toBe(true);
    expect(await screen.findByText('Caja cerrada')).toBeInTheDocument();
  });

  it('asks for an explanation before closing with a discrepancy', async () => {
    const { calls } = adminApi({ 'POST /api/payments/cash/close': () => json(closing('2026-12-03', 12_400_000, 'Vuelto mal dado')) });
    render(<App session={createSession()} />);
    const input = await screen.findByLabelText('Efectivo contado en la caja');
    await userEvent.type(input, '124000');
    expect(screen.getByText('Faltan $ 2.000 contra los pagos en efectivo')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Cerrar caja' }));

    const dialog = await screen.findByRole('dialog', { name: 'La caja no coincide' });
    expect(within(dialog).getByText('faltan $ 2.000')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cerrar con diferencia' }));
    expect(within(dialog).getByRole('alert')).toHaveTextContent('Contá qué pasó');
    expect(calls.some((call) => call.method === 'POST' && call.path === '/api/payments/cash/close')).toBe(false);

    await userEvent.type(within(dialog).getByLabelText('Qué pasó'), 'Vuelto mal dado');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cerrar con diferencia' }));
    await waitFor(() => expect(calls.find((call) => call.path === '/api/payments/cash/close')?.body)
      .toMatchObject({ expectedCashCents: 12_600_000, countedCashCents: 12_400_000, explanation: 'Vuelto mal dado' }));
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'La caja no coincide' })).not.toBeInTheDocument());
  });

  it('refreshes the preview after a stale close (409)', async () => {
    const { calls } = adminApi({ 'POST /api/payments/cash/close': () => json({}, 409) });
    render(<App session={createSession()} />);
    const input = await screen.findByLabelText('Efectivo contado en la caja');
    const before = calls.filter((call) => call.path === '/api/payments/cash/preview').length;
    await userEvent.type(input, '126000');
    await userEvent.click(screen.getByRole('button', { name: 'Cerrar caja' }));
    expect(await screen.findByText(/La caja cambió mientras la contabas/)).toBeInTheDocument();
    await waitFor(() => expect(calls.filter((call) => call.path === '/api/payments/cash/preview').length).toBeGreaterThan(before));
  });

  it('lists previous closings with their match and pages the full history', async () => {
    const { calls } = adminApi();
    render(<App session={createSession()} />);
    const card = (await screen.findByRole('heading', { name: 'Cierres anteriores' })).closest('.sx-card') as HTMLElement;
    expect(await within(card).findByText('Faltaron $ 2.000')).toBeInTheDocument();
    expect(within(card).getByText('Coincide')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/payments/cash/closings?page=1&pageSize=3')).toBe(true);

    await userEvent.click(within(card).getByRole('button', { name: 'Ver todos' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cierres de caja' });
    expect(await within(dialog).findByText('“Se dio mal un vuelto”')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: /Página 2|2/ }));
    await waitFor(() => expect(calls.some((call) => call.path === '/api/payments/cash/closings?page=2&pageSize=10')).toBe(true));
  });

  it('is not offered to Trainers', async () => {
    const { calls } = adminApi({ 'GET /api/account/me': () => json({ ...ADMIN, role: 2 }) });
    render(<App session={createSession()} />);
    await screen.findByRole('heading', { name: 'Cobros', level: 1 });
    expect(screen.queryByRole('heading', { name: 'Caja de hoy' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/payments/cash'))).toBe(false);
  });
});

describe('Register payment breakdown', () => {
  it('shows the base tariff, enrollment fee, cash discount and total from the preview', async () => {
    adminApi({
      'GET /api/payments': () => json({ items: [{
        studentId: 4, fullName: 'Julieta Paz', active: true, pricePer30DaysCents: 4_200_000, lastPayment: null,
        businessDate: '2026-12-03', paidThrough: null, coverageEndExclusive: null, status: 0,
      }], page: 1, pageSize: 20, totalCount: 1 }),
      'GET /api/payments/students/4': () => json([]),
      'POST /api/payments/students/4/preview': () => json({
        revision: 0, amountCents: 4_780_000, baseAmountCents: 4_200_000, enrollmentFeeCents: 1_000_000, cashDiscountCents: 420_000, currency: 'ARS',
        extensionStart: businessToday(), coverageStart: businessToday(), coverageEndExclusive: '2027-01-02', previewToken: 'protected',
      }),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(await within(dialog).findByRole('button', { name: 'Confirmar pago de $ 47.800' })).toBeInTheDocument();
    expect(within(dialog).getByText('Inscripción')).toBeInTheDocument();
    expect(within(dialog).getByText('$ 10.000')).toBeInTheDocument();
    expect(within(dialog).getByText('Descuento por efectivo')).toBeInTheDocument();
    expect(within(dialog).getByText('−$ 4.200')).toBeInTheDocument();
    expect(within(dialog).getByText('$ 42.000')).toBeInTheDocument();
  });
});

describe('Receipts', () => {
  it('renders the staff receipt with its breakdown and prints it', async () => {
    const print = vi.spyOn(window, 'print').mockImplementation(() => {});
    const { calls } = adminApi({ 'GET /api/payments/2870/receipt': () => json(RECEIPT) });
    window.history.pushState({}, '', '/payments/2870/recibo?imprimir=1');
    render(<App session={createSession()} />);
    const paper = await screen.findByRole('article', { name: 'Recibo N° 2870' });
    expect(within(paper).getByText('Fénix Training Club')).toBeInTheDocument();
    expect(within(paper).getByText('Camila Sosa')).toBeInTheDocument();
    expect(within(paper).getByText('$ 47.800')).toBeInTheDocument();
    expect(within(paper).getByText('Inscripción')).toBeInTheDocument();
    expect(within(paper).getByText('Cuota, cobertura del 03/12/2026 al 01/01/2027')).toBeInTheDocument();
    await waitFor(() => expect(print).toHaveBeenCalledTimes(1));
    await userEvent.click(screen.getByRole('button', { name: 'Imprimir' }));
    expect(print).toHaveBeenCalledTimes(2);
    expect(calls.some((call) => call.path === '/api/payments/2870/receipt')).toBe(true);
    expect(document.title).toBe('Recibo N° 2870, Static-X');
  });

  it('shows the period paid by a renewal from its extension start, not from the contiguous coverage start', async () => {
    adminApi({
      'GET /api/payments/2871/receipt': () => json({
        ...RECEIPT, id: 2871, paidOn: '2026-12-28', extensionStart: '2027-01-02', coverageStart: '2026-12-03', coverageEndExclusive: '2027-02-01',
      }),
    });
    window.history.pushState({}, '', '/payments/2871/recibo');
    render(<App session={createSession()} />);
    const paper = await screen.findByRole('article', { name: 'Recibo N° 2871' });
    expect(within(paper).getByText('Cuota, cobertura del 02/01/2027 al 31/01/2027')).toBeInTheDocument();
    expect(within(paper).queryByText(/cobertura del 03\/12\/2026/)).not.toBeInTheDocument();
  });

  it('falls back to the coverage start for a receipt without the extension start', () => {
    expect(parseReceipt({ ...RECEIPT, coverageStart: '2026-11-03', extensionStart: undefined }).extensionStart).toBe('2026-11-03');
    expect(() => parseReceipt({ ...RECEIPT, extensionStart: 'not-a-date' })).toThrow();
  });

  it('shows a safe message for a missing receipt', async () => {
    adminApi({ 'GET /api/payments/99/receipt': () => json({ title: 'internal' }, 404) });
    window.history.pushState({}, '', '/payments/99/recibo');
    render(<App session={createSession()} />);
    expect(await screen.findByText('No encontramos el recibo')).toBeInTheDocument();
    expect(screen.queryByText('internal')).not.toBeInTheDocument();
  });

  it('lets a Student open their own receipt from Mis pagos', async () => {
    const student = { ...ADMIN, id: 'person-3', role: 3 };
    const payment = { id: 12, sequence: 1, amountCents: 4_200_000, paidOn: '2026-11-21', method: 2, extensionStart: '2026-11-21', coverageStart: '2026-11-21', coverageEndExclusive: '2026-12-21', isVoid: true };
    const { calls } = mockApi({
      'GET /api/account/me': () => json(student),
      'GET /api/account/csrf': () => json({ token: 'csrf-student' }),
      'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 3 }]),
      'GET /api/student/me/coverage': () => json({
        studentId: 31, fullName: 'Martina Gómez', active: true, pricePer30DaysCents: 4_200_000, lastPayment: null,
        businessDate: '2026-12-03', paidThrough: null, coverageEndExclusive: null, status: 0,
      }),
      'GET /api/student/me/payments': () => json([payment]),
      'GET /api/student/me/payments/12/receipt': () => json({
        ...RECEIPT, id: 12, studentName: 'Martina Gómez', method: 2, amountCents: 4_200_000, enrollmentFeeCents: 0, cashDiscountCents: 0, isVoid: true,
      }),
    });
    window.history.pushState({}, '', '/app/pagos');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('link', { name: 'Ver el recibo N° 12 del 21/11/2026' }));
    const paper = await screen.findByRole('article', { name: 'Recibo N° 12' });
    expect(within(paper).getByText(/Este pago fue anulado/)).toBeInTheDocument();
    expect(within(paper).queryByText('Inscripción')).not.toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/student/me/payments/12/receipt')).toBe(true);
    expect(calls.some((call) => call.path.startsWith('/api/payments/'))).toBe(false);
  });
});

describe('Payment parsers', () => {
  it('reject inconsistent breakdowns and differences', () => {
    const preview = { revision: 1, amountCents: 100, baseAmountCents: 100, enrollmentFeeCents: 10, cashDiscountCents: 0, extensionStart: '2026-12-03', coverageStart: '2026-12-03', coverageEndExclusive: '2027-01-02', previewToken: 't' };
    expect(() => parsePreview(preview)).toThrow();
    expect(parsePreview({ ...preview, amountCents: 110 }).enrollmentFeeCents).toBe(10);
    expect(() => parseReceipt({ ...RECEIPT, amountCents: 1 })).toThrow();
    expect(() => parseCashClosing({ ...closing('2026-12-01', 100), differenceCents: 5 })).toThrow();
    expect(parseCashClosing(closing('2026-12-01', 16_600_000)).differenceCents).toBe(-200_000);
  });
});
