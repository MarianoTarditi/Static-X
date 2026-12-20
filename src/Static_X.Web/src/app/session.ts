import { clearReceptionWindowStates } from '@/features/reception/floating/windowStorage';
import { QueryClient } from '@tanstack/react-query';
import { ApiError, CSRF_HEADER, errorMessage, request } from '@/lib/http';
import type { RoleValue } from './roles';

export interface Account {
  id: string;
  gymId: number | null;
  email: string;
  role: RoleValue | null;
  isPlatformAdministrator: boolean;
  membershipRevision: string | null;
}
export interface LoginInput { email: string; password: string }
export interface ChangePasswordInput { currentPassword: string; newPassword: string }

export type SessionState =
  | { status: 'pending' }
  | { status: 'error'; message: string }
  | { status: 'anonymous'; busy: boolean; message?: string; notice?: string }
  | { status: 'authenticated'; account: Account; busy: boolean; message?: string };

const GUID = /^(?!00000000-0000-0000-0000-000000000000)[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export const isStaff = (account: Account) => account.gymId !== null && (account.role === 1 || account.role === 2);
export const accountKey = (account: Account) =>
  [account.id, account.gymId, account.role, account.isPlatformAdministrator, account.membershipRevision];

/** Validates the AccountResponse contract; anything unexpected is rejected rather than trusted. */
export function parseAccount(value: unknown): Account {
  if (!value || typeof value !== 'object') throw new Error('Invalid identity');
  const a = value as Record<string, unknown>;
  if (typeof a.id !== 'string' || !a.id.trim() || a.id.length > 450 ||
    Array.from(a.id).some((character) => character.charCodeAt(0) < 32 || character.charCodeAt(0) === 127) ||
    typeof a.email !== 'string' || !a.email.trim() ||
    typeof a.isPlatformAdministrator !== 'boolean' ||
    (a.gymId === null
      ? a.membershipRevision !== null || a.role !== (a.isPlatformAdministrator ? 4 : null)
      : !Number.isSafeInteger(a.gymId) || (a.gymId as number) <= 0 || (a.gymId as number) > 2147483647 ||
        ![1, 2, 3].includes(a.role as number) || typeof a.membershipRevision !== 'string' ||
        !GUID.test(a.membershipRevision))) {
    throw new Error('Invalid identity');
  }
  return {
    id: a.id, email: a.email, role: a.role as Account['role'], gymId: a.gymId as number | null,
    isPlatformAdministrator: a.isPlatformAdministrator, membershipRevision: a.membershipRevision as string | null,
  };
}

const RECONNECT = 'No pudimos confirmar tu sesión. Revisá tu conexión y probá de nuevo.';

/**
 * Owns the cookie session lifecycle: identity transitions cancel in-flight work, clear the query cache and
 * acquire a fresh CSRF token, so data and tokens never cross identities.
 */
export function createSession() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, staleTime: 30_000, refetchOnWindowFocus: false }, mutations: { retry: false } },
  });
  let state: SessionState = { status: 'pending' };
  let started = false;
  let locked = false;
  let epoch = 0;
  let identityAbort = new AbortController();
  let csrf: string | null = null;
  let mutationEpoch: number | null = null;
  const listeners = new Set<() => void>();
  const publish = (next: SessionState) => { state = next; listeners.forEach((notify) => notify()); };

  async function boundary() {
    epoch += 1;
    identityAbort.abort();
    identityAbort = new AbortController();
    csrf = null;
    await queryClient.cancelQueries();
    queryClient.clear();
  }

  async function freshCsrf() {
    csrf = null;
    const response = await request('/account/csrf', { signal: identityAbort.signal });
    const value: unknown = await response.json();
    if (!value || typeof value !== 'object' || !('token' in value) || typeof value.token !== 'string' || !value.token) {
      throw new Error('Missing request token');
    }
    csrf = value.token;
    return csrf;
  }

  async function restore() {
    if (locked) return;
    locked = true;
    publish({ status: 'pending' });
    await boundary();
    let identityConfirmed = false;
    try {
      const response = await request('/account/me', { signal: identityAbort.signal });
      const account = parseAccount(await response.json());
      identityConfirmed = true;
      await freshCsrf();
      publish({ status: 'authenticated', account, busy: false });
    } catch (error) {
      if (!identityConfirmed && error instanceof ApiError && error.status === 401) publish({ status: 'anonymous', busy: false });
      else publish({ status: 'error', message: RECONNECT });
    } finally { locked = false; }
  }

  async function login(input: LoginInput) {
    if (locked || state.status !== 'anonymous') return;
    locked = true;
    publish({ status: 'anonymous', busy: true });
    await boundary();
    let sent = false;
    let identityChanged = false;
    try {
      const token = await freshCsrf();
      sent = true;
      const response = await request('/account/login', {
        method: 'POST', signal: identityAbort.signal,
        headers: { 'Content-Type': 'application/json', [CSRF_HEADER]: token },
        body: JSON.stringify({ email: input.email, password: input.password }),
      });
      identityChanged = true;
      const account = parseAccount(await response.json());
      // An anonymous request token cannot be reused with the new identity.
      await boundary();
      await freshCsrf();
      publish({ status: 'authenticated', account, busy: false });
    } catch (error) {
      csrf = null;
      if (!identityChanged && error instanceof ApiError && [400, 401, 403, 429].includes(error.status)) {
        publish({
          status: 'anonymous', busy: false,
          message: error.code === 'account-unenrolled'
            ? 'Tu cuenta fue dada de baja en el gimnasio. Consultá con la administración.'
            : error.status === 401 || error.status === 400
              ? 'No pudimos iniciar sesión. Revisá el correo y la contraseña.'
              : errorMessage(error),
        });
      } else if (sent) {
        // A lost response may still have set the cookie. Never claim anonymous here.
        publish({ status: 'error', message: RECONNECT });
      } else {
        publish({ status: 'anonymous', busy: false, message: 'No pudimos preparar el inicio de sesión seguro. Revisá tu conexión y probá de nuevo.' });
      }
    } finally { locked = false; }
  }

  async function logout() {
    if (locked || state.status !== 'authenticated') return;
    const account = state.account;
    locked = true;
    publish({ status: 'authenticated', account, busy: true });
    await boundary();
    try {
      const token = await freshCsrf();
      const response = await request('/account/logout', { method: 'POST', headers: { [CSRF_HEADER]: token }, signal: identityAbort.signal });
      if (response.status !== 204) throw new Error('Unexpected sign-out response');
      await boundary();
      // Sign-out is confirmed even if fetching the next anonymous token fails.
      try { await freshCsrf(); } catch { csrf = null; }
      clearReceptionWindowStates();
      publish({ status: 'anonymous', busy: false });
    } catch {
      csrf = null;
      publish({ status: 'authenticated', account, busy: false,
        message: 'No pudimos confirmar el cierre de sesión. Tu sesión puede seguir abierta. Probá de nuevo.' });
    } finally { locked = false; }
  }

  async function privateGet(path: string, signal: AbortSignal) {
    if (state.status !== 'authenticated' || state.busy) throw new Error('Session unavailable');
    const current = epoch;
    const combined = AbortSignal.any([signal, identityAbort.signal]);
    try {
      const response = await request(path, { signal: combined });
      const data: unknown = await response.json();
      if (current !== epoch || combined.aborted) throw new DOMException('Cancelled', 'AbortError');
      return data;
    } catch (error) {
      if (current === epoch && error instanceof ApiError && error.status === 401) {
        // Hide private UI immediately, then cancel and remove all identity-bound data.
        publish({ status: 'anonymous', busy: false, message: 'Tu sesión venció. Ingresá de nuevo.' });
        await boundary();
      }
      throw error;
    }
  }

  async function selectMembership(gymId: number) {
    if (locked || state.status !== 'authenticated' || state.busy || !Number.isSafeInteger(gymId) || gymId <= 0) return;
    const previous = state.account;
    locked = true;
    publish({ status: 'authenticated', account: previous, busy: true });
    await boundary();
    let sent = false;
    try {
      const token = await freshCsrf();
      sent = true;
      const response = await request('/account/memberships/select', {
        method: 'POST', signal: identityAbort.signal,
        headers: { 'Content-Type': 'application/json', [CSRF_HEADER]: token }, body: JSON.stringify({ gymId }),
      });
      const account = parseAccount(await response.json());
      if (account.id !== previous.id || account.gymId !== gymId) throw new Error('Unexpected selection');
      await boundary();
      await freshCsrf();
      publish({ status: 'authenticated', account, busy: false });
    } catch (error) {
      csrf = null;
      if (!sent || (error instanceof ApiError && [400, 403, 404].includes(error.status))) {
        try {
          await freshCsrf();
          publish({ status: 'authenticated', account: previous, busy: false,
            message: 'Ese gimnasio no está disponible. Puede estar suspendido o tu acceso cambió. Actualizá la lista y probá de nuevo.' });
        } catch {
          publish({ status: 'error', message: RECONNECT });
        }
      } else {
        // Even a failed selection response may follow a cookie change. Explicitly restore before exposing data.
        publish({ status: 'error', message: 'No pudimos confirmar el cambio de gimnasio. Probá de nuevo para ver tu sesión actual.' });
      }
    } finally { locked = false; }
  }

  /**
   * CSRF-protected JSON write; with `accept`, the successful response body is returned as a Blob (file download).
   * `extraHeaders` carries contract headers such as a revision precondition; it can never replace the CSRF token.
   */
  async function privateWrite(path: string, method: 'POST' | 'PUT' | 'PATCH' | 'DELETE', body: unknown, accept?: string,
    extraHeaders?: Record<string, string>) {
    if (state.status !== 'authenticated' || state.busy || !csrf) throw new Error('Session unavailable');
    const current = epoch;
    if (mutationEpoch === current) throw new Error('An operation is already in flight');
    mutationEpoch = current;
    const signal = identityAbort.signal;
    try {
      const headers: Record<string, string> = { ...extraHeaders, [CSRF_HEADER]: csrf };
      if (body !== undefined) headers['Content-Type'] = 'application/json';
      if (accept) headers.Accept = accept;
      const response = await request(path, { method, signal, headers, ...(body === undefined ? {} : { body: JSON.stringify(body) }) });
      const data: unknown = accept ? await response.blob() : response.status === 204 ? undefined : await response.json();
      if (current !== epoch || signal.aborted) throw new DOMException('Cancelled', 'AbortError');
      return data;
    } catch (error) {
      if (current !== epoch || signal.aborted) throw new DOMException('Cancelled', 'AbortError');
      if (error instanceof ApiError && error.status === 401) {
        publish({ status: 'error', message: 'Confirmá tu sesión antes de seguir.' });
        await boundary();
      }
      throw error;
    } finally { if (mutationEpoch === current) mutationEpoch = null; }
  }

  /**
   * CSRF-protected upload with progress (XMLHttpRequest: fetch cannot report upload progress): multipart for FormData,
   * raw `application/octet-stream` bytes for a Blob. Shares the single in-flight write guard and identity epoch of JSON
   * writes and aborts on any identity change.
   */
  async function privateUpload(path: string, method: 'POST' | 'PUT', form: FormData | Blob, onProgress?: (fraction: number) => void) {
    if (state.status !== 'authenticated' || state.busy || !csrf) throw new Error('Session unavailable');
    const current = epoch;
    if (mutationEpoch === current) throw new Error('An operation is already in flight');
    mutationEpoch = current;
    const signal = identityAbort.signal;
    const token = csrf;
    try {
      const data = await new Promise<unknown>((resolve, reject) => {
        const xhr = new XMLHttpRequest();
        const onAbort = () => xhr.abort();
        signal.addEventListener('abort', onAbort, { once: true });
        const done = () => signal.removeEventListener('abort', onAbort);
        xhr.open(method, `/api${path}`);
        xhr.setRequestHeader('Accept', 'application/json');
        xhr.setRequestHeader(CSRF_HEADER, token);
        if (!(form instanceof FormData)) xhr.setRequestHeader('Content-Type', 'application/octet-stream');
        xhr.upload.onprogress = (event) => { if (event.lengthComputable && event.total > 0) onProgress?.(event.loaded / event.total); };
        xhr.onload = () => {
          done();
          // Server error bodies are deliberately never read.
          if (xhr.status < 200 || xhr.status >= 300) { reject(new ApiError(xhr.status)); return; }
          try { resolve(xhr.status === 204 || !xhr.responseText ? undefined : JSON.parse(xhr.responseText)); }
          catch { reject(new Error('Invalid response')); }
        };
        xhr.onerror = () => { done(); reject(new TypeError('Network error')); };
        xhr.onabort = () => { done(); reject(new DOMException('Cancelled', 'AbortError')); };
        xhr.send(form);
      });
      if (current !== epoch || signal.aborted) throw new DOMException('Cancelled', 'AbortError');
      return data;
    } catch (error) {
      if (current !== epoch || signal.aborted) throw new DOMException('Cancelled', 'AbortError');
      if (error instanceof ApiError && error.status === 401) {
        publish({ status: 'error', message: 'Confirmá tu sesión antes de seguir.' });
        await boundary();
      }
      throw error;
    } finally { if (mutationEpoch === current) mutationEpoch = null; }
  }

  /** Ends the local session after the server confirmed it revoked this cookie, clearing every identity-bound datum. */
  async function endRevokedSession(notice: string) {
    locked = true;
    try {
      await boundary();
      try { await freshCsrf(); } catch { csrf = null; }
      publish({ status: 'anonymous', busy: false, notice });
    } finally { locked = false; }
  }

  /** Changes the password; the API signs the person out everywhere, so the session ends here too. */
  async function changePassword(input: ChangePasswordInput) {
    await privateWrite('/account/change-password', 'POST', input);
    await endRevokedSession('Cambiaste tu contraseña. Ingresá con la nueva.');
  }

  /** Closes one own login session (CSRF DELETE); closing the current one also ends the session here. */
  async function revokeSession(id: string, current: boolean) {
    await privateWrite(`/account/sessions/${encodeURIComponent(id)}`, 'DELETE', undefined);
    if (current) await endRevokedSession('Cerraste la sesión de este dispositivo.');
  }

  /** Confirms the verified sign-in email; the API revokes every earlier session, so the person signs in again. */
  async function confirmLoginEmail(code: string, newEmail: string) {
    await privateWrite('/account/login-email/confirm', 'POST', { code });
    await endRevokedSession(`Confirmaste tu nuevo correo. Ingresá con ${newEmail}.`);
  }

  return {
    queryClient, restore, login, logout, privateGet, selectMembership, changePassword, revokeSession, confirmLoginEmail,
    privatePost: (path: string, body: unknown) => privateWrite(path, 'POST', body),
    privatePut: (path: string, body: unknown) => privateWrite(path, 'PUT', body),
    privatePatch: (path: string, body?: unknown) => privateWrite(path, 'PATCH', body),
    privateDelete: (path: string) => privateWrite(path, 'DELETE', undefined),
    /** CSRF-protected write with contract headers (for example `X-Class-Revision`); `body` undefined sends no body. */
    privateWriteWithHeaders: (path: string, method: 'POST' | 'PUT', body: unknown, headers: Record<string, string>) =>
      privateWrite(path, method, body, undefined, headers),
    /** CSRF-protected JSON POST whose successful response is a file (for example an Excel export). */
    privateDownload: async (path: string, body: unknown, accept: string) =>
      // With `accept`, privateWrite always resolves to `response.blob()`.
      (await privateWrite(path, 'POST', body, accept)) as Blob,
    privateUpload,
    getEpoch: () => epoch,
    start: () => { if (!started) { started = true; void restore(); } },
    getSnapshot: () => state,
    subscribe: (notify: () => void) => { listeners.add(notify); return () => { listeners.delete(notify); }; },
  };
}

export type Session = ReturnType<typeof createSession>;
