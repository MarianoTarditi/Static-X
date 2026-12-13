/** Error raised for any non-success status, with an allowlisted code when recognized. */
export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, readonly code?: 'weekly-booking-limit') {
    super(`HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
  }
}

export const CSRF_HEADER = 'X-CSRF-TOKEN';

/** Same-origin JSON request to the API. Throws ApiError for non-2xx responses. */
export async function request(path: string, init: RequestInit = {}): Promise<Response> {
  const headers = new Headers(init.headers);
  if (!headers.has('Accept')) headers.set('Accept', 'application/json');
  const response = await fetch(`/api${path}`, {
    ...init,
    credentials: 'same-origin',
    cache: 'no-store',
    redirect: 'error',
    headers,
  });
  if (!response.ok) {
    if (response.status === 409 && path.startsWith('/student/me/classes/') && response.headers.get('Content-Type')?.startsWith('application/problem+json')) {
      const problem: unknown = await response.json().catch(() => null);
      if (problem && typeof problem === 'object' && 'type' in problem && problem.type === 'urn:static-x:weekly-booking-limit')
        throw new ApiError(409, 'weekly-booking-limit');
    }
    throw new ApiError(response.status);
  }
  return response;
}

/** Fetches the antiforgery request token for the current identity. */
export async function fetchCsrfToken(signal?: AbortSignal): Promise<string> {
  const response = await request('/account/csrf', { signal });
  const value: unknown = await response.json();
  if (!value || typeof value !== 'object' || !('token' in value) || typeof value.token !== 'string' || !value.token) {
    throw new Error('Missing request token');
  }
  return value.token;
}

/** Sends a CSRF-protected JSON POST that does not depend on the signed-in identity (recovery, activation). */
export async function protectedPost(path: string, body: unknown, signal?: AbortSignal): Promise<Response> {
  const token = await fetchCsrfToken(signal);
  return request(path, {
    method: 'POST',
    signal,
    referrerPolicy: 'no-referrer',
    headers: { 'Content-Type': 'application/json', [CSRF_HEADER]: token },
    body: JSON.stringify(body),
  });
}

export const isAbort = (error: unknown) => error instanceof DOMException && error.name === 'AbortError';

/** Maps any failure to a safe Spanish message. Server or framework text is never shown. */
export function errorMessage(error: unknown, fallback = 'No pudimos completar la acción. Probá de nuevo en un momento.'): string {
  if (error instanceof ApiError) {
    switch (error.status) {
      case 400: return 'Revisá los datos ingresados y probá de nuevo.';
      case 401: return 'Tu sesión venció. Ingresá de nuevo.';
      case 403: return 'Tu cuenta no tiene permiso para hacer esto.';
      case 404: return 'No encontramos lo que buscabas. Puede que ya no exista.';
      case 409: return 'Ya existe un registro con esos datos o cambió mientras lo editabas.';
      case 429: return 'Hiciste muchos intentos seguidos. Esperá unos minutos y probá de nuevo.';
      case 402: return 'El acceso está pausado hasta registrar el pago de la cuota.';
      case 503: return 'El servicio no está disponible en este momento. Probá de nuevo en unos minutos.';
      default: return error.status >= 500 ? 'Algo falló de nuestro lado. Probá de nuevo en unos minutos.' : fallback;
    }
  }
  if (error instanceof TypeError) return 'No hay conexión con el servidor. Revisá tu conexión y probá de nuevo.';
  return fallback;
}
