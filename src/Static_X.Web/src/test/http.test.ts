import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, CSRF_HEADER, errorMessage, protectedPost, request } from '@/lib/http';
import { empty, json, mockApi } from './api-mock';

afterEach(() => { vi.unstubAllGlobals(); });

describe('http client', () => {
  it('prefixes /api, keeps same-origin credentials and rejects non-2xx with ApiError', async () => {
    const { fetchMock } = mockApi({ 'GET /api/students': () => json({}, 403) });
    await expect(request('/students')).rejects.toMatchObject({ name: 'ApiError', status: 403 });
    const [url, init] = fetchMock.mock.calls[0]!;
    expect(url).toBe('/api/students');
    expect(init).toMatchObject({ credentials: 'same-origin', cache: 'no-store', redirect: 'error' });
  });

  it('sends the CSRF token from GET /api/account/csrf on protected posts', async () => {
    const { calls } = mockApi({
      'GET /api/account/csrf': () => json({ token: 'csrf-123' }),
      'POST /api/account/forgot-password': () => empty(202),
    });
    await protectedPost('/account/forgot-password', { email: 'ana@example.com' });
    expect(calls.map((call) => `${call.method} ${call.path}`)).toEqual(['GET /api/account/csrf', 'POST /api/account/forgot-password']);
    expect(calls[1]!.headers.get(CSRF_HEADER)).toBe('csrf-123');
    // English machine contract: JSON property names are not translated.
    expect(calls[1]!.body).toEqual({ email: 'ana@example.com' });
  });

  it('fails closed when the CSRF response has no token', async () => {
    mockApi({ 'GET /api/account/csrf': () => json({}) });
    await expect(protectedPost('/account/forgot-password', {})).rejects.toThrow('Missing request token');
  });
});

describe('errorMessage', () => {
  it('maps statuses to safe Spanish copy and never echoes server text', () => {
    expect(errorMessage(new ApiError(401))).toBe('Tu sesión venció. Ingresá de nuevo.');
    expect(errorMessage(new ApiError(429))).toMatch(/^Hiciste muchos intentos/);
    expect(errorMessage(new ApiError(500))).toBe('Algo falló de nuestro lado. Probá de nuevo en unos minutos.');
    expect(errorMessage(new TypeError('Failed to fetch'))).toMatch(/^No hay conexión/);
    expect(errorMessage(new Error('Internal stack trace'), 'Fallback en español.')).toBe('Fallback en español.');
  });
});
