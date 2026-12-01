import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { createSession } from '@/auth/session';
import { MAX_CENTS, parseCents, parsePage, parseGym, parseAdministrator, parseSubscription, pendingOperation } from '@/lib/gyms';

const platform = { id: 'operator', email: 'operator@example.test', gymId: null, role: 4, membershipRevision: null, isPlatformAdministrator: true };
const entry = { id: '194e4cc1-4bce-4d6a-ab21-2977b32a9167', kind: 'Charge', amountCents: 10000, debtCents: 10000, periodSequence: 1, recordedAt: '2026-01-01T12:00:00Z', periodStart: '2026-01-01T12:00:00Z', periodEnd: '2026-02-01T12:00:00Z', receivedAt: null, actorId: 'operator' };
const subscription = { gymId: 7, status: 'Operational', monthlyPriceCents: 10000, debtCents: 12345, effectivePeriodEnd: '2026-02-01T12:00:00Z', items: [entry], page: 1, pageSize: 20, totalCount: 21 };
const gym = { id: 7, nombre: 'North Studio', isEnabled: false };
const admin = { accountId: 'admin', gymId: 7, email: 'admin@example.test', emailConfirmed: true, isAccepted: true, isEnabled: true, isBlocked: false };
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
const page = (items: unknown[], totalCount = items.length, number = 1) => ({ items, page: number, pageSize: 20, totalCount });
afterEach(() => vi.unstubAllGlobals());

function mount(options: { status?: string; mixed?: boolean; handler?: (url: string, init: RequestInit) => Response | Promise<Response> | undefined } = {}) {
  const fetcher = vi.fn<(url: string, init: RequestInit) => Promise<Response>>(async (url, init) => {
    const custom = options.handler?.(url, init);
    if (custom !== undefined) return custom;
    if (url.endsWith('/csrf')) return json({ token: 'operator-token' });
    if (url.endsWith('/me')) return json(options.mixed ? { ...platform, gymId: 8, role: 3, membershipRevision: entry.id } : platform);
    if (url.endsWith('/memberships')) return json([]);
    if (url.startsWith('/api/gyms?')) return json(page([gym], 21, Number(new URL(url, 'https://test').searchParams.get('page'))));
    if (url.includes('/administrators?')) return json(page([admin], 21, Number(new URL(url, 'https://test').searchParams.get('page'))));
    if (url.includes('/subscription?')) return json({ ...subscription, status: options.status ?? subscription.status, page: Number(new URL(url, 'https://test').searchParams.get('page')) });
    if (url.endsWith('/operations')) return json(entry);
    throw new Error(`Unexpected request ${url}`);
  });
  vi.stubGlobal('fetch', fetcher);
  const session = createSession();
  render(<MemoryRouter><App session={session} /></MemoryRouter>);
  return { fetcher, session };
}

async function detail() {
  fireEvent.click(await screen.findByRole('button', { name: 'Manage North Studio' }));
  await screen.findByLabelText('Monthly price (ARS)');
}

describe('exact ARS and real response contracts', () => {
  it('accepts the persisted zero based first charge sequence', () => {
    expect(parseSubscription({ ...subscription, items: [{ ...entry, periodSequence: 0 }] }).items[0].periodSequence).toBe(0);
  });
  it.each([['0.01', 1], ['0.29', 29], ['1.1', 110], ['123.45', 12345], ['10000000000.00', MAX_CENTS]])('parses exact cents %s without floating multiplication', (value, expected) => expect(parseCents(value)).toBe(expected));
  it.each(['0', '-1', '0.001', '1.234', '1e2', '1,00', 'Infinity', '10000000000.01', ''])('rejects invalid or out of bounds cents %s', (value) => expect(() => parseCents(value)).toThrow());
  it('accepts only real page name flags status and safe administrator fields', () => {
    expect(parsePage(page([gym]), parseGym).items[0]).toEqual(gym);
    expect(parseAdministrator({ ...admin, passwordHash: 'secret' })).toEqual(admin);
    expect(parseSubscription(subscription).debtCents).toBe(12345);
    expect(() => parseGym({ ...gym, nombre: undefined, name: 'wrong' })).toThrow();
    expect(() => parseSubscription({ ...subscription, status: 'Active' })).toThrow();
    expect(() => parsePage({ ...page([]), pageSize: 101 }, parseGym)).toThrow();
  });
});

describe('private platform subscription panel', () => {
  it.each(['missing-price', 'pending-admin'])('blocks first enablement with %s prerequisites', async (scenario) => {
    mount({ status: 'Pending', handler: (url) => {
      if (url.includes('/subscription?')) return json({ ...subscription, status: 'Pending', monthlyPriceCents: scenario === 'missing-price' ? 0 : 10000 });
      if (url.includes('/administrators?')) return json(page([{ ...admin, isAccepted: scenario !== 'pending-admin' }]));
    } });
    await detail(); await screen.findByText('admin@example.test');
    expect(screen.getByRole('button', { name: 'Enable gym' })).toBeDisabled();
  });

  it('shows unconfirmed pending blocked administrators without exposing credential fields', async () => {
    mount({ handler: (url) => url.includes('/administrators?') ? json(page([{ ...admin, emailConfirmed: false, isAccepted: false, isEnabled: false, isBlocked: true, passwordHash: 'credential-secret' }])) : undefined });
    await detail();
    expect(await screen.findByText('Unconfirmed')).toBeVisible();
    expect(screen.getByText('Pending acceptance')).toBeVisible();
    expect(screen.getByText('Disabled')).toBeVisible();
    expect(screen.getByText('Blocked')).toBeVisible();
    expect(screen.queryByText('credential-secret')).not.toBeInTheDocument();
  });

  it('accepts payment exactly equal to debt and disables payments for zero debt', async () => {
    let paid = false;
    const { fetcher } = mount({ handler: (url) => {
      if (url.endsWith('/operations')) { paid = true; return json({ ...entry, kind: 'Payment', debtCents: 0 }); }
      if (url.includes('/subscription?') && paid) return json({ ...subscription, debtCents: 0 });
    } }); await detail();
    fireEvent.change(screen.getByLabelText('Payment amount (ARS)'), { target: { value: '123.45' } });
    fireEvent.change(screen.getByLabelText('Received date'), { target: { value: '2026-01-01T10:00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record payment' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Record payment' })).toBeDisabled());
    expect(JSON.parse(String(fetcher.mock.calls.find(([url]) => url.endsWith('/operations'))![1].body)).amountCents).toBe(12345);
  });

  it.each([400, 403, 404, 500])('handles operation failure %s without leaked details or automatic resend', async (status) => {
    const { fetcher } = mount({ handler: (url) => url.endsWith('/operations') ? json({ detail: 'private-secret' }, status) : undefined }); await detail();
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '1.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    await screen.findByRole('alert');
    expect(screen.queryByText('private-secret')).not.toBeInTheDocument();
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(1);
    expect(screen.queryByRole('button', { name: 'Retry exact operation' }) !== null).toBe(status === 500);
  });

  it('gates expired platform mutation authority without retaining private cache', async () => {
    const { session } = mount({ handler: (url) => url.endsWith('/operations') ? json({}, 401) : undefined }); await detail();
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '1.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('session must be confirmed');
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(screen.queryByText('admin@example.test')).not.toBeInTheDocument();
  });
  it('allows mixed platform Student panel without granting tenant staff navigation', async () => {
    const { fetcher } = mount({ mixed: true });
    await screen.findByRole('heading', { name: 'Gyms' });
    expect(screen.getByRole('link', { name: /Gyms/ })).toBeVisible();
    expect(screen.queryByRole('link', { name: /Students/ })).not.toBeInTheDocument();
    await detail();
    expect(await screen.findByText('admin@example.test')).toBeVisible();
    expect(fetcher.mock.calls.some(([url]) => url.startsWith('/api/students'))).toBe(false);
  });

  it.each(['Pending', 'Operational', 'Suspended'])('derives list status %s from subscription not gym enablement', async (status) => {
    mount({ status });
    expect(await screen.findByText(status)).toBeVisible();
  });

  it('paginates gyms administrators and persisted history while displaying authoritative debt', async () => {
    const { fetcher } = mount();
    await screen.findByRole('button', { name: 'Manage North Studio' });
    fireEvent.click(screen.getByRole('button', { name: 'Next gyms page' }));
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url === '/api/gyms?page=2&pageSize=20')).toBe(true));
    await detail();
    expect(screen.getByText('ARS 123.45')).toBeVisible();
    expect(await screen.findByText('Confirmed')).toBeVisible();
    expect(screen.getByText('Accepted')).toBeVisible();
    expect(screen.getByText('Not blocked')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: 'Next history page' }));
    fireEvent.click(screen.getByRole('button', { name: 'Next administrators page' }));
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.includes('/subscription?page=2'))).toBe(true));
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.includes('/administrators?page=2'))).toBe(true));
    expect(await screen.findByText(entry.id)).toBeVisible();
    expect(screen.getByText('ARS 123.45')).toBeVisible();
  });

  it('sends exact monthly price with a fresh UUID current CSRF and no actor', async () => {
    const { fetcher } = mount(); await detail();
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '0.29' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    expect(await screen.findByRole('status')).toHaveTextContent(`Price recorded. Receipt ${entry.id}`);
    const [, init] = fetcher.mock.calls.find(([url]) => url.endsWith('/operations'))!;
    expect(JSON.parse(String(init.body))).toEqual({ action: 'Price', amountCents: 29, key: expect.stringMatching(/^[0-9a-f-]{36}$/) });
    expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('operator-token');
    expect(init).toMatchObject({ credentials: 'same-origin', cache: 'no-store', redirect: 'error' });
  });

  it('uses different request keys for separately intended operations', async () => {
    const { fetcher } = mount(); await detail();
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '1.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    await screen.findByRole('status');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Save monthly price' })).toBeEnabled());
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '2.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    await waitFor(() => expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(2));
    const requests = fetcher.mock.calls.filter(([url]) => url.endsWith('/operations')).map(([, init]) => JSON.parse(String(init.body)) as { key: string; amountCents: number });
    expect(requests[0].key).not.toBe(requests[1].key);
    expect(requests.map((request) => request.amountCents)).toEqual([100, 200]);
  });

  it('rejects overpayment and future receipt dates then records bounded exact partial payment', async () => {
    const { fetcher } = mount(); await detail();
    fireEvent.change(screen.getByLabelText('Payment amount (ARS)'), { target: { value: '123.46' } });
    fireEvent.change(screen.getByLabelText('Received date'), { target: { value: '2026-01-01T10:00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record payment' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('cannot exceed');
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(0);
    fireEvent.change(screen.getByLabelText('Payment amount (ARS)'), { target: { value: '0.29' } });
    fireEvent.change(screen.getByLabelText('Received date'), { target: { value: '2099-01-01T10:00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record payment' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('not in the future');
    fireEvent.change(screen.getByLabelText('Received date'), { target: { value: '2026-01-01T10:00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Record payment' }));
    expect(await screen.findByRole('status')).toHaveTextContent('Payment recorded');
    expect(JSON.parse(String(fetcher.mock.calls.find(([url]) => url.endsWith('/operations'))![1].body))).toMatchObject({ action: 'Payment', amountCents: 29, receivedAt: new Date('2026-01-01T10:00').toISOString() });
  });

  it.each([['Pending', 'Enable'], ['Operational', 'Suspend'], ['Suspended', 'Resume']])('requires explicit confirmation for manual %s %s', async (status, action) => {
    const { fetcher } = mount({ status }); await detail();
    await screen.findByText('admin@example.test');
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(0);
    fireEvent.click(screen.getByRole('button', { name: `${action} gym` }));
    expect(screen.getByRole('group', { name: `Confirm ${action}` })).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(0);
    fireEvent.click(screen.getByRole('button', { name: `${action} gym` }));
    fireEvent.click(screen.getByRole('button', { name: `Confirm ${action.toLowerCase()}` }));
    expect(await screen.findByRole('status')).toHaveTextContent(`${action} recorded`);
    expect(JSON.parse(String(fetcher.mock.calls.find(([url]) => url.endsWith('/operations'))![1].body))).toMatchObject({ action, amountCents: 0 });
  });

  it.each(['Price', 'Payment', 'Enable', 'Suspend', 'Resume'])('retains exact idempotent body for explicit %s retry without automatic resend', async (action) => {
    let fail = true;
    const { fetcher, session } = mount({ status: action === 'Enable' ? 'Pending' : action === 'Resume' ? 'Suspended' : 'Operational', handler: (url) => {
      if (url.endsWith('/operations') && fail) return Promise.reject(new TypeError('network secret'));
    } }); await detail();
    if (action === 'Price' || action === 'Payment') {
      fireEvent.change(screen.getByLabelText(action === 'Price' ? 'Monthly price (ARS)' : 'Payment amount (ARS)'), { target: { value: '12.34' } });
      if (action === 'Payment') fireEvent.change(screen.getByLabelText('Received date'), { target: { value: '2026-01-01T10:00' } });
      fireEvent.click(screen.getByRole('button', { name: action === 'Price' ? 'Save monthly price' : 'Record payment' }));
    } else {
      await screen.findByText('admin@example.test');
      fireEvent.click(screen.getByRole('button', { name: `${action} gym` }));
      fireEvent.click(screen.getByRole('button', { name: `Confirm ${action.toLowerCase()}` }));
    }
    expect(await screen.findByRole('alert')).toHaveTextContent('outcome is uncertain');
    expect(screen.getByRole('button', { name: 'Save monthly price' })).toBeDisabled();
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'))).toHaveLength(1);
    expect(pendingOperation(session, 7)).toMatchObject({ action, amountCents: action === 'Price' || action === 'Payment' ? 1234 : 0 });
    fireEvent.click(screen.getByRole('button', { name: 'Back to gyms' })); await detail();
    fail = false;
    fireEvent.click(screen.getByRole('button', { name: 'Retry exact operation' }));
    expect(await screen.findByRole('status')).toHaveTextContent(`${action} recorded`);
    const requests = fetcher.mock.calls.filter(([url]) => url.endsWith('/operations'));
    expect(requests).toHaveLength(2); expect(requests[0][1].body).toBe(requests[1][1].body);
    expect(pendingOperation(session, 7)).toBeNull();
  });

  it('refreshes subscription on conflict and never displays backend error secrets', async () => {
    const { fetcher } = mount({ handler: (url) => url.endsWith('/operations') ? json({ detail: 'SQL secret' }, 409) : undefined }); await detail();
    const before = fetcher.mock.calls.filter(([url]) => url.includes('/subscription?')).length;
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '1.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('conflicts with current state');
    await waitFor(() => expect(fetcher.mock.calls.filter(([url]) => url.includes('/subscription?')).length).toBeGreaterThan(before));
    expect(screen.queryByText('SQL secret')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Retry exact operation' })).not.toBeInTheDocument();
  });

  it('disables controls in flight and ignores a late platform mutation after switching context', async () => {
    let resolve!: (value: Response) => void;
    const { session, fetcher } = mount({ handler: (url) => {
      if (url.endsWith('/operations')) return new Promise((done) => { resolve = done; });
      if (url.endsWith('/select')) return json({ ...platform, gymId: 8, role: 3, membershipRevision: entry.id });
    } }); await detail();
    fireEvent.change(screen.getByLabelText('Monthly price (ARS)'), { target: { value: '1.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save monthly price' }));
    expect(screen.getByRole('button', { name: 'Save monthly price' })).toBeDisabled();
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.endsWith('/operations'))).toBe(true));
    await act(async () => { await session.selectMembership(8); });
    await act(async () => { resolve(json(entry)); });
    expect(screen.queryByText(/Price recorded/)).not.toBeInTheDocument();
    expect(pendingOperation(session, 7)).toBeNull();
  });

  it('revalidates the session after suspension revokes its own selected gym', async () => {
    let suspended = false;
    const { session } = mount({ handler: (url) => {
      if (url.endsWith('/me')) return json(suspended ? {} : { ...platform, gymId: 7, role: 3, membershipRevision: entry.id }, suspended ? 401 : 200);
      if (url.endsWith('/operations')) { suspended = true; return json(entry); }
    } }); await detail();
    fireEvent.click(screen.getByRole('button', { name: 'Suspend gym' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirm suspend' }));
    expect(await screen.findByLabelText('Password')).toBeVisible();
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
  });

  it('shows empty gyms and safe read failure with explicit retry', async () => {
    let fail = true;
    mount({ handler: (url) => url.startsWith('/api/gyms?') ? fail ? json({ detail: 'secret' }, 500) : json(page([])) : undefined });
    expect(await screen.findByRole('alert')).toHaveTextContent('Unable to load gyms');
    fail = false;
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    expect(await screen.findByText('No gyms found')).toBeVisible();
  });
});
