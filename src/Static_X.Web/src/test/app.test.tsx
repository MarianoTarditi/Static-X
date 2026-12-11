import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { MemoryRouter } from 'react-router-dom';
import { App } from '@/app';
import { createSession } from '@/auth/session';

const staff = { id: 'staff-1', gymId: 7, email: 'trainer@example.test', role: 2, isPlatformAdministrator: false, membershipRevision: '194e4cc1-4bce-4d6a-ab21-2977b32a9167' };
const page = { items: [{ id: 12, nombre: 'Alex', apellido: 'River', email: 'alex@example.test', activo: true }], page: 1, pageSize: 20, totalCount: 21 };
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
type Handler = (url: string, init: RequestInit) => Response | Promise<Response>;

function setup(handler: Handler, route = '/') {
  const fetcher = vi.fn((url: RequestInfo | URL, init?: RequestInit) => {
    const path = String(url);
    if (path === '/api/account/csrf') return Promise.resolve(json({ token: 'session-token' }));
    return Promise.resolve(handler(path, init ?? {}));
  });
  vi.stubGlobal('fetch', fetcher);
  const session = createSession();
  render(<MemoryRouter initialEntries={[route]}><App session={session} /></MemoryRouter>);
  return { fetcher, session };
}

afterEach(() => vi.unstubAllGlobals());

it('closes the selected remote session and keeps the current session visible', async () => {
  const current = { id: '00000000-0000-4000-8000-000000000001', createdAt: '2026-12-10T13:00:00Z', expiresAt: '2026-12-24T13:00:00Z', isCurrent: true };
  const remote = { ...current, id: '00000000-0000-4000-8000-000000000002', isCurrent: false };
  let rows = [current, remote];
  setup((url, init) => {
    if (url.endsWith('/account/me')) return json(staff);
    if (url.endsWith('/account/memberships')) return json([]);
    if (url.endsWith('/account/profile')) return json({ displayName: null });
    if (url.endsWith('/account/sessions?page=1')) return json(rows);
    if (url.endsWith(`/account/sessions/${remote.id}`) && init.method === 'DELETE') {
      expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('session-token');
      rows = [current];
      return new Response(null, { status: 204 });
    }
    return json({}, 404);
  }, '/account');
  fireEvent.click(await screen.findByRole('button', { name: 'Cerrar esta sesión' }));
  expect(await screen.findByText('Sesión cerrada.')).toBeVisible();
  expect(screen.getByRole('button', { name: 'Cerrar sesión actual' })).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Cerrar esta sesión' })).not.toBeInTheDocument();
});

it('updates the personal display name without a selected gym', async () => {
  setup((url, init) => {
    if (url.endsWith('/account/me')) return json({ ...staff, role: null, gymId: null, membershipRevision: null });
    if (url.endsWith('/account/memberships')) return json([]);
    if (url.endsWith('/account/profile') && init.method === 'PUT') {
      expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('session-token');
      expect(JSON.parse(init.body as string)).toEqual({ displayName: 'Alex River' });
      return json({ displayName: 'Alex River' });
    }
    if (url.endsWith('/account/profile')) return json({ displayName: null });
    return json({}, 404);
  }, '/account');

  const input = await screen.findByRole('textbox', { name: 'Nombre visible' });
  expect(input).toHaveValue('');
  fireEvent.change(input, { target: { value: '  Alex River  ' } });
  fireEvent.click(screen.getByRole('button', { name: 'Guardar nombre' }));
  expect(await screen.findByText('Nombre visible guardado.')).toBeVisible();
  expect(input).toHaveValue('Alex River');
});

it('downloads only the fichas selected across pages as a gym administrator', async () => {
  const mediaType = 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
  let filename: string | undefined;
  const download = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
    filename = this.download;
  });
  const createUrl = vi.fn(() => 'blob:students');
  const revokeUrl = vi.fn();
  class DownloadURL extends URL {
    static createObjectURL = createUrl;
    static revokeObjectURL = revokeUrl;
  }
  vi.stubGlobal('URL', DownloadURL);
  try {
    const { fetcher } = setup((url, init) => {
      if (url.endsWith('/me')) return json({ ...staff, role: 1 });
      if (url.endsWith('/students/export')) {
        expect(init.method).toBe('POST');
        expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('session-token');
        expect(JSON.parse(init.body as string)).toEqual({ studentIds: [12, 19] });
        const response = new Response();
        vi.spyOn(response, 'blob').mockResolvedValue(new Blob(['spreadsheet'], { type: mediaType }));
        return response;
      }
      if (url.includes('page=2')) return json({ ...page, page: 2, items: [{ ...page.items[0], id: 19, nombre: 'Sam' }] });
      return json(page);
    }, '/students');

    fireEvent.click(await screen.findByRole('checkbox', { name: 'Seleccionar ficha de Alex River' }));
    fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' }));
    fireEvent.click(await screen.findByRole('checkbox', { name: 'Seleccionar ficha de Sam River' }));
    expect(screen.getByText('Fichas seleccionadas: 2 de 200')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: 'Exportar a Excel' }));
    await waitFor(() => expect(download).toHaveBeenCalledTimes(1));
    expect(filename).toBe('alumnos.xlsx');
    expect(fetcher.mock.calls.filter(([url]) => url === '/api/students/export')).toHaveLength(1);
  } finally { download.mockRestore(); }
});

it('previews recipients before confirming only ready invitations and preserves retry identity', async () => {
  const selected = { ...page, totalCount: 2, items: [page.items[0], { ...page.items[0], id: 19, nombre: 'Sam' }] };
  const batches: Array<{ batchId: string; studentIds: number[]; previewToken?: string }> = [];
  let reviewedBatch: string | undefined;
  setup((url, init) => {
    if (url.endsWith('/me')) return json({ ...staff, role: 1 });
    if (url.endsWith('/accounts/invitations/students/bulk/preview')) {
      const input = JSON.parse(init.body as string);
      expect(input.studentIds).toEqual([12, 19]);
      reviewedBatch = input.batchId;
      return json({ previewToken: 'reviewed-token', rows: [
        { studentId: 12, name: 'Alex River', email: 'reviewed@example.test', status: 'Ready' },
        { studentId: 19, name: 'Sam River', email: 'invalid', status: 'InvalidEmail' },
      ] });
    }
    if (url.endsWith('/accounts/invitations/students/bulk')) {
      expect(new Headers(init.headers).get('X-CSRF-TOKEN')).toBe('session-token');
      batches.push(JSON.parse(init.body as string));
      return batches.length === 1 ? json({}, 503) : json([
        { studentId: 12, status: 'Queued' },
      ]);
    }
    return json(selected);
  }, '/students');

  fireEvent.click(await screen.findByRole('checkbox', { name: 'Seleccionar ficha de Alex River' }));
  fireEvent.click(screen.getByRole('checkbox', { name: 'Seleccionar ficha de Sam River' }));
  fireEvent.click(screen.getByRole('button', { name: 'Invitar a la app' }));
  expect(await screen.findByText('reviewed@example.test')).toBeVisible();
  expect(screen.getByText('Correo electrónico no válido')).toBeVisible();
  expect(batches).toHaveLength(0);
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar envío' }));
  expect(await screen.findByRole('alert')).toHaveTextContent('Reintente con la misma selección.');
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar envío' }));
  expect(await screen.findByText('Invitación en cola')).toBeVisible();
  expect(batches).toEqual([{ batchId: reviewedBatch, studentIds: [12], previewToken: 'reviewed-token' }, batches[0]]);
});

describe('session boundaries', () => {
  it('restores staff identity before requesting the private student list', async () => {
    let resolve!: (response: Response) => void;
    const me = new Promise<Response>((done) => { resolve = done; });
    const { fetcher } = setup((url) => url.endsWith('/me') ? me : json(page), '/students');
    expect(screen.getByRole('status')).toHaveTextContent('Verificando su sesión');
    await waitFor(() => expect(fetcher).toHaveBeenCalledTimes(1));
    expect(fetcher.mock.calls[0][0]).toBe('/api/account/me');
    await act(async () => { resolve(json(staff)); });
    expect(await screen.findByText('Alex River')).toBeVisible();
    expect(screen.getByRole('link', { name: /Alumnos/ })).toHaveAttribute('href', '/students');
  });

  it('uses an anonymous CSRF token for login and refreshes it before staff requests', async () => {
    const sequence: string[] = [];
    let signedIn = false;
    vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
      sequence.push(url);
      if (url.endsWith('/me')) return json({}, 401);
      if (url.endsWith('/csrf')) return json({ token: signedIn ? 'authenticated-token' : 'anonymous-token' });
      if (url.endsWith('/login')) {
        expect(new Headers(init?.headers).get('X-CSRF-TOKEN')).toBe('anonymous-token');
        expect(JSON.parse(String(init?.body))).toEqual({ email: 'trainer@example.test', password: 'secret-value' });
        signedIn = true;
        return json(staff);
      }
      return json(page);
    }));
    const session = createSession();
    render(<MemoryRouter><App session={session} /></MemoryRouter>);
    fireEvent.change(await screen.findByLabelText('Correo electrónico'), { target: { value: staff.email } });
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'secret-value' } });
    expect(screen.queryByLabelText('Gym ID')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Account type')).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByText('Alex River')).toBeVisible();
    const loginIndex = sequence.indexOf('/api/account/login');
    expect(sequence.slice(loginIndex, loginIndex + 2)).toEqual(['/api/account/login', '/api/account/csrf']);
    expect(sequence.findIndex((url) => url.startsWith('/api/students'))).toBeGreaterThan(loginIndex + 1);
  });

  it('treats restore 401 as anonymous but keeps restore 403 as a recoverable session error', async () => {
    const { fetcher, session } = setup(() => json({}, 403));
    expect(await screen.findByRole('alert')).toHaveTextContent('Esta cuenta no tiene acceso');
    expect(screen.queryByLabelText('Contraseña')).not.toBeInTheDocument();
    fetcher.mockImplementation(async () => json({}, 401));
    await act(async () => { await session.restore(); });
    expect(await screen.findByLabelText('Contraseña')).toBeVisible();
  });

  it.each([3, 4])('does not request students for nonstaff role %s even at the staff URL', async (role) => {
    const { fetcher } = setup((url) => url.endsWith('/memberships') ? json([]) : json({ ...staff, role, gymId: role === 4 ? null : 7, isPlatformAdministrator: role === 4, membershipRevision: role === 4 ? null : staff.membershipRevision }), '/students');
    expect(await screen.findByRole('heading', { name: 'Su cuenta' })).toBeVisible();
    expect(screen.queryByRole('link', { name: /Alumnos/ })).not.toBeInTheDocument();
    expect(fetcher.mock.calls.some(([url]) => String(url).startsWith('/api/students'))).toBe(false);
  });

  it('retains the session on failed logout and clears private cache on confirmed 204', async () => {
    let fail = true;
    const { session } = setup((url) => {
      if (url.endsWith('/me')) return json(staff);
      if (url.endsWith('/logout')) return fail ? json({ detail: 'SQL secret' }, 503) : new Response(null, { status: 204 });
      return json(page);
    });
    await screen.findByText('Alex River');
    fireEvent.click(screen.getByRole('button', { name: 'Cerrar sesión' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('No se confirmó el cierre de sesión');
    expect(screen.getByText(staff.email)).toBeVisible();
    expect(screen.queryByText('SQL secret')).not.toBeInTheDocument();
    fail = false;
    fireEvent.click(screen.getByRole('button', { name: 'Cerrar sesión' }));
    expect(await screen.findByLabelText('Contraseña')).toBeVisible();
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(screen.queryByText('Alex River')).not.toBeInTheDocument();
  });

  it('expires a staff session on list 401 without rendering a stale private result', async () => {
    const { session } = setup((url) => url.endsWith('/me') ? json(staff) : json({}, 401));
    expect(await screen.findByLabelText('Contraseña')).toBeVisible();
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
    expect(screen.queryByText('Alex River')).not.toBeInTheDocument();
  });

  it('rejects unsupported numeric roles instead of granting a staff route', async () => {
    const { fetcher } = setup(() => json({ ...staff, role: 99 }));
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo confirmar la sesión');
    expect(fetcher.mock.calls.some(([url]) => String(url).startsWith('/api/students'))).toBe(false);
  });

  it('keeps a failed identity-bound token refresh behind the session gate after successful login', async () => {
    let signedIn = false;
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.endsWith('/me')) return json({}, 401);
      if (url.endsWith('/csrf')) return signedIn ? json({}, 403) : json({ token: 'anonymous-token' });
      if (url.endsWith('/login')) { signedIn = true; return json(staff); }
      throw new Error('Unexpected private request');
    }));
    render(<MemoryRouter><App session={createSession()} /></MemoryRouter>);
    fireEvent.change(await screen.findByLabelText('Correo electrónico'), { target: { value: staff.email } });
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'secret' } });
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo confirmar la sesión');
    expect(screen.queryByLabelText('Contraseña')).not.toBeInTheDocument();
    expect(screen.queryByText('Alex River')).not.toBeInTheDocument();
  });

  it('submits person login without selectors and opens the private platform dashboard', async () => {
    let submitted: unknown;
    setup((url, init) => {
      if (url.endsWith('/me')) return json({}, 401);
      if (url.endsWith('/login')) {
        submitted = JSON.parse(String(init.body));
        return json({ ...staff, role: 4, gymId: null, isPlatformAdministrator: true, membershipRevision: null });
      }
      if (url.endsWith('/memberships')) return json([]);
      if (url.startsWith('/api/gyms')) return json({ items: [], page: 1, pageSize: 20, totalCount: 0 });
      throw new Error('Unexpected private request');
    });
    await screen.findByLabelText('Correo electrónico');
    expect(screen.queryByLabelText('Account type')).not.toBeInTheDocument();
    expect(screen.queryByLabelText('Gym ID')).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText('Correo electrónico'), { target: { value: staff.email } });
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'secret' } });
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByRole('heading', { name: 'Gimnasios' })).toBeVisible();
    expect(submitted).toEqual({ email: staff.email, password: 'secret' });
  });

  it('rejects credentials without leaking server details or retrying the unsafe request', async () => {
    let loginCalls = 0;
    setup((url) => {
      if (url.endsWith('/me')) return json({}, 401);
      loginCalls += 1;
      return json({ detail: 'private credential details' }, 401);
    });
    fireEvent.change(await screen.findByLabelText('Correo electrónico'), { target: { value: staff.email } });
    fireEvent.change(screen.getByLabelText('Contraseña'), { target: { value: 'wrong' } });
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar sesión' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo iniciar sesión');
    expect(screen.getByLabelText('Contraseña')).toHaveValue('');
    expect(screen.queryByText('private credential details')).not.toBeInTheDocument();
    expect(loginCalls).toBe(1);
  });

  it('recovers a network restore failure only after the user retries', async () => {
    let fail = true;
    setup((url) => {
      if (fail) throw new TypeError('private network details');
      return url.endsWith('/me') ? json(staff) : json(page);
    });
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudo confirmar la sesión');
    expect(screen.queryByLabelText('Contraseña')).not.toBeInTheDocument();
    fail = false;
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }));
    expect(await screen.findByText('Alex River')).toBeVisible();
  });

  it('ignores a late private response after logout even when fetch does not honor abort', async () => {
    let resolve!: (response: Response) => void;
    const delayed = new Promise<Response>((done) => { resolve = done; });
    const { session, fetcher } = setup((url) => {
      if (url.endsWith('/me')) return json(staff);
      if (url.endsWith('/logout')) return new Response(null, { status: 204 });
      return delayed;
    });
    await waitFor(() => expect(fetcher.mock.calls.some(([url]) => String(url).startsWith('/api/students'))).toBe(true));
    fireEvent.click(screen.getByRole('button', { name: 'Cerrar sesión' }));
    await screen.findByLabelText('Contraseña');
    await act(async () => { resolve(json(page)); });
    expect(screen.queryByText('Alex River')).not.toBeInTheDocument();
    expect(session.queryClient.getQueryCache().getAll()).toHaveLength(0);
  });
});

describe('staff directory', () => {
  it('keeps list 403 as an authorization error without pretending the session ended', async () => {
    setup((url) => url.endsWith('/me') ? json(staff) : json({}, 403));
    expect(await screen.findByRole('alert')).toHaveTextContent('Esta cuenta no tiene acceso');
    expect(screen.getByRole('button', { name: 'Cerrar sesión' })).toBeVisible();
    expect(screen.queryByLabelText('Contraseña')).not.toBeInTheDocument();
  });

  it('does not show the previous filter result while a new filter is loading', async () => {
    let resolve!: (response: Response) => void;
    const delayed = new Promise<Response>((done) => { resolve = done; });
    setup((url) => url.endsWith('/me') ? json(staff) : url.includes('activo=false') ? delayed : json(page));
    await screen.findByText('Alex River');
    fireEvent.change(screen.getByLabelText('Estado del alumno'), { target: { value: 'false' } });
    expect(await screen.findByText('Cargando alumnos…')).toBeVisible();
    expect(screen.queryByText('Alex River')).not.toBeInTheDocument();
    await act(async () => { resolve(json({ ...page, items: [], totalCount: 0 })); });
    expect(await screen.findByText('No se encontraron alumnos')).toBeVisible();
  });

  it('sends server pagination and resets the page when search or state changes', async () => {
    const urls: string[] = [];
    setup((url) => {
      if (url.endsWith('/me')) return json(staff);
      urls.push(url);
      return json({ ...page, page: Number(new URL(url, 'https://localhost').searchParams.get('page')) });
    });
    await screen.findByText('Alex River');
    fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' }));
    await waitFor(() => expect(urls.at(-1)).toContain('page=2'));
    await screen.findByText('Alex River');
    fireEvent.change(screen.getByLabelText('Buscar alumnos'), { target: { value: '  Alex  ' } });
    fireEvent.click(screen.getByRole('button', { name: 'Buscar' }));
    await waitFor(() => expect(urls.at(-1)).toContain('search=Alex'));
    expect(urls.at(-1)).toContain('page=1');
    fireEvent.change(screen.getByLabelText('Estado del alumno'), { target: { value: 'false' } });
    await waitFor(() => expect(urls.at(-1)).toContain('activo=false'));
    expect(urls.at(-1)).toContain('page=1');
    expect(urls.every((url) => !url.includes('gymId'))).toBe(true);
  });

  it('shows a real empty result and recovers from a network failure through Retry', async () => {
    let fail = true;
    setup((url) => {
      if (url.endsWith('/me')) return json(staff);
      if (fail) throw new TypeError('internal network information');
      return json({ ...page, items: [], totalCount: 0 });
    });
    expect(await screen.findByRole('alert')).toHaveTextContent('No se pudieron cargar los alumnos');
    expect(screen.queryByText('internal network information')).not.toBeInTheDocument();
    fail = false;
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar' }));
    expect(await screen.findByText('No se encontraron alumnos')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Página siguiente' })).toBeDisabled();
  });
});
