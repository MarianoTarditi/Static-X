import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { CSRF_HEADER } from '@/lib/http';
import { json, mockApi, type RecordedCall } from './api-mock';

const PLATFORM = { id: 'person-9', gymId: null, email: 'mariano@example.com', role: 4, isPlatformAdministrator: true, membershipRevision: null };
const ENTRY = (kind: string, amountCents: number, debtCents: number, recordedAt: string, extra: object = {}) => ({
  id: crypto.randomUUID(), kind, amountCents, debtCents, periodSequence: null, recordedAt, periodStart: null, periodEnd: null, receivedAt: null, actorId: 'person-9', ...extra,
});
const SUBSCRIPTION = {
  gymId: 7, status: 'Operational', monthlyPriceCents: 12_000_000, debtCents: 12_000_000, effectivePeriodEnd: '2026-12-09T13:00:00Z',
  items: [
    ENTRY('Charge', 12_000_000, 12_000_000, '2026-11-09T13:00:00Z', { periodSequence: 2, periodStart: '2026-11-09T13:00:00Z', periodEnd: '2026-12-09T13:00:00Z' }),
    ENTRY('Payment', 9_500_000, 0, '2026-10-12T14:02:00Z', { receivedAt: '2026-10-12T03:00:00Z' }),
  ],
  totalCount: 2, page: 1, pageSize: 20,
};
const RECEIPT = ENTRY('Payment', 12_000_000, 0, '2026-12-03T15:00:00Z');

function platformApi(extra: Record<string, (call: RecordedCall) => Response | Promise<Response>> = {}) {
  return mockApi({
    'GET /api/account/me': () => json(PLATFORM),
    'GET /api/account/csrf': () => json({ token: 'csrf-platform' }),
    'GET /api/account/memberships': () => json([]),
    'GET /api/gyms': () => json({ items: [{ id: 7, nombre: 'Bulldog Box', isEnabled: true }], page: 1, pageSize: 100, totalCount: 1 }),
    'GET /api/gyms/7/subscription': () => json(SUBSCRIPTION),
    'GET /api/gyms/7/administrators': () => json({ items: [{ accountId: 'acc-1', gymId: 7, email: 'LEANDRO@BULLDOG.COM', emailConfirmed: true, isAccepted: true, isEnabled: true, isBlocked: false }], totalCount: 1, page: 1, pageSize: 20 }),
    'GET /api/gyms/7/administrators/invitations': () => json({ items: [], totalCount: 0 }),
    ...extra,
  });
}

async function recordPayment() {
  const amount = await screen.findByLabelText('Importe (ARS)');
  await userEvent.clear(amount);
  await userEvent.type(amount, '120.000');
  await userEvent.click(screen.getByRole('button', { name: 'Registrar pago de $ 120.000' }));
}

const posts = (calls: RecordedCall[]) => calls.filter((call) => call.method === 'POST' && call.path === '/api/gyms/7/subscription/operations');

it('accepts a public trial request through the protected form', async () => {
  window.history.pushState({}, '', '/solicitar-prueba');
  const { calls } = platformApi({
    'GET /api/account/me': () => json({}, 401),
    'POST /api/trial-requests': () => new Response(null, { status: 204 }),
  });
  render(<App session={createSession()} />);
  await userEvent.type(screen.getByLabelText('Nombre del gimnasio'), 'Arena Norte');
  await userEvent.type(screen.getByLabelText('WhatsApp'), '+54 9 11 5555-0100');
  await userEvent.click(screen.getByRole('button', { name: 'Enviar solicitud' }));
  expect(await screen.findByText(/Recibimos su solicitud/)).toBeVisible();
  const submission = calls.find((call) => call.method === 'POST' && call.path === '/api/trial-requests');
  expect(submission?.body).toMatchObject({ key: expect.any(String), gymName: 'Arena Norte', whatsApp: '+54 9 11 5555-0100' });
  expect(submission?.headers.get(CSRF_HEADER)).toBe('csrf-platform');
});

it('opens private trial requests from the gym list and loads the next page', async () => {
  window.history.pushState({}, '', '/gyms');
  const { calls } = platformApi({
    'GET /api/trial-requests': (call) => {
      const next = call.path.includes('page=2');
      return json({ page: next ? 2 : 1, pageSize: 20, totalCount: 21, items: [{ id: next ? 'second' : 'first',
        gymName: next ? 'Arena Sur' : 'Arena Norte', whatsApp: '+5491155550100', createdAt: '2026-12-04T12:00:00Z' }] });
    },
  });
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('link', { name: 'Solicitudes de prueba' }));
  expect(await screen.findByText('Arena Norte')).toBeVisible();
  await userEvent.click(screen.getByRole('button', { name: 'Página siguiente' }));
  expect(await screen.findByText('Arena Sur')).toBeVisible();
  expect(calls.some((call) => call.path === '/api/trial-requests?page=2&pageSize=20')).toBe(true);
});

beforeEach(() => { window.history.pushState({}, '', '/gyms/7'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('Platform gym subscription operations', () => {
  it('refreshes the server enablement preview and starts billing only after confirmation', async () => {
    let reads = 0;
    const { calls } = platformApi({
      'GET /api/gyms/7/subscription': () => json({ ...SUBSCRIPTION, status: 'Pending', debtCents: 0, items: [], totalCount: 0,
        effectivePeriodEnd: null, hasAdmittedAdministrator: true, monthlyPriceCents: ++reads === 1 ? 12_000_000 : 14_000_000,
        estimatedInitialPeriodStart: '2028-01-31T23:30:00Z', estimatedInitialPeriodEnd: '2028-02-29T23:30:00Z' }),
      'GET /api/gyms/7/administrators': () => json({ items: [], totalCount: 21, page: 1, pageSize: 20 }),
      'POST /api/gyms/7/subscription/operations': () => json(ENTRY('Enable', 0, 14_000_000, '2028-01-31T23:30:00Z')),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Habilitar gimnasio' }));
    const dialog = within(await screen.findByRole('dialog', { name: '¿Habilitar Bulldog Box?' }));
    expect(await dialog.findByText('$ 140.000')).toBeVisible();
    expect(dialog.getByText(/29\/2\/28.*20:30/)).toBeVisible();
    expect(posts(calls)).toHaveLength(0);
    await userEvent.click(dialog.getByRole('button', { name: 'Habilitar e iniciar cobro' }));
    expect(posts(calls)[0]?.body).toMatchObject({ action: 'Enable', amountCents: 0 });
  });
  it('offers "Reintentar la operación" after a network failure and resends the exact same request', async () => {
    let attempt = 0;
    const { calls } = platformApi({
      'POST /api/gyms/7/subscription/operations': () => { attempt += 1; if (attempt === 1) throw new TypeError('Failed to fetch'); return json(RECEIPT); },
    });
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Bulldog Box' })).toBeInTheDocument();
    await recordPayment();

    expect(await screen.findByText(/No sabemos si se registró: pago de \$ 120\.000/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Registrar pago de $ 120.000' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Suspender gimnasio' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Guardar precio' })).toBeDisabled();

    await userEvent.click(screen.getByRole('button', { name: 'Reintentar la operación' }));
    expect(await screen.findByText('Operación confirmada')).toBeInTheDocument();
    const [first, second] = posts(calls);
    expect(first!.body).toMatchObject({ action: 'Payment', amountCents: 12_000_000 });
    expect(second!.body).toEqual(first!.body);
    expect((first!.body as { key: string }).key).toMatch(/^[0-9a-f-]{36}$/);
    expect(Date.parse((first!.body as { receivedAt: string }).receivedAt)).toBeLessThanOrEqual(Date.now());
    expect(second!.headers.get(CSRF_HEADER)).toBe('csrf-platform');
    expect(screen.queryByRole('button', { name: 'Reintentar la operación' })).not.toBeInTheDocument();
  });

  it('keeps the uncertain request across panel navigation but not across a new session', async () => {
    platformApi({ 'POST /api/gyms/7/subscription/operations': () => json({}, 502) });
    const session = createSession();
    render(<App session={session} />);
    await recordPayment();
    expect(await screen.findByRole('button', { name: 'Reintentar la operación' })).toBeInTheDocument();

    await userEvent.click(within(screen.getByRole('navigation', { name: 'Ubicación' })).getByRole('link', { name: 'Gimnasios' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para Bulldog Box' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Administrar' }));
    expect(await screen.findByRole('button', { name: 'Reintentar la operación' })).toBeInTheDocument();

    cleanup();
    window.history.pushState({}, '', '/gyms/7');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Bulldog Box' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Registrar pago de $ 120.000' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Reintentar la operación' })).not.toBeInTheDocument();
  });

  it('clears the saved attempt on a definite conflict and refreshes the data', async () => {
    let attempt = 0;
    const { calls } = platformApi({
      'POST /api/gyms/7/subscription/operations': () => { attempt += 1; return attempt === 1 ? json({}, 500) : json({}, 409); },
    });
    render(<App session={createSession()} />);
    await recordPayment();
    await userEvent.click(await screen.findByRole('button', { name: 'Reintentar la operación' }));
    expect(await screen.findByText('No se registró la operación')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Reintentar la operación' })).not.toBeInTheDocument();
    expect(posts(calls)).toHaveLength(2);
    expect(calls.filter((call) => call.path.startsWith('/api/gyms/7/subscription?')).length).toBeGreaterThan(1);
  });

  it('suspends only after confirmation, with a lifecycle body', async () => {
    const { calls } = platformApi({ 'POST /api/gyms/7/subscription/operations': () => json(ENTRY('Suspend', 0, 12_000_000, '2026-12-03T15:00:00Z')) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Suspender gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Suspender Bulldog Box?' });
    expect(within(dialog).getByText(/se mantiene/)).toBeInTheDocument();
    expect(posts(calls)).toHaveLength(0);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Suspender gimnasio' }));
    expect(await screen.findByText('Gimnasio suspendido')).toBeInTheDocument();
    const body = posts(calls)[0]!.body as Record<string, unknown>;
    expect(body).toMatchObject({ action: 'Suspend', amountCents: 0 });
    expect(body).not.toHaveProperty('receivedAt');
  });

  it('rejects a payment above the debt before sending it', async () => {
    const { calls } = platformApi();
    render(<App session={createSession()} />);
    const amount = await screen.findByLabelText('Importe (ARS)');
    await userEvent.clear(amount);
    await userEvent.type(amount, '150.000');
    await userEvent.click(screen.getByRole('button', { name: 'Registrar pago de $ 150.000' }));
    expect(screen.getByText('No puede superar la deuda de $ 120.000.')).toBeInTheDocument();
    expect(posts(calls)).toHaveLength(0);
  });
});

describe('PlatformGymsScreen', () => {
  it('lists gyms with their subscription and provisions a new gym with one request key', async () => {
    window.history.pushState({}, '', '/gyms');
    const { calls } = platformApi({ 'POST /api/gyms/provision': () => json(8) , 'GET /api/gyms/8/subscription': () => json({ ...SUBSCRIPTION, gymId: 8, status: 'Pending', debtCents: 0, monthlyPriceCents: 0, items: [], totalCount: 0 }) });
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table');
    expect(await within(table).findByText('Operativo')).toBeInTheDocument();
    expect(within(table).getByText('leandro@bulldog.com')).toBeInTheDocument();
    expect(screen.getByText('Facturación mensual').closest('.sx-metric')).toHaveTextContent('$ 120.000');
    await userEvent.click(screen.getByRole('button', { name: 'Alta de gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: 'Alta de gimnasio' });
    await userEvent.type(within(dialog).getByLabelText('Nombre del gimnasio'), 'Atlas Training');
    await userEvent.type(within(dialog).getByLabelText('Email del administrador'), 'pablo@atlas.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de alta' }));
    expect(await screen.findByText('Gimnasio dado de alta')).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/gyms/provision')!;
    expect(post.body).toMatchObject({ gymName: 'Atlas Training', email: 'pablo@atlas.com' });
    expect(window.location.pathname).toBe('/gyms/8');
  });
});
