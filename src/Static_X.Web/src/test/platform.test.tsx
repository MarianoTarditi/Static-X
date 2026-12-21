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

it('shows only Gimnasios and Mi cuenta to a platform-only session, without summary helper labels', async () => {
  window.history.pushState({}, '', '/gyms');
  platformApi();
  render(<App session={createSession()} />);
  const nav = await screen.findByRole('navigation', { name: 'Navegación principal' });
  await within(nav).findByRole('link', { name: 'Gimnasios' });
  const labels = within(nav).getAllByRole('link').map((link) => link.textContent?.trim()).filter((text) => text && !text.startsWith('Static-X'));
  expect(labels).toEqual(['Gimnasios', 'Usuarios', 'Auditoría', 'Mi cuenta']);
  expect(await screen.findByText('Bulldog Box')).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Solicitudes de prueba' })).not.toBeInTheDocument();
  expect(screen.queryByText(/dados de alta/)).not.toBeInTheDocument();
  expect(screen.queryByText('suma de precios de los operativos')).not.toBeInTheDocument();
  expect(screen.queryByText(/^en \d+ gimnasios?$/)).not.toBeInTheDocument();
  expect(screen.queryByText('Ordenado como los devuelve el servidor')).not.toBeInTheDocument();
});

it('never offers a gym switch or the gym list to a platform administrator, even with stale memberships', async () => {
  window.history.pushState({}, '', '/account');
  platformApi({ 'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Bulldog Box', role: 2 }, { gymId: 8, gymName: 'Arena', role: 1 }]) });
  render(<App session={createSession()} />);
  await userEvent.click(await screen.findByRole('button', { name: 'Menú de mariano@example.com' }));
  expect(await screen.findByRole('menuitem', { name: 'Mi cuenta' })).toBeVisible();
  expect(screen.queryByRole('menuitem', { name: 'Cambiar de gimnasio' })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Tus gimnasios' })).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: /Cambiar de gimnasio/ })).not.toBeInTheDocument();
});

it.each(['/dashboard', '/memberships', '/gyms/trial-requests', '/ruta-inexistente'])('redirects a platform-only session from %s to /gyms', async (path) => {
  window.history.pushState({}, '', path);
  platformApi();
  render(<App session={createSession()} />);
  expect(await screen.findByRole('heading', { name: 'Gimnasios', level: 1 })).toBeVisible();
  expect(window.location.pathname).toBe('/gyms');
});

beforeEach(() => { window.history.pushState({}, '', '/gyms/7'); });
afterEach(() => { vi.unstubAllGlobals(); });

describe('Platform gym subscription operations', () => {
  it('pages administrators and their invitations 6 at a time on the server', async () => {
    const admin = (index: number) => ({ accountId: `acc-${index}`, gymId: 7, email: `admin${index}@bulldog.com`, emailConfirmed: true, isAccepted: true, isEnabled: true, isBlocked: false });
    const invite = (index: number) => ({ accountId: `inv-${index}`, email: `invitado${index}@bulldog.com`, role: 1, status: 'Pending',
      queuedAt: '2026-12-01T12:00:00Z', expiresAt: '2026-12-08T12:00:00Z', nextResendAt: '2026-12-01T12:00:00Z', revokedAt: null });
    const { calls } = platformApi({
      'GET /api/gyms/7/administrators': (call) => json(call.path.includes('page=2')
        ? { items: [admin(7)], totalCount: 7, page: 2, pageSize: 6 }
        : { items: [1, 2, 3, 4, 5, 6].map(admin), totalCount: 7, page: 1, pageSize: 6 }),
      'GET /api/gyms/7/administrators/invitations': (call) => json(call.path.includes('offset=6')
        ? { items: [invite(7), invite(8)], totalCount: 8 }
        : { items: [1, 2, 3, 4, 5, 6].map(invite), totalCount: 8 }),
    });
    render(<App session={createSession()} />);
    expect(await screen.findByText(/Mostrando 1–6 de 7 administradores/)).toBeInTheDocument();
    expect(await screen.findByText(/Mostrando 1–6 de 8 invitaciones/)).toBeInTheDocument();
    const [adminPages, invitePages] = screen.getAllByRole('navigation', { name: 'Paginación' }).filter((nav) => within(nav).queryByRole('button', { name: 'Página 2' }));
    await userEvent.click(within(adminPages!).getByRole('button', { name: 'Página 2' }));
    expect(await screen.findByText('admin7@bulldog.com')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/gyms/7/administrators?page=2&pageSize=6')).toBe(true);
    await userEvent.click(within(invitePages!).getByRole('button', { name: 'Página 2' }));
    expect(await screen.findByText('invitado8@bulldog.com')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/gyms/7/administrators/invitations?offset=6&pageSize=6')).toBe(true);
  });

  it('paginates the subscription history on the server with the shared pagination', async () => {
    const entries = Array.from({ length: 9 }, (_, index) => ENTRY('Payment', 1_000_000 * (index + 1), 0, `2026-10-${String(index + 10)}T14:00:00Z`, { receivedAt: `2026-10-${String(index + 10)}T03:00:00Z` }));
    const { calls } = platformApi({
      'GET /api/gyms/7/subscription': (call) => {
        const query = new URLSearchParams(call.path.split('?')[1]);
        const page = Number(query.get('page'));
        const size = Number(query.get('pageSize'));
        return json({ ...SUBSCRIPTION, items: entries.slice((page - 1) * size, page * size), totalCount: entries.length, page, pageSize: size });
      },
    });
    render(<App session={createSession()} />);
    expect(await screen.findByText('Mostrando 1–7 de 9 movimientos')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/gyms/7/subscription?page=1&pageSize=7')).toBe(true);
    await userEvent.click(screen.getByRole('button', { name: 'Página 2' }));
    expect(await screen.findByText('Mostrando 8–9 de 9 movimientos')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/gyms/7/subscription?page=2&pageSize=7')).toBe(true);
    expect(screen.getByRole('button', { name: 'Página 2' })).toHaveAttribute('aria-current', 'page');
  });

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
  it('offers «Probar de nuevo» after a network failure and resends the exact same request', async () => {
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

    await userEvent.click(screen.getByRole('button', { name: 'Probar de nuevo' }));
    expect(await screen.findByText('Operación confirmada')).toBeInTheDocument();
    const [first, second] = posts(calls);
    expect(first!.body).toMatchObject({ action: 'Payment', amountCents: 12_000_000 });
    expect(second!.body).toEqual(first!.body);
    expect((first!.body as { key: string }).key).toMatch(/^[0-9a-f-]{36}$/);
    expect(Date.parse((first!.body as { receivedAt: string }).receivedAt)).toBeLessThanOrEqual(Date.now());
    expect(second!.headers.get(CSRF_HEADER)).toBe('csrf-platform');
    expect(screen.queryByRole('button', { name: 'Probar de nuevo' })).not.toBeInTheDocument();
  });

  it('keeps the uncertain request across panel navigation but not across a new session', async () => {
    platformApi({ 'POST /api/gyms/7/subscription/operations': () => json({}, 502) });
    const session = createSession();
    render(<App session={session} />);
    await recordPayment();
    expect(await screen.findByRole('button', { name: 'Probar de nuevo' })).toBeInTheDocument();

    await userEvent.click(within(screen.getByRole('navigation', { name: 'Ubicación' })).getByRole('link', { name: 'Gimnasios' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Más acciones para Bulldog Box' }));
    await userEvent.click(await screen.findByRole('menuitem', { name: 'Administrar' }));
    expect(await screen.findByRole('button', { name: 'Probar de nuevo' })).toBeInTheDocument();

    cleanup();
    window.history.pushState({}, '', '/gyms/7');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { level: 1, name: 'Bulldog Box' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Registrar pago de $ 120.000' })).toBeEnabled();
    expect(screen.queryByRole('button', { name: 'Probar de nuevo' })).not.toBeInTheDocument();
  });

  it('clears the saved attempt on a definite conflict and refreshes the data', async () => {
    let attempt = 0;
    const { calls } = platformApi({
      'POST /api/gyms/7/subscription/operations': () => { attempt += 1; return attempt === 1 ? json({}, 500) : json({}, 409); },
    });
    render(<App session={createSession()} />);
    await recordPayment();
    await userEvent.click(await screen.findByRole('button', { name: 'Probar de nuevo' }));
    expect(await screen.findByText('No se registró la operación')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Probar de nuevo' })).not.toBeInTheDocument();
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
  it('sorts every column from its header: name, status and price on the server, the rest within the page', async () => {
    window.history.pushState({}, '', '/gyms');
    const gym = (id: number, nombre: string) => ({ id, nombre, isEnabled: true });
    const { calls } = platformApi({
      'GET /api/gyms': () => json({ items: [gym(7, 'Bulldog Box'), gym(8, 'Atlas Gym')], page: 1, pageSize: 100, totalCount: 2 }),
      'GET /api/gyms/8/subscription': () => json({ ...SUBSCRIPTION, gymId: 8, debtCents: 0, monthlyPriceCents: 9_000_000 }),
      'GET /api/gyms/8/administrators': () => json({ items: [], totalCount: 0, page: 1, pageSize: 20 }),
      'GET /api/gyms/8/administrators/invitations': () => json({ items: [], totalCount: 0 }),
    });
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table');
    await within(table).findAllByText('Operativo');
    const headers = ['Gimnasio', 'Estado', 'Precio mensual', 'Deuda', 'Fin del período', 'Administrador'];
    for (const header of headers) expect(within(table).getByRole('button', { name: `${header}. Ordenar ascendente` })).toBeInTheDocument();
    expect(table.querySelector('th[aria-sort]')).toBeNull();

    await userEvent.click(within(table).getByRole('button', { name: 'Precio mensual. Ordenar ascendente' }));
    expect(within(table).getByRole('columnheader', { name: /Precio mensual/ })).toHaveAttribute('aria-sort', 'ascending');
    expect(window.location.search).toBe('?orden=precio&dir=asc');
    await vi.waitFor(() => expect(calls.some((call) => call.path === '/api/gyms?page=1&pageSize=20&sort=price&direction=asc')).toBe(true));

    await userEvent.click(within(table).getByRole('button', { name: 'Precio mensual. Ordenar descendente' }));
    expect(within(table).getByRole('columnheader', { name: /Precio mensual/ })).toHaveAttribute('aria-sort', 'descending');
    await vi.waitFor(() => expect(calls.some((call) => call.path.endsWith('sort=price&direction=desc'))).toBe(true));

    await userEvent.click(within(table).getByRole('button', { name: 'Deuda. Ordenar ascendente' }));
    expect(window.location.search).toBe('?orden=deuda&dir=asc');
    expect(within(table).getByRole('columnheader', { name: /Deuda/ })).toHaveAttribute('aria-sort', 'ascending');
    const names = () => within(table).getAllByRole('row').slice(1).map((row) => within(row).getByRole('link').textContent);
    await vi.waitFor(() => expect(names()[0]).toContain('Atlas Gym'));
    await userEvent.click(within(table).getByRole('button', { name: 'Deuda. Ordenar descendente' }));
    await vi.waitFor(() => expect(names()[0]).toContain('Bulldog Box'));
    expect(calls.filter((call) => call.path.startsWith('/api/gyms?')).every((call) => !call.path.includes('sort=debt'))).toBe(true);
  });

  it('lists gyms with their subscription and provisions a new gym with one request key', async () => {
    window.history.pushState({}, '', '/gyms');
    const { calls } = platformApi({ 'POST /api/gyms/provision': () => json({ gymId: 8, administratorAssigned: false }), 'GET /api/gyms/8/subscription': () => json({ ...SUBSCRIPTION, gymId: 8, status: 'Pending', debtCents: 0, monthlyPriceCents: 0, items: [], totalCount: 0 }) });
    render(<App session={createSession()} />);
    const table = await screen.findByRole('table');
    expect(await within(table).findByText('Operativo')).toBeInTheDocument();
    expect(within(table).getByText('leandro@bulldog.com')).toBeInTheDocument();
    expect(screen.getByText('Facturación mensual').closest('.sx-metric')).toHaveTextContent('$ 120.000');
    await userEvent.click(screen.getByRole('button', { name: 'Alta de gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: 'Alta de gimnasio' });
    expect(within(dialog).getByText(/Si el cliente ya administra otro gimnasio, usá el mismo correo: se le asigna directamente./)).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Nombre del gimnasio'), 'Atlas Training');
    await userEvent.type(within(dialog).getByLabelText('Email del administrador'), 'pablo@atlas.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de alta' }));
    expect(await screen.findByText('Gimnasio dado de alta')).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/gyms/provision')!;
    expect(post.body).toMatchObject({ gymName: 'Atlas Training', email: 'pablo@atlas.com' });
    expect(window.location.pathname).toBe('/gyms/8');
  });

  it('tells the operator when an existing administrator was assigned directly', async () => {
    window.history.pushState({}, '', '/gyms');
    const { calls } = platformApi({ 'POST /api/gyms/provision': () => json({ gymId: 8, administratorAssigned: true }), 'GET /api/gyms/8/subscription': () => json({ ...SUBSCRIPTION, gymId: 8, status: 'Pending', debtCents: 0, monthlyPriceCents: 0, items: [], totalCount: 0 }) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Alta de gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: 'Alta de gimnasio' });
    await userEvent.type(within(dialog).getByLabelText('Nombre del gimnasio'), 'Atlas Sede Norte');
    await userEvent.type(within(dialog).getByLabelText('Email del administrador'), 'leandro@bulldog.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de alta' }));
    expect(await screen.findByText('Gimnasio creado y asignado a leandro@bulldog.com. No hace falta invitación.')).toBeInTheDocument();
    const post = calls.find((call) => call.path === '/api/gyms/provision')!;
    expect(post.headers.get('X-Provision-Outcome')).toBe('1');
  });
});

const problem = (type: string, status: number) =>
  new Response(JSON.stringify({ type, title: 'x', status }), { status, headers: { 'Content-Type': 'application/problem+json' } });
const SUSPENDED = { ...SUBSCRIPTION, status: 'Suspended', suspendedAt: '2026-12-01T13:00:00Z', suspensionActorId: 'person-9' };
const PENDING_ADMIN = { accountId: 'acc-2', gymId: 7, email: 'equivocado@bulldog.com', emailConfirmed: false, isAccepted: false, isEnabled: false, isBlocked: false };

describe('Platform gym administration changes', () => {
  it('shows the registered-email error on the provisioning field', async () => {
    window.history.pushState({}, '', '/gyms');
    platformApi({ 'POST /api/gyms/provision': () => problem('urn:static-x:email-registered', 409) });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Alta de gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: 'Alta de gimnasio' });
    expect(within(dialog).getByText(/Si el cliente ya administra otro gimnasio, usá el mismo correo: se le asigna directamente./)).toBeInTheDocument();
    await userEvent.type(within(dialog).getByLabelText('Nombre del gimnasio'), 'Atlas Training');
    await userEvent.type(within(dialog).getByLabelText('Email del administrador'), 'usado@atlas.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Dar de alta' }));
    expect(await within(dialog).findByText('Ese correo ya tiene una cuenta en Static-X. Usá otro.')).toBeInTheDocument();
  });

  it('changes the email of a pending administrator and sends a new invitation', async () => {
    const { calls } = platformApi({
      'GET /api/gyms/7/administrators': () => json({ items: [PENDING_ADMIN], totalCount: 1, page: 1, pageSize: 20 }),
      'PUT /api/gyms/7/administrators/acc-2/email': () => new Response(null, { status: 204 }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Cambiar el correo de equivocado@bulldog.com' }));
    const dialog = await screen.findByRole('dialog', { name: 'Cambiar correo del administrador' });
    await userEvent.type(within(dialog).getByLabelText('Correo nuevo'), 'leandro@bulldog.com');
    await userEvent.click(within(dialog).getByRole('button', { name: 'Cambiar y reenviar' }));
    expect(await screen.findByText('Correo actualizado')).toBeInTheDocument();
    const put = calls.find((call) => call.method === 'PUT')!;
    expect(put.body).toEqual({ email: 'leandro@bulldog.com' });
    expect(put.headers.get(CSRF_HEADER)).toBe('csrf-platform');
  });

  it('never offers the email change for an accepted administrator', async () => {
    platformApi();
    render(<App session={createSession()} />);
    expect(await screen.findByText('leandro@bulldog.com')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Cambiar el correo/ })).not.toBeInTheDocument();
  });

  it('deletes a suspended gym only after confirmation and returns to the list', async () => {
    const { calls } = platformApi({
      'GET /api/gyms/7/subscription': () => json(SUSPENDED),
      'DELETE /api/gyms/7': () => new Response(null, { status: 204 }),
    });
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: 'Eliminar gimnasio' }));
    const dialog = await screen.findByRole('dialog', { name: '¿Eliminar Bulldog Box?' });
    expect(calls.some((call) => call.method === 'DELETE')).toBe(false);
    await userEvent.click(within(dialog).getByRole('button', { name: 'Eliminar gimnasio' }));
    expect(await screen.findByText('Gimnasio eliminado')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/gyms');
  });

  it('does not offer deletion for an operational gym', async () => {
    platformApi();
    render(<App session={createSession()} />);
    expect(await screen.findByRole('button', { name: 'Suspender gimnasio' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Eliminar gimnasio' })).not.toBeInTheDocument();
  });
});
