import { vi } from 'vitest';

export interface RecordedCall { method: string; path: string; headers: Headers; body: unknown }
type Handler = (call: RecordedCall) => Response | Promise<Response>;

export const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
export const empty = (status = 204) => new Response(null, { status });

/** Installs a fetch mock keyed by "METHOD /api/path" (query string excluded) and records every call. */
export function mockApi(handlers: Record<string, Handler>) {
  const calls: RecordedCall[] = [];
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const url = new URL(String(input), 'https://localhost');
    const method = (init.method ?? 'GET').toUpperCase();
    const call: RecordedCall = {
      method, path: `${url.pathname}${url.search}`, headers: new Headers(init.headers),
      body: typeof init.body === 'string' ? JSON.parse(init.body) : undefined,
    };
    calls.push(call);
    const handler = handlers[`${method} ${url.pathname}`];
    if (!handler) return empty(404);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return { calls, fetchMock };
}

export const ADMIN = {
  id: 'person-1', gymId: 7, email: 'agus@example.com', role: 1, isPlatformAdministrator: false,
  membershipRevision: '6f1c2c1e-8a4b-4c55-9a0e-2b7f3d9a1c11',
};

/** Every pair of the permission catalog, for trainers whose groups are not what the test is about. */
export const ALL_PERMISSIONS = Object.entries({ 1: [1], 2: [1, 2], 3: [1, 2, 3], 4: [1, 2, 3, 4], 5: [1, 2, 4], 6: [1] })
  .flatMap(([module, actions]) => actions.map((action) => ({ module: Number(module), action })));
