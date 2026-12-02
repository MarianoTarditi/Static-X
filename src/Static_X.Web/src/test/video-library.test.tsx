import { act, cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { accountKey, createSession, type Account } from '@/auth/session';

const id = '194e4cc1-4bce-4d6a-ab21-2977b32a9167';
const revision = '294e4cc1-4bce-4d6a-ab21-2977b32a9167';
const nextRevision = '394e4cc1-4bce-4d6a-ab21-2977b32a9167';
const trainer: Account = { id: 'trainer', email: 'trainer@example.test', gymId: 7, role: 2, membershipRevision: revision, isPlatformAdministrator: false };
const video = { id, revision, title: 'Squat technique', category: 'exercise', description: 'A controlled movement.', length: 42 };
const base = '/api/routines/videos';
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status });
type Handler = (url: string, init: RequestInit) => Response | Promise<Response> | undefined;

beforeEach(() => {
  vi.spyOn(HTMLMediaElement.prototype, 'pause').mockImplementation(() => {});
  vi.spyOn(HTMLMediaElement.prototype, 'load').mockImplementation(() => {});
});
afterEach(() => { cleanup(); vi.unstubAllGlobals(); vi.restoreAllMocks(); });

function mount(options: { account?: Account; handler?: Handler } = {}) {
  const fetcher = vi.fn<(url: string, init: RequestInit) => Promise<Response>>(async (url, init) => {
    const custom = options.handler?.(url, init);
    if (custom !== undefined) return custom;
    if (url.endsWith('/me')) return json(options.account ?? trainer);
    if (url.endsWith('/csrf')) return json({ token: 'video-token' });
    if (url.endsWith('/memberships')) return json([]);
    if (url.startsWith(`${base}?`)) return json({ items: [video] });
    if (url.startsWith(base) && init.method === 'DELETE') return new Response(null, { status: 204 });
    if (url.startsWith(base) && ['POST', 'PUT'].includes(init.method ?? '')) return json({ ...video, revision: nextRevision }, init.method === 'POST' ? 201 : 200);
    throw new Error(`Unexpected request ${url}`);
  });
  vi.stubGlobal('fetch', fetcher);
  const session = createSession();
  render(<MemoryRouter initialEntries={['/videos']}><App session={session} /></MemoryRouter>);
  return { session, fetcher };
}

async function catalog() { await screen.findByRole('button', { name: 'Reproducir Squat technique' }); }
function upload(file = new File(['mp4'], 'routine.mp4', { type: 'video/mp4' })) {
  fireEvent.change(screen.getByLabelText('Título'), { target: { value: 'New routine' } });
  fireEvent.change(screen.getByLabelText('Categoría de carga'), { target: { value: 'informational' } });
  fireEvent.change(screen.getByLabelText('Descripción (opcional)'), { target: { value: 'Training notes' } });
  fireEvent.change(screen.getByLabelText('Cargar MP4'), { target: { files: [file] } });
  // jsdom does not update native file-input validity from synthetic FileLists.
  fireEvent.submit(screen.getByRole('form', { name: 'Cargar video' }));
}
const writes = (fetcher: ReturnType<typeof mount>['fetcher']) => fetcher.mock.calls.filter(([url, init]) => url.startsWith(base) && ['POST', 'PUT', 'DELETE'].includes(init.method ?? ''));

describe('private video library flow', () => {
  it.each([2, 3] as const)('opens the selected role %i catalog with same-origin playback and no Student management', async (role) => {
    const { fetcher } = mount({ account: { ...trainer, role } }); await catalog();
    expect(screen.getByRole('link', { name: /Biblioteca de videos/ })).toHaveAttribute('href', '/videos');
    expect(screen.queryByRole('button', { name: 'Cargar video' }) !== null).toBe(role === 2);
    expect(screen.queryByRole('button', { name: 'Eliminar Squat technique' }) !== null).toBe(role === 2);
    fireEvent.click(screen.getByRole('button', { name: 'Reproducir Squat technique' }));
    const player = screen.getByLabelText('Reproductor de video: Squat technique');
    expect(player).toHaveAttribute('src', `${base}/${id}/content`);
    expect(player).toHaveAttribute('controls');
    expect(player).toHaveAttribute('preload', 'none');
    expect(fetcher.mock.calls.some(([url]) => url.includes('/content'))).toBe(false);
  });

  it.each([
    { name: 'Gym administrator', account: { ...trainer, role: 1 as const } },
    { name: 'platform administrator', account: { ...trainer, role: 4 as const, gymId: null, membershipRevision: null, isPlatformAdministrator: true } },
    { name: 'person account', account: { ...trainer, role: null, gymId: null, membershipRevision: null } },
  ])('does not expose the catalog to a $name', async ({ account }) => {
    const { fetcher } = mount({ account });
    await screen.findByRole('heading', { name: 'Su cuenta' });
    expect(screen.queryByRole('link', { name: /Biblioteca de videos/ })).not.toBeInTheDocument();
    expect(fetcher.mock.calls.some(([url]) => url.startsWith(base))).toBe(false);
  });

  it('filters and paginates the items-only contract and resets the page on category change', async () => {
    const { fetcher } = mount({ handler: (url) => {
      if (!url.startsWith(`${base}?`)) return;
      const query = new URL(url, 'https://test').searchParams;
      return json({ items: query.get('page') === '2' ? [] : Array.from({ length: 20 }, (_, index) => ({ ...video, id: `194e4cc1-4bce-4d6a-ab21-${String(index).padStart(12, '0')}`, title: `Routine ${index}` })) });
    } });
    await screen.findByRole('button', { name: 'Reproducir Routine 0' });
    fireEvent.click(screen.getByRole('button', { name: 'Página siguiente de videos' }));
    expect(await screen.findByText('No se encontraron videos')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Página siguiente de videos' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Página anterior de videos' })).toBeEnabled();
    fireEvent.change(screen.getByLabelText('Filtrar por categoría'), { target: { value: 'informational' } });
    await screen.findByRole('button', { name: 'Reproducir Routine 0' });
    expect(fetcher.mock.calls.some(([url]) => url === `${base}?page=2&pageSize=20`)).toBe(true);
    expect(fetcher.mock.calls.some(([url]) => url === `${base}?page=1&pageSize=20&category=informational`)).toBe(true);
  });

  it('hides cached catalog and tears down playback when a refresh is denied', async () => {
    let denied = false;
    const { session } = mount({ handler: (url) => url.startsWith(`${base}?`) && denied ? json({ detail: 'private-secret' }, 403) : undefined });
    await catalog();
    fireEvent.click(screen.getByRole('button', { name: 'Reproducir Squat technique' }));
    const player = screen.getByLabelText('Reproductor de video: Squat technique');
    denied = true;
    await act(async () => { await session.queryClient.invalidateQueries({ queryKey: ['videos'] }); });
    expect(await screen.findByRole('alert')).toHaveTextContent('El acceso no está disponible');
    expect(screen.queryByText('Squat technique')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Título')).not.toBeInTheDocument();
    expect(player).not.toHaveAttribute('src');
    expect(HTMLMediaElement.prototype.pause).toHaveBeenCalled();
    expect(screen.queryByText('private-secret')).not.toBeInTheDocument();
  });

  it('shows a safe read error and retries to an empty catalog', async () => {
    let fail = true;
    mount({ handler: (url) => url.startsWith(`${base}?`) ? fail ? json({ detail: 'private-secret' }, 500) : json({ items: [] }) : undefined });
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudieron cargar los videos');
    fail = false; fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }));
    expect(await screen.findByText('No se encontraron videos')).toBeVisible();
    expect(screen.queryByText('private-secret')).not.toBeInTheDocument();
  });

  it('uploads exact multipart fields with CSRF and refetches without optimistic publication', async () => {
    const { fetcher } = mount(); await catalog(); upload();
    expect(await screen.findByText('Video cargado.')).toBeVisible();
    const [[url, init]] = writes(fetcher);
    expect(url).toBe(base); expect(init.method).toBe('POST');
    expect(init.body).toBeInstanceOf(FormData);
    const form = init.body as FormData;
    expect(Array.from(form.keys())).toEqual(['title', 'category', 'description', 'file']);
    expect(form.get('title')).toBe('New routine'); expect(form.get('category')).toBe('informational');
    expect(form.get('description')).toBe('Training notes');
    expect((form.get('file') as File).name).toBe('routine.mp4');
    expect(new Headers(init.headers).get('Content-Type')).toBeNull();
    expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('video-token');
    expect(init).toMatchObject({ credentials: 'same-origin', cache: 'no-store', redirect: 'error' });
    await waitFor(() => expect(fetcher.mock.calls.filter(([url]) => url.startsWith(`${base}?`))).toHaveLength(2));
    expect(screen.queryByText('New routine')).not.toBeInTheDocument();
  });

  it('replaces bytes using the displayed revision then confirms a bodyless delete with the refreshed revision', async () => {
    let replaced = false;
    const { fetcher } = mount({ handler: (url, init) => {
      if (init.method === 'PUT') { replaced = true; return json({ ...video, revision: nextRevision }); }
      if (url.startsWith(`${base}?`) && replaced) return json({ items: [{ ...video, revision: nextRevision }] });
    } }); await catalog();
    fireEvent.click(screen.getByRole('button', { name: 'Reemplazar Squat technique' }));
    fireEvent.change(screen.getByLabelText('MP4 de reemplazo'), { target: { files: [new File(['new'], 'new.mp4')] } });
    fireEvent.submit(screen.getByRole('form', { name: 'Reemplazar video' }));
    await screen.findByText('Video reemplazado.'); await catalog();
    const [[url, init]] = writes(fetcher);
    expect(url).toBe(`${base}/${id}/content?expectedRevision=${revision}`);
    expect(init.method).toBe('PUT'); expect(Array.from((init.body as FormData).keys())).toEqual(['file']);
    fireEvent.click(screen.getByRole('button', { name: 'Eliminar Squat technique' }));
    expect(writes(fetcher)).toHaveLength(1);
    fireEvent.click(screen.getByRole('button', { name: 'Cancelar' }));
    expect(writes(fetcher)).toHaveLength(1);
    fireEvent.click(screen.getByRole('button', { name: 'Eliminar Squat technique' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar eliminación' }));
    await screen.findByText('Video eliminado.');
    const [, deletion] = writes(fetcher);
    expect(deletion[0]).toBe(`${base}/${id}?expectedRevision=${nextRevision}`);
    expect(deletion[1].method).toBe('DELETE'); expect(deletion[1].body).toBeUndefined();
    expect(new Headers(deletion[1].headers).get('X-CSRF-TOKEN')).toBe('video-token');
  });

  it.each([
    { status: 400, message: 'MP4 válido' }, { status: 403, message: 'El acceso no está disponible' },
    { status: 404, message: 'ya no está disponible' }, { status: 409, message: 'cambió' },
    { status: 413, message: '100 MB' }, { status: 429, message: 'demasiadas solicitudes' },
    { status: 500, message: 'No se confirmó' },
  ])('handles write status $status safely and refreshes without automatic resend', async ({ status, message }) => {
    const { fetcher } = mount({ handler: (url, init) => url === base && init.method === 'POST' ? json({ detail: 'private-secret' }, status) : undefined });
    await catalog(); upload();
    expect(await screen.findByRole('alert')).toHaveTextContent(message);
    await waitFor(() => expect(fetcher.mock.calls.filter(([url]) => url.startsWith(`${base}?`))).toHaveLength(2));
    expect(writes(fetcher)).toHaveLength(1);
    expect(screen.queryByText('private-secret')).not.toBeInTheDocument();
  });

  it('rejects empty and oversized files locally before sending a write', async () => {
    const { fetcher } = mount(); await catalog(); upload(new File([], 'empty.mp4'));
    expect(await screen.findByRole('alert')).toHaveTextContent('no esté vacío');
    const large = new File(['x'], 'large.mp4'); Object.defineProperty(large, 'size', { value: 100000001 });
    upload(large); expect(await screen.findByRole('alert')).toHaveTextContent('100 MB');
    expect(writes(fetcher)).toHaveLength(0);
  });

  it('refreshes a conflict and requires a new intent with the winning revision', async () => {
    let conflict = false;
    const { fetcher } = mount({ handler: (url, init) => {
      if (init.method === 'DELETE') { conflict = true; return json({}, 409); }
      if (url.startsWith(`${base}?`) && conflict) return json({ items: [{ ...video, revision: nextRevision }] });
    } }); await catalog();
    fireEvent.click(screen.getByRole('button', { name: 'Eliminar Squat technique' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar eliminación' }));
    await screen.findByRole('alert'); await catalog();
    expect(screen.queryByRole('button', { name: 'Confirmar eliminación' })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Eliminar Squat technique' }));
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar eliminación' }));
    await waitFor(() => expect(writes(fetcher)).toHaveLength(2));
    expect(writes(fetcher)[1][0]).toBe(`${base}/${id}?expectedRevision=${nextRevision}`);
  });

  it('tears down the player and ignores a late write after membership selection', async () => {
    let resolve!: (response: Response) => void;
    const { session, fetcher } = mount({ handler: (url, init) => {
      if (url === base && init.method === 'POST') return new Promise((done) => { resolve = done; });
      if (url.endsWith('/select')) return json({ ...trainer, gymId: 8, membershipRevision: nextRevision });
    } }); await catalog();
    fireEvent.click(screen.getByRole('button', { name: 'Reproducir Squat technique' }));
    const player = screen.getByLabelText('Reproductor de video: Squat technique');
    upload(); expect(screen.getByRole('button', { name: 'Cargar video' })).toBeDisabled();
    upload(); expect(writes(fetcher)).toHaveLength(1);
    await act(async () => { await expect(session.privatePost('/gyms/7/operations', {})).rejects.toThrow('already in flight'); });
    await act(async () => { await session.selectMembership(8); });
    await catalog();
    await act(async () => { resolve(json(video, 201)); });
    expect(writes(fetcher)[0][1].signal?.aborted).toBe(true);
    expect(player).not.toHaveAttribute('src');
    expect(screen.queryByLabelText('Reproductor de video: Squat technique')).not.toBeInTheDocument();
    expect(screen.queryByText('Video cargado.')).not.toBeInTheDocument();
    expect(session.queryClient.getQueryCache().getAll().some((query) => JSON.stringify(query.queryKey).includes(JSON.stringify(accountKey(trainer)).slice(1, -1)))).toBe(false);
  });

  it.each([
    { name: 'person change', next: { ...trainer, id: 'another-trainer' } },
    { name: 'gym change', next: { ...trainer, gymId: 8 } },
    { name: 'membership revision change', next: { ...trainer, membershipRevision: nextRevision } },
    { name: 'sign-out', next: null },
  ])('removes the active media source and form state on $name', async ({ next }) => {
    let account = trainer;
    const { session } = mount({ handler: (url) => {
      if (url.endsWith('/me')) return json(account);
      if (url.endsWith('/logout')) return new Response(null, { status: 204 });
    } }); await catalog();
    fireEvent.change(screen.getByLabelText('Título'), { target: { value: 'Private draft' } });
    fireEvent.click(screen.getByRole('button', { name: 'Reproducir Squat technique' }));
    const player = screen.getByLabelText('Reproductor de video: Squat technique');
    if (next) { account = next; await act(async () => { await session.restore(); }); await catalog(); }
    else { await act(async () => { await session.logout(); }); await screen.findByLabelText('Contraseña'); }
    expect(player).not.toHaveAttribute('src');
    expect(HTMLMediaElement.prototype.pause).toHaveBeenCalled();
    expect(HTMLMediaElement.prototype.load).toHaveBeenCalled();
    expect(screen.queryByLabelText('Reproductor de video: Squat technique')).not.toBeInTheDocument();
    if (next) expect(screen.getByLabelText('Título')).toHaveValue('');
  });

  it('releases the previous player when choosing another video and refreshes on media error', async () => {
    mount({ handler: (url) => url.startsWith(`${base}?`) ? json({ items: [video, { ...video, id: nextRevision, title: 'Warm-up' }] }) : undefined });
    await catalog(); fireEvent.click(screen.getByRole('button', { name: 'Reproducir Squat technique' }));
    const oldPlayer = screen.getByLabelText('Reproductor de video: Squat technique');
    fireEvent.click(screen.getByRole('button', { name: 'Reproducir Warm-up' }));
    expect(oldPlayer).not.toHaveAttribute('src');
    const player = screen.getByLabelText('Reproductor de video: Warm-up');
    expect(player).toHaveAttribute('src', `${base}/${nextRevision}/content`);
    fireEvent.error(player);
    expect(await screen.findByRole('alert')).toHaveTextContent('La reproducción no está disponible');
    expect(player).not.toHaveAttribute('src');
    await catalog();
  });

  it('ignores a late catalog response from the previous gym even if transport ignores abort', async () => {
    let resolve!: (response: Response) => void;
    let selected = false;
    const { session, fetcher } = mount({ handler: (url) => {
      if (url.endsWith('/select')) { selected = true; return json({ ...trainer, gymId: 8 }); }
      if (url.startsWith(`${base}?`)) return selected ? json({ items: [{ ...video, title: 'Current gym routine' }] }) : new Promise((done) => { resolve = done; });
    } });
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => url.startsWith(`${base}?`))).toBe(true));
    await act(async () => { await session.selectMembership(8); });
    await screen.findByRole('button', { name: 'Reproducir Current gym routine' });
    await act(async () => { resolve(json({ items: [video] })); });
    expect(screen.queryByRole('button', { name: 'Reproducir Squat technique' })).not.toBeInTheDocument();
    expect(fetcher.mock.calls.find(([url]) => url.startsWith(`${base}?`))![1].signal?.aborted).toBe(true);
  });

  it.each([
    { name: 'unsafe identifier', item: { ...video, id: 'https://untrusted.test/video' } },
    { name: 'missing revision', item: { ...video, revision: null } },
    { name: 'invalid category', item: { ...video, category: 'external' } },
  ])('rejects a malformed catalog with $name instead of constructing a media URL', async ({ item }) => {
    mount({ handler: (url) => url.startsWith(`${base}?`) ? json({ items: [item] }) : undefined });
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudieron cargar los videos');
    expect(screen.queryByRole('button', { name: 'Reproducir Squat technique' })).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Título')).not.toBeInTheDocument();
  });

  it('accepts the exact file-size limit and reports a lost response without automatic upload replay', async () => {
    const { fetcher } = mount({ handler: (url, init) => url === base && init.method === 'POST' ? Promise.reject(new TypeError('private-secret')) : undefined });
    await catalog();
    const file = new File(['x'], 'limit.mp4'); Object.defineProperty(file, 'size', { value: 100000000 });
    upload(file);
    expect(await screen.findByRole('alert')).toHaveTextContent('No se confirmó');
    await catalog();
    expect(writes(fetcher)).toHaveLength(1);
    expect(screen.queryByText('private-secret')).not.toBeInTheDocument();
  });

  it.each(['read', 'write'])('clears private data after an expired %s session', async (operation) => {
    const { session } = mount({ handler: (url, init) => {
      if (url.startsWith(base) && (operation === 'read' || init.method === 'POST')) return json({}, 401);
    } });
    if (operation === 'write') { await catalog(); upload(); await screen.findByRole('alert'); }
    else await screen.findByLabelText('Contraseña');
    expect(screen.queryByText('Squat technique')).not.toBeInTheDocument();
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
  });
});
