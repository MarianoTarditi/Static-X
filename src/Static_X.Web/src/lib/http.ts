/** Allowlisted machine-readable problem codes; any other server problem type is ignored. */
export type ApiErrorCode =
  | 'routine-name-taken'
  | 'weekly-booking-limit'
  | 'payment-tariff-missing'
  | 'payment-student-inactive'
  | 'payment-date-out-of-range'
  | 'payment-preview-stale'
  | 'payment-idempotency-conflict'
  | 'student-email-conflict'
  | 'student-dni-conflict'
  | 'password-rejected'
  | 'account-unenrolled'
  | 'email-registered';

/** Error raised for any non-success status, with an allowlisted code when recognized. */
export class ApiError extends Error {
  readonly status: number;

  constructor(status: number, readonly code?: ApiErrorCode) {
    super(`HTTP ${status}`);
    this.name = 'ApiError';
    this.status = status;
  }
}

/** Problem `type` URNs accepted per path prefix and status; the code is trusted only within that scope. */
const PROBLEM_CODES: readonly { type: string; code: ApiErrorCode; prefix: string; status: number }[] = [
  { type: 'urn:static-x:routine-name-taken', code: 'routine-name-taken', prefix: '/students/', status: 409 },
  { type: 'urn:static-x:weekly-booking-limit', code: 'weekly-booking-limit', prefix: '/student/me/classes/', status: 409 },
  { type: 'urn:static-x:payment-tariff-missing', code: 'payment-tariff-missing', prefix: '/payments/', status: 409 },
  { type: 'urn:static-x:payment-student-inactive', code: 'payment-student-inactive', prefix: '/payments/', status: 409 },
  { type: 'urn:static-x:payment-date-out-of-range', code: 'payment-date-out-of-range', prefix: '/payments/', status: 400 },
  { type: 'urn:static-x:payment-preview-stale', code: 'payment-preview-stale', prefix: '/payments/', status: 409 },
  { type: 'urn:static-x:payment-idempotency-conflict', code: 'payment-idempotency-conflict', prefix: '/payments/', status: 409 },
  { type: 'urn:static-x:student-email-conflict', code: 'student-email-conflict', prefix: '/accounts/invitations', status: 409 },
  { type: 'urn:static-x:student-dni-conflict', code: 'student-dni-conflict', prefix: '/accounts/invitations', status: 409 },
  { type: 'urn:static-x:student-dni-conflict', code: 'student-dni-conflict', prefix: '/students', status: 409 },
  { type: 'urn:static-x:password-rejected', code: 'password-rejected', prefix: '/account/reset-password', status: 400 },
  { type: 'urn:static-x:password-rejected', code: 'password-rejected', prefix: '/account/activation', status: 400 },
  { type: 'urn:static-x:account-unenrolled', code: 'account-unenrolled', prefix: '/account/login', status: 403 },
  { type: 'urn:static-x:email-registered', code: 'email-registered', prefix: '/gyms/', status: 409 },
];

/** Reads an allowlisted problem code for this path and status; never surfaces server text. */
async function problemCode(path: string, response: Response): Promise<ApiErrorCode | undefined> {
  const candidates = PROBLEM_CODES.filter((entry) => entry.status === response.status && path.startsWith(entry.prefix));
  if (candidates.length === 0 || !response.headers.get('Content-Type')?.startsWith('application/problem+json')) return undefined;
  const problem: unknown = await response.json().catch(() => null);
  if (!problem || typeof problem !== 'object' || !('type' in problem)) return undefined;
  return candidates.find((entry) => entry.type === problem.type)?.code;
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
    throw new ApiError(response.status, await problemCode(path, response));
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
