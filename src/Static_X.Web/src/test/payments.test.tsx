import { coveragePeriodLabel, paymentDateTime } from '@/features/payments/components/StudentPayments';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { businessToday } from '@/lib/dates';
import { CSRF_HEADER } from '@/lib/http';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

const methods = (cash: number, transfer: number, card: number) => [
  { method: 1, validCount: cash, validCents: cash * 4_200_000, voidCount: 0, voidCents: 0 },
  { method: 2, validCount: transfer, validCents: transfer * 4_200_000, voidCount: 0, voidCents: 0 },
  { method: 3, validCount: card, validCents: card * 4_200_000, voidCount: 1, voidCents: 4_200_000 },
];

const collections = (from: string, to: string, list: ReturnType<typeof methods>) => ({
  businessDate: to, from, to, currency: 'ARS', methods: list,
  validCount: list.reduce((sum, item) => sum + item.validCount, 0), validCents: list.reduce((sum, item) => sum + item.validCents, 0),
  voidCount: 1, voidCents: 4_200_000,
});
const TRANSACTIONS = [
  { id: 2870, studentId: 1, studentName: 'Camila Sosa', paidOn: '2026-12-03', registeredAt: '2026-12-03T13:57:00Z', method: 1, amountCents: 4_200_000, isVoid: false },
  { id: 2869, studentId: 2, studentName: 'Lautaro Fernández', paidOn: '2026-12-03', registeredAt: '2026-12-03T13:15:00Z', method: 2, amountCents: 4_200_000, isVoid: false },
];
const COVERAGE = [{
  studentId: 4, fullName: 'Julieta Paz', active: true, pricePer30DaysCents: 4_200_000, lastPayment: null,
  businessDate: '2026-12-03', paidThrough: '2026-11-27', coverageEndExclusive: '2026-11-28', status: 3,
}];

/** RFC 7807 problem response carrying a machine-readable type and an internal-looking title the UI must never show. */
const problem = (status: number, type: string) => new Response(JSON.stringify({ status, type, title: 'Internal diagnostic' }), {
  status, headers: { 'Content-Type': 'application/problem+json' },
});

function paymentsApi(extra: Record<string, (call: RecordedCall) => Response> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(ADMIN),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role: 1 }]),
    'GET /api/payments/summary': () => json({
      businessDate: '2026-12-03', currency: 'ARS', activeStudents: 214, noValidPayment: 17, expired: 17, dueSoon: 31, current: 149,
      estimatedRenewalCount: 40, estimatedRenewalCents: 168_000_000,
    }),
    'GET /api/payments/collections': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      const from = params.get('from')!;
      const to = params.get('to')!;
      return json(collections(from, to, from === to ? methods(3, 2, 1) : methods(11, 13, 3)));
    },
    'GET /api/payments/transactions': () => json({ items: TRANSACTIONS, page: 1, pageSize: 20, totalCount: 3, validCount: 2, validCents: 6_000_000, voidCount: 1, voidCents: 4_200_000 }),
    'GET /api/payments': () => json({ items: COVERAGE, page: 1, pageSize: 20, totalCount: 1 }),
    'GET /api/payments/prices': () => json([{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01', currency: 'ARS' }]),
    'GET /api/payments/students/4': () => json([]),
    ...extra,
  });
}

beforeEach(() => { window.history.pushState({}, '', '/payments'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('PaymentsScreen', () => {
  it('labels the month chip «Este mes», shows «Fecha y hora» without the paid-on detail and offers no card method', async () => {
    paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await within(main).findByText('Camila Sosa');
    const period = within(main).getByRole('group', { name: 'Período' });
    expect(within(period).getByText('Este mes')).toBeInTheDocument();
    expect(within(main).getByRole('columnheader', { name: /Fecha y hora/ })).toBeInTheDocument();
    expect(within(main).queryByRole('columnheader', { name: /^Hora/ })).not.toBeInTheDocument();
    expect(within(main).queryByText(/Pagó el/)).not.toBeInTheDocument();
    await userEvent.click(within(main).getByRole('button', { name: /^Medio:/ }));
    expect(screen.queryByRole('menuitemradio', { name: 'Tarjeta' })).not.toBeInTheDocument();
    expect(screen.queryByText('Tarjeta')).not.toBeInTheDocument();
  });

  it('sorts every column on the server and reflects it with aria-sort', async () => {
    const { calls } = paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await within(main).findByText('Camila Sosa');
    expect(calls.some((call) => call.path.includes('/api/payments/transactions') && call.path.includes('sort=registered&direction=desc'))).toBe(true);
    expect(within(main).getByRole('columnheader', { name: /Fecha y hora/ })).toHaveAttribute('aria-sort', 'descending');
    await userEvent.click(within(main).getByRole('button', { name: /^Monto\. Ordenar/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('sort=amount&direction=asc'))).toBe(true));
    expect(within(main).getByRole('columnheader', { name: /Monto/ })).toHaveAttribute('aria-sort', 'ascending');
    await userEvent.click(within(main).getByRole('button', { name: /^Monto\. Ordenar/ }));
    await waitFor(() => expect(calls.some((call) => call.path.includes('sort=amount&direction=desc'))).toBe(true));
    for (const name of ['Recibo', 'Alumno', 'Medio']) expect(within(main).getByRole('button', { name: new RegExp(`^${name}\\. Ordenar`) })).toBeInTheDocument();
  });

  it('always shows the pagination bar on the Pagos and Cuotas tables, even with a single page, and requests the aligned page sizes', async () => {
    const { calls } = paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    await within(main).findByText('Camila Sosa');
    const panel = within(main).getByRole('tabpanel', { name: 'Pagos' });
    // The Pagos/Cuotas tabs live inside the table card heading.
    expect(panel.querySelector('.sx-table-wrap .sx-card-head [role="tablist"]')).not.toBeNull();
    expect(within(panel).getByText('Mostrando 1–3 de 3 pagos')).toBeInTheDocument();
    const pages = within(panel).getByRole('navigation', { name: 'Paginación' });
    expect(within(pages).getByRole('button', { name: 'Página anterior' })).toBeDisabled();
    expect(within(pages).getByRole('button', { name: 'Página siguiente' })).toBeDisabled();
    expect(calls.some((call) => call.path.includes('/api/payments/transactions') && call.path.includes('pageSize=6'))).toBe(true);

    await userEvent.click(within(main).getByRole('tab', { name: /Cuotas/ }));
    const coverage = await within(main).findByRole('tabpanel', { name: 'Cuotas' });
    expect(await within(coverage).findByText('Mostrando 1–1 de 1 alumno')).toBeInTheDocument();
    expect(within(within(coverage).getByRole('navigation', { name: 'Paginación' })).getByRole('button', { name: 'Página siguiente' })).toBeDisabled();
    expect(calls.some((call) => /\/api\/payments\?.*pageSize=7/.test(call.path))).toBe(true);
  });

  it('opens the student record from anywhere on the row, with the keyboard too', async () => {
    paymentsApi({ 'GET /api/students/1': () => new Response(null, { status: 404 }) });
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    const cell = await within(main).findByText('N° 2870');
    const row = cell.closest('tr')!;
    expect(row).toHaveAttribute('tabindex', '0');
    await userEvent.click(cell);
    await waitFor(() => expect(window.location.pathname).toBe('/students/1'));
    expect(window.location.search).toBe('?tab=pagos');
  });

  it('opens the row in a new tab with Ctrl+click and with Enter on the focused row', async () => {
    const open = vi.fn();
    vi.stubGlobal('open', open);
    paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    const row = (await within(main).findByText('N° 2869')).closest('tr')!;
    fireEvent.click(row, { ctrlKey: true });
    expect(open).toHaveBeenCalledWith('/students/2?tab=pagos', '_blank', 'noopener');
    row.focus();
    await userEvent.keyboard('{Enter}');
    await waitFor(() => expect(window.location.pathname).toBe('/students/2'));
  });

  it('shows collections, the payment table and the overdue counter for the selected GymAdmin', async () => {
    paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    expect(await within(main).findByText('Camila Sosa')).toBeInTheDocument();
    expect(within(main).getByText('N° 2870')).toBeInTheDocument();
    expect(await within(main).findByText('$ 252.000', { selector: '.sx-metric-value' })).toBeInTheDocument();
    expect(await within(main).findByTestId('payments-summary')).toHaveTextContent('2 pagos · Total $ 60.000 · 1 anulado no suma');
    expect(await screen.findByLabelText('17 cuotas vencidas')).toBeInTheDocument();
    expect(document.title).toBe('Cobros, Static-X');
  });

  it('opens the transaction ⋮ menu with right click and keeps the native menu on rows without actions', async () => {
    paymentsApi();
    render(<App session={createSession()} />);
    const main = await screen.findByRole('main');
    const row = (await within(main).findByText('N° 2870')).closest('tr')!;
    const items = (menu: HTMLElement) => within(menu).getAllByRole('menuitem').map((item) => [item.textContent, (item as HTMLButtonElement).disabled]);
    await userEvent.click(within(row).getByRole('button', { name: /acciones/i }));
    const expected = items(screen.getByRole('menu'));
    await userEvent.keyboard('{Escape}');
    expect(fireEvent.contextMenu(row.cells[2]!, { clientX: 30, clientY: 30 })).toBe(false);
    expect(items(await screen.findByRole('menu'))).toEqual(expected);
    await userEvent.keyboard('{Escape}');
    // A heading outside any row with actions keeps the browser's own menu.
    expect(fireEvent.contextMenu(within(main).getAllByRole('columnheader')[0]!)).toBe(true);
  });

  it('opens «Registrar pago» from a coverage row context menu with the mouse and the keyboard', async () => {
    paymentsApi({
      'POST /api/payments/students/4/preview': () => json({
        revision: 3, amountCents: 4_200_000, baseAmountCents: 4_200_000, enrollmentFeeCents: 0, cashDiscountCents: 0, currency: 'ARS', extensionStart: businessToday(), coverageStart: businessToday(),
        coverageEndExclusive: '2027-01-02', previewToken: 'protected-preview',
      }),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' });
    const row = screen.getByRole('button', { name: 'Registrar pago de Julieta Paz' }).closest('tr')!;
    expect(row).toHaveAttribute('tabindex', '0');

    // Right click opens the menu; Escape closes it.
    await userEvent.pointer({ keys: '[MouseRight]', target: row.cells[2]! });
    expect(await screen.findByRole('menu', { name: 'Más acciones para Julieta Paz' })).toBeInTheDocument();
    await userEvent.keyboard('{Escape}');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    // Outside click and scroll close it too.
    await userEvent.pointer({ keys: '[MouseRight]', target: row.cells[2]! });
    expect(await screen.findByRole('menu')).toBeInTheDocument();
    await userEvent.click(document.body);
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();
    await userEvent.pointer({ keys: '[MouseRight]', target: row.cells[2]! });
    expect(await screen.findByRole('menu')).toBeInTheDocument();
    window.dispatchEvent(new Event('scroll'));
    await waitFor(() => expect(screen.queryByRole('menu')).not.toBeInTheDocument());

    // Shift+F10 on the focused row opens it; choosing the item opens the existing flow for that student.
    row.focus();
    await userEvent.keyboard('{Shift>}{F10}{/Shift}');
    const menu = await screen.findByRole('menu', { name: 'Más acciones para Julieta Paz' });
    await userEvent.click(within(menu).getByRole('menuitem', { name: 'Registrar pago' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(within(dialog).getByText('Julieta Paz')).toBeInTheDocument();
  });

  it('previews and registers a payment with the CSRF token and one idempotency key', async () => {
    const { calls } = paymentsApi({
      'POST /api/payments/students/4/preview': () => json({
        revision: 3, amountCents: 4_200_000, baseAmountCents: 4_200_000, enrollmentFeeCents: 0, cashDiscountCents: 0, currency: 'ARS', extensionStart: businessToday(), coverageStart: businessToday(),
        coverageEndExclusive: '2027-01-02', previewToken: 'protected-preview',
      }),
      'POST /api/payments/students/4': (call) => json({
        id: 2871, sequence: 4, priceId: 1, amountCents: 4_200_000, currency: 'ARS', paidOn: (call.body as { paidOn: string }).paidOn, method: 2,
        extensionStart: businessToday(), coverageStart: businessToday(), coverageEndExclusive: '2027-01-02', isVoid: false, registeredAt: '2026-12-03T14:52:00Z',
      }, 201),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(within(dialog).getAllByRole('radio')).toHaveLength(2);
    expect(within(dialog).queryByRole('radio', { name: /Tarjeta/ })).not.toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('radio', { name: /Transferencia/ }));
    const confirm = await within(dialog).findByRole('button', { name: 'Confirmar pago de $ 42.000' });
    await waitFor(() => expect(calls.filter((call) => call.path === '/api/payments/students/4/preview').at(-1)?.body).toEqual({ paidOn: businessToday(), method: 2 }));
    await waitFor(() => expect(confirm).toBeEnabled());
    await userEvent.click(confirm);

    const receipt = await screen.findByRole('dialog', { name: 'Pago registrado' });
    expect(within(receipt).getByText('Recibo N° 2871')).toBeInTheDocument();
    expect(within(receipt).getByText('Transferencia')).toBeInTheDocument();
    expect(within(receipt).getByRole('button', { name: 'Ver recibo' })).toHaveClass('sx-btn--primary');
    const post = calls.find((call) => call.method === 'POST' && call.path === '/api/payments/students/4')!;
    expect(post.headers.get(CSRF_HEADER)).toBe('csrf-admin');
    expect(post.body).toMatchObject({ paidOn: businessToday(), method: 2, previewToken: 'protected-preview' });
    expect(typeof (post.body as { idempotencyKey: string }).idempotencyKey).toBe('string');
  });

  it('keeps the student picker navigable when the first coverage page contains only inactive fichas', async () => {
    const { calls } = paymentsApi({
      'GET /api/payments': (call) => {
        const page = Number(new URL(call.path, 'https://localhost').searchParams.get('page'));
        return json({ page, pageSize: 8, totalCount: 9, items: page === 1
          ? Array.from({ length: 8 }, (_, index) => ({ ...COVERAGE[0], studentId: index + 1, fullName: `Ficha ${index + 1}`, active: false }))
          : COVERAGE });
      },
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(await within(dialog).findByText('No hay fichas activas en esta página. Buscá por nombre o pasá a la siguiente.')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Página siguiente' }));
    expect(await within(dialog).findByText('Julieta Paz')).toBeInTheDocument();
    expect(calls.some((call) => call.path.includes('/api/payments?page=2&pageSize=8'))).toBe(true);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Elegir' }));
    expect(within(dialog).getByRole('button', { name: 'Confirmar pago' })).toBeDisabled();
  });

  it('lets the operator retry a failed student search without closing the payment dialog', async () => {
    let attempts = 0;
    paymentsApi({ 'GET /api/payments': () => ++attempts === 1
      ? new Response(null, { status: 503 })
      : json({ page: 1, pageSize: 8, totalCount: 1, items: COVERAGE }) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(await within(dialog).findByText('No pudimos buscar alumnos.')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole('button', { name: 'Probar de nuevo' }));
    expect(await within(dialog).findByText('Julieta Paz')).toBeInTheDocument();
    expect(attempts).toBe(2);
  });

  it('shows the specific Spanish message when no tariff covers the payment period', async () => {
    paymentsApi({
      'POST /api/payments/students/4/preview': () => problem(409, 'urn:static-x:payment-tariff-missing'),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(await within(dialog).findByText(/^No hay un precio vigente para ese período\./)).toBeInTheDocument();
    expect(within(dialog).queryByText(/^No podemos cobrar con esa fecha/)).not.toBeInTheDocument();
    expect(within(dialog).queryByText(/Internal diagnostic/)).not.toBeInTheDocument();
  });

  it('falls back to the combined message when a rejection has no recognized code', async () => {
    paymentsApi({
      'POST /api/payments/students/4/preview': () => problem(409, 'urn:static-x:something-else'),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    expect(await within(dialog).findByText(/^No podemos cobrar con esa fecha/)).toBeInTheDocument();
  });

  it('re-previews automatically when the confirmation is stale and retries with a new idempotency key', async () => {
    type Body = { previewToken: string; idempotencyKey: string };
    let previews = 0;
    let registrations = 0;
    const { calls } = paymentsApi({
      'POST /api/payments/students/4/preview': () => json({
        revision: previews, amountCents: 4_200_000, baseAmountCents: 4_200_000, enrollmentFeeCents: 0, cashDiscountCents: 0, currency: 'ARS',
        extensionStart: businessToday(), coverageStart: businessToday(), coverageEndExclusive: '2027-01-02', previewToken: `preview-${++previews}`,
      }),
      'POST /api/payments/students/4': (call) => (++registrations === 1
        ? problem(409, 'urn:static-x:payment-preview-stale')
        : json({
          id: 2872, sequence: 1, priceId: 1, amountCents: 4_200_000, currency: 'ARS', paidOn: (call.body as { paidOn: string }).paidOn, method: 1,
          extensionStart: businessToday(), coverageStart: businessToday(), coverageEndExclusive: '2027-01-02', isVoid: false, registeredAt: '2026-12-03T14:52:00Z',
        }, 201)),
    });
    window.history.pushState({}, '', '/payments?vista=cuotas');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar pago de Julieta Paz' }));
    const dialog = await screen.findByRole('dialog', { name: 'Registrar pago' });
    const confirm = await within(dialog).findByRole('button', { name: 'Confirmar pago de $ 42.000' });
    await waitFor(() => expect(confirm).toBeEnabled());
    const previewsBefore = previews;
    await userEvent.click(confirm);

    expect(await within(dialog).findByText(/^El cálculo cambió mientras lo revisabas/)).toBeInTheDocument();
    await waitFor(() => expect(previews).toBe(previewsBefore + 1));
    const retry = await within(dialog).findByRole('button', { name: 'Confirmar pago de $ 42.000' });
    await waitFor(() => expect(retry).toBeEnabled());
    await userEvent.click(retry);

    expect(await screen.findByRole('dialog', { name: 'Pago registrado' })).toBeInTheDocument();
    const posts = calls.filter((call) => call.method === 'POST' && call.path === '/api/payments/students/4');
    expect(posts).toHaveLength(2);
    const [first, second] = posts.map((call) => call.body as Body) as [Body, Body];
    expect(second.previewToken).toBe(`preview-${previews}`);
    expect(second.previewToken).not.toBe(first.previewToken);
    expect(second.idempotencyKey).not.toBe(first.idempotencyKey);
  });

  it('directs payment actions to the student history instead of offering an unverified void', async () => {
    paymentsApi();
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Acciones del recibo N° 2870' }));
    expect(screen.queryByRole('menuitem', { name: 'Anular pago' })).not.toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Ver ficha y pagos' })).toBeInTheDocument();
  });
});

describe('student ledger formatting', () => {
  it('labels a whole calendar month and otherwise a compact range', () => {
    expect(coveragePeriodLabel('2026-12-01', '2026-12-31')).toBe('Dic 2026');
    expect(coveragePeriodLabel('2028-02-01', '2028-02-29')).toBe('Feb 2028');
    expect(coveragePeriodLabel('2026-12-03', '2027-01-01')).toBe('03/12/2026 – 01/01/2027');
    expect(coveragePeriodLabel('2026-11-03', '2026-12-02')).toBe('03/11 – 02/12/2026');
    expect(coveragePeriodLabel('2026-12-01', '2026-12-30')).toBe('01/12 – 30/12/2026');
  });

  it('shows the payment day with its registration time', () => {
    expect(paymentDateTime('2026-12-19', '2026-12-19T13:15:00Z', '2026-12-19')).toBe('Hoy 10:15');
    expect(paymentDateTime('2026-12-18', '2026-12-18T13:15:00Z', '2026-12-19')).toBe('18/12 10:15');
    expect(paymentDateTime('2025-12-18', null, '2026-12-19')).toBe('18/12/2025');
  });
});
