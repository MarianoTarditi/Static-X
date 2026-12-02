import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { createSession, parseAccount, isStaff } from '@/auth/session';
import { parseMemberships } from '@/lib/memberships';

const revision = '194e4cc1-4bce-4d6a-ab21-2977b32a9167';
const person = { id: 'person', email: 'person@example.test', gymId: null, role: null, membershipRevision: null, isPlatformAdministrator: false };
const selected = { ...person, gymId: 7, role: 2, membershipRevision: revision };
const memberships = [{ gymId: 7, gymName: 'North Studio', role: 2 }, { gymId: 8, gymName: 'South Studio', role: 3 }];
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
afterEach(() => vi.unstubAllGlobals());

function mount(handler: (url: string, init: RequestInit) => Response | Promise<Response>, route = '/') {
  const fetcher = vi.fn(async (url: string, init: RequestInit = {}) => url.endsWith('/csrf') ? json({ token: 'csrf' }) : handler(url, init));
  vi.stubGlobal('fetch', fetcher);
  const session = createSession();
  render(<MemoryRouter initialEntries={[route]}><App session={session} /></MemoryRouter>);
  return { session, fetcher };
}

describe('unified identity contract', () => {
  it.each(['zero', 'one', 'many'])('logs in with %s available memberships using server selection only', async (count) => {
    const { fetcher } = mount((url) => {
      if (url.endsWith('/me')) return json({}, 401);
      if (url.endsWith('/login')) return json(count === 'one' ? { ...selected, role: 3 } : person);
      return json(count === 'zero' ? [] : count === 'one' ? [memberships[0]] : memberships);
    });
    fireEvent.change(await screen.findByLabelText('Correo electrónico'), { target: { value: person.email } });
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'secret' } });
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    if (count === 'zero') expect(await screen.findByText('No hay membresías de gimnasio disponibles.')).toBeVisible();
    if (count === 'one') expect(await screen.findByRole('heading', { name: 'Su cuenta' })).toBeVisible();
    if (count === 'many') {
      expect(await screen.findByRole('heading', { name: 'Elija su gimnasio' })).toBeVisible();
      expect(await screen.findByRole('option', { name: 'North Studio — Entrenador' })).toBeInTheDocument();
      expect(screen.getByRole('option', { name: 'South Studio — Alumno' })).toBeInTheDocument();
    }
    expect(fetcher.mock.calls.some(([url]) => url.endsWith('/select'))).toBe(false);
  });

  it('serializes selection hides private content and blocks duplicate transitions until confirmation', async () => {
    let resolve!: (value: Response) => void;
    const { session, fetcher } = mount((url) => {
      if (url.endsWith('/me')) return json(person);
      if (url.endsWith('/select')) return new Promise((done) => { resolve = done; });
      return json(memberships);
    });
    fireEvent.change(await screen.findByLabelText('Espacio del gimnasio'), { target: { value: '7' } });
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.endsWith('/select'))).toBe(true));
    expect(screen.getByRole('status')).toHaveTextContent('Actualizando su sesión');
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument();
    await act(async () => { await session.selectMembership(8); await session.logout(); });
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/select'))).toHaveLength(1);
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/logout'))).toHaveLength(0);
    await act(async () => { resolve(json({ ...selected, role: 3 })); });
    expect(await screen.findByRole('heading', { name: 'Su cuenta' })).toBeVisible();
  });
  it.each([
    person, { ...person, role: 4, isPlatformAdministrator: true }, selected, { ...selected, role: 3, isPlatformAdministrator: true },
  ])('accepts explicit person platform and selected identities %#', (value) => {
    expect(parseAccount(value)).toEqual(value);
    expect(isStaff(parseAccount(value))).toBe(value.gymId !== null && value.role === 2);
  });

  it.each([
    { ...person, role: 4 }, { ...person, isPlatformAdministrator: true }, { ...person, membershipRevision: revision },
    { ...person, role: 1 }, { ...selected, role: null }, { ...selected, role: 4 }, { ...selected, membershipRevision: null },
    { ...selected, membershipRevision: 'invalid' }, { ...selected, membershipRevision: '00000000-0000-0000-0000-000000000000' },
    { ...selected, gymId: 0 }, { ...selected, gymId: 1.5 }, { ...selected, isPlatformAdministrator: undefined },
  ])('fails closed for malformed authority combination %#', (value) => expect(() => parseAccount(value)).toThrow('Invalid identity'));

  it('rejects duplicate memberships and unknown tenant roles', () => {
    expect(parseMemberships(memberships)).toEqual(memberships);
    expect(() => parseMemberships([memberships[0], memberships[0]])).toThrow();
    expect(() => parseMemberships([{ ...memberships[0], role: 4 }])).toThrow();
  });

  it('shows authenticated zero membership state without a login error or private tenant request', async () => {
    const { fetcher } = mount((url) => url.endsWith('/me') ? json(person) : json([]));
    expect(await screen.findByText('No hay membresías de gimnasio disponibles.')).toBeVisible();
    expect(screen.queryByLabelText('Contraseña')).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(fetcher.mock.calls.some(([url]) => url.includes('/students') || url.includes('/gyms'))).toBe(false);
  });

  it('uses the backend singleton selection without sending another selection', async () => {
    const { fetcher } = mount((url) => url.endsWith('/me') ? json({ ...selected, role: 3 }) : json([memberships[0]]));
    expect(await screen.findByRole('heading', { name: 'Su cuenta' })).toBeVisible();
    expect(await screen.findAllByText('North Studio')).not.toHaveLength(0);
    expect(fetcher.mock.calls.some(([url]) => url.endsWith('/select'))).toBe(false);
  });

  it('shows multiple named memberships and refreshes CSRF after selection before unsafe requests', async () => {
    let chosen = false;
    const sequence: string[] = [];
    const fetcher = vi.fn(async (url: string, init: RequestInit = {}) => {
      sequence.push(url);
      expect(init.credentials).toBe('same-origin'); expect(init.cache).toBe('no-store'); expect(init.redirect).toBe('error');
      if (url.endsWith('/csrf')) return json({ token: chosen ? 'selected-token' : 'person-token' });
      if (url.endsWith('/me')) return json(person);
      if (url.endsWith('/memberships')) return json(memberships);
      if (url.endsWith('/select')) {
        expect(JSON.parse(String(init.body))).toEqual({ gymId: 8 });
        expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('person-token');
        chosen = true; return json({ ...selected, gymId: 8, role: 3 });
      }
      expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('selected-token');
      return json({ done: true });
    });
    vi.stubGlobal('fetch', fetcher);
    const session = createSession();
    render(<MemoryRouter><App session={session} /></MemoryRouter>);
    fireEvent.change(await screen.findByLabelText('Espacio del gimnasio'), { target: { value: '8' } });
    await waitFor(() => expect(session.getSnapshot()).toMatchObject({ status: 'authenticated', account: { gymId: 8 }, busy: false }));
    await session.privatePost('/test', {});
    const index = sequence.indexOf('/api/account/memberships/select');
    expect(sequence[index + 1]).toBe('/api/account/csrf');
    expect(screen.queryByText('Gym 8')).not.toBeInTheDocument();
  });

  it.each([404, 503])('handles suspended or failed selection %s without claiming a new context', async (status) => {
    const { session, fetcher } = mount((url) => url.endsWith('/me') ? json(person) : url.endsWith('/select') ? json({ detail: 'secret' }, status) : json(memberships));
    fireEvent.change(await screen.findByLabelText('Espacio del gimnasio'), { target: { value: '7' } });
    expect(await screen.findByRole('alert')).toHaveTextContent(status === 404 ? 'Este gimnasio no está disponible' : 'No se pudo confirmar la selección del gimnasio');
    expect(screen.queryByText('secret')).not.toBeInTheDocument();
    expect(session.getSnapshot()).toMatchObject(status === 404 ? { status: 'authenticated', account: { gymId: null } } : { status: 'error' });
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/select'))).toHaveLength(1);
  });

  it('gates an uncertain selection and recovers only on explicit restore', async () => {
    let changed = false;
    const { session } = mount((url) => {
      if (url.endsWith('/me')) return json(changed ? { ...selected, role: 3 } : person);
      if (url.endsWith('/select')) { changed = true; throw new TypeError('lost response'); }
      return json(memberships);
    });
    fireEvent.change(await screen.findByLabelText('Espacio del gimnasio'), { target: { value: '7' } });
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo confirmar la selección del gimnasio');
    expect(screen.queryByLabelText('Espacio del gimnasio')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }));
    await waitFor(() => expect(session.getSnapshot()).toMatchObject({ status: 'authenticated', account: { gymId: 7 }, busy: false }));
  });

  it('aborts identity reads and mutations and rejects late callbacks across membership switch', async () => {
    let resolveRead!: (value: Response) => void;
    let resolveWrite!: (value: Response) => void;
    const signals: AbortSignal[] = [];
    const { session } = mount((url, init) => {
      if (url.endsWith('/me')) return json(person);
      if (url.endsWith('/select')) return json({ ...selected, role: 3 });
      if (url.endsWith('/slow-read')) { signals.push(init.signal!); return new Promise((done) => { resolveRead = done; }); }
      if (url.endsWith('/slow-write')) { signals.push(init.signal!); return new Promise((done) => { resolveWrite = done; }); }
      return json(memberships);
    });
    await screen.findByLabelText('Espacio del gimnasio');
    const read = session.privateGet('/slow-read', new AbortController().signal).catch((e: unknown) => e);
    const write = session.privatePost('/slow-write', {}).catch((e: unknown) => e);
    session.queryClient.setQueryData(['old-private'], 'private');
    await act(async () => { await session.selectMembership(7); });
    expect(signals.every((signal) => signal.aborted)).toBe(true);
    await act(async () => { resolveRead(json({ secret: 'old' })); resolveWrite(json({ secret: 'old' })); });
    expect(await read).toMatchObject({ name: 'AbortError' });
    expect(await write).toMatchObject({ name: 'AbortError' });
    expect(session.queryClient.getQueryData(['old-private'])).toBeUndefined();
    expect(session.getSnapshot()).toMatchObject({ status: 'authenticated', account: { gymId: 7 } });
  });

  it('does not repopulate query cache with late gym data after a membership switch', async () => {
    let resolve!: (value: Response) => void;
    const { session, fetcher } = mount((url) => {
      if (url.endsWith('/me')) return json(person);
      if (url.endsWith('/select')) return json({ ...selected, role: 3 });
      if (url.endsWith('/late-cache')) return new Promise((done) => { resolve = done; });
      return json(memberships);
    });
    await screen.findByLabelText('Espacio del gimnasio');
    const result = session.queryClient.fetchQuery({ queryKey: ['old-gym'], queryFn: ({ signal }) => session.privateGet('/late-cache', signal) }).catch((error: unknown) => error);
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.endsWith('/late-cache'))).toBe(true));
    await act(async () => { await session.selectMembership(7); });
    await act(async () => { resolve(json({ secret: 'previous gym' })); });
    await result;
    expect(session.queryClient.getQueryData(['old-gym'])).toBeUndefined();
    expect(session.queryClient.getQueryCache().getAll().some((query) => (JSON.stringify(query.state.data) ?? '').includes('previous gym'))).toBe(false);
  });

  it('blocks direct platform URLs for an ordinary selected Student', async () => {
    const { fetcher } = mount((url) => url.endsWith('/me') ? json({ ...selected, role: 3 }) : json(memberships), '/gyms');
    await screen.findByRole('heading', { name: 'Su cuenta' });
    expect(screen.queryByRole('link', { name: 'Gimnasios' })).not.toBeInTheDocument();
    expect(fetcher.mock.calls.some(([url]) => url.startsWith('/api/gyms'))).toBe(false);
  });

  it('prevents simultaneous unsafe sends even after panel remount', async () => {
    let resolve!: (value: Response) => void;
    const { session, fetcher } = mount((url) => {
      if (url.endsWith('/me')) return json(person);
      if (url.endsWith('/slow-operation')) return new Promise((done) => { resolve = done; });
      return json(memberships);
    });
    await screen.findByLabelText('Espacio del gimnasio');
    const first = session.privatePost('/slow-operation', {});
    await expect(session.privatePost('/slow-operation', {})).rejects.toThrow('already in flight');
    expect(fetcher.mock.calls.filter(([url]) => url.endsWith('/slow-operation'))).toHaveLength(1);
    resolve(json({ recorded: true }));
    await expect(first).resolves.toEqual({ recorded: true });
  });
});
