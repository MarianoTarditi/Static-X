import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useSession } from '@/app/SessionProvider';
import { accountKey } from '@/app/session';
import { ApiError, errorMessage } from '@/lib/http';
import { GUID } from '@/lib/keys';

/* Personal account: display name (/api/account/profile), login sessions (/api/account/sessions) and verified
   sign-in email changes (/api/account/login-email/*). None of them depends on the selected gym. */

/** AccountSessionResponse: UTC instants; `isCurrent` marks the caller's own session. */
export interface AccountSession { id: string; createdAt: string; expiresAt: string; isCurrent: boolean }

/** Sessions are listed 20 at a time, newest first (Docs/AccountSessions.md). */
export const SESSION_PAGE_SIZE = 20;
/** PersonalProfileRequest: up to 100 characters without control characters; empty clears it. */
export const DISPLAY_NAME_MAX = 100;
/** Same length bound the API applies to invitation and account addresses. */
export const EMAIL_MAX = 256;

const instant = (value: unknown) => {
  if (typeof value !== 'string' || Number.isNaN(Date.parse(value))) throw new Error('Invalid timestamp');
  return value;
};

export function parseSession(value: unknown): AccountSession {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid session');
  const s = value as Record<string, unknown>;
  if (typeof s.id !== 'string' || !GUID.test(s.id) || typeof s.isCurrent !== 'boolean') throw new Error('Invalid session');
  return { id: s.id.toLowerCase(), createdAt: instant(s.createdAt), expiresAt: instant(s.expiresAt), isCurrent: s.isCurrent };
}

export function parseSessions(value: unknown): AccountSession[] {
  if (!Array.isArray(value) || value.length > SESSION_PAGE_SIZE) throw new Error('Invalid sessions');
  return value.map(parseSession);
}

/** PersonalProfileResponse: `displayName` is null when the person has not set one. */
export function parseDisplayName(value: unknown): string | null {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid profile');
  const name = (value as Record<string, unknown>).displayName;
  if (name === null || name === undefined) return null;
  if (typeof name !== 'string' || name.length > DISPLAY_NAME_MAX) throw new Error('Invalid profile');
  return name;
}

/** PersonalProfileResponse: display name plus the person's first and last name (empty when never set). */
export interface PersonalProfile { displayName: string | null; firstName: string; lastName: string }

/** PersonNameResponse / name fields: each at most 100 characters; missing fields read as empty. */
export function parsePersonName(value: unknown): { firstName: string; lastName: string } {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Invalid name');
  const v = value as Record<string, unknown>;
  const read = (field: unknown) => {
    if (field === null || field === undefined) return '';
    if (typeof field !== 'string' || field.length > DISPLAY_NAME_MAX) throw new Error('Invalid name');
    return field;
  };
  return { firstName: read(v.firstName), lastName: read(v.lastName) };
}

export function parsePersonalProfile(value: unknown): PersonalProfile {
  return { displayName: parseDisplayName(value), ...parsePersonName(value) };
}

/** Control characters are rejected by the API; checked here so the form can explain it. */
export const hasControlCharacters = (value: string) =>
  Array.from(value).some((character) => { const code = character.charCodeAt(0); return code < 32 || (code >= 127 && code < 160); });

function useIdentityKey() {
  const { state } = useSession();
  return state.status === 'authenticated' ? accountKey(state.account) : [];
}

/** The person's display name (independent of the selected gym). */
export function usePersonalProfile() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useQuery({
    queryKey: ['account', 'profile', ...identity],
    queryFn: async ({ signal }) => parsePersonalProfile(await session.privateGet('/account/profile', signal)),
  });
}

/** Saves the display name (CSRF PUT; `null` clears it) and stores the persisted value the API returns. */
export function useSavePersonalProfile() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async (displayName: string | null) => parseDisplayName(await session.privatePut('/account/profile', { displayName })),
    onSuccess: (saved) => queryClient.setQueryData<PersonalProfile>(['account', 'profile', ...identity],
      (current) => ({ firstName: current?.firstName ?? '', lastName: current?.lastName ?? '', displayName: saved })),
  });
}

/** Saves the person's own first and last name (CSRF PUT /api/account/profile/name). */
export function useSavePersonalName() {
  const { session } = useSession();
  const queryClient = useQueryClient();
  const identity = useIdentityKey();
  return useMutation({
    mutationFn: async (input: { firstName: string; lastName: string }) => parsePersonName(await session.privatePut('/account/profile/name', input)),
    onSuccess: (saved) => queryClient.setQueryData<PersonalProfile>(['account', 'profile', ...identity],
      (current) => ({ displayName: current?.displayName ?? null, ...saved })),
  });
}

/** Active login sessions, newest first, paged by 20; a short page ends the list. */
export function useAccountSessions() {
  const { session } = useSession();
  const identity = useIdentityKey();
  return useInfiniteQuery({
    queryKey: ['account', 'sessions', ...identity],
    initialPageParam: 1,
    queryFn: async ({ pageParam, signal }) => parseSessions(await session.privateGet(`/account/sessions?page=${pageParam}`, signal)),
    getNextPageParam: (last, pages) => (last.length === SESSION_PAGE_SIZE ? pages.length + 1 : undefined),
  });
}

/** Requests a verification code at the new address (CSRF; limited to five requests per 15 minutes). */
export function useRequestLoginEmailChange() {
  const { session } = useSession();
  return useMutation({
    mutationFn: async (input: { newEmail: string; currentPassword: string }) => {
      await session.privatePost('/account/login-email/request', input);
    },
  });
}

/** A live, unaccepted invitation and an address already in use both answer 409 with no machine-readable detail. */
const EMAIL_CONFLICT = 'No podemos usar ese correo. Si tenés una invitación pendiente a un gimnasio, aceptala o pedí que la cancelen antes de cambiar el correo. Si no, puede que el correo ya esté en uso.';

export function requestEmailError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 400) return 'Revisá el correo nuevo y tu contraseña actual.';
    if (error.status === 409) return EMAIL_CONFLICT;
    if (error.status === 429) return 'Pediste muchos códigos seguidos. Esperá 15 minutos y probá de nuevo.';
    if (error.status === 503) return 'No pudimos enviar el código en este momento. Probá de nuevo en unos minutos.';
  }
  return errorMessage(error);
}

export function confirmEmailError(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 400) return 'El código no es válido o ya venció. Revisalo o pedí uno nuevo.';
    if (error.status === 409) return EMAIL_CONFLICT;
    if (error.status === 503) return 'No pudimos confirmar el cambio en este momento. Probá de nuevo en unos minutos.';
    if (error.status < 500) return errorMessage(error);
  }
  // A lost response may hide a confirmed change, which also closes this session.
  return 'No sabemos si el cambio se confirmó. Si al seguir te pide ingresar, usá tu correo nuevo.';
}

export function profileError(error: unknown): string {
  if (error instanceof ApiError && error.status === 400) return `Ingresá un nombre de hasta ${DISPLAY_NAME_MAX} caracteres, sin símbolos especiales.`;
  return errorMessage(error);
}

export function personNameError(error: unknown): string {
  if (error instanceof ApiError && error.status === 400) return `Ingresá nombre y apellido de hasta ${DISPLAY_NAME_MAX} caracteres, sin símbolos especiales.`;
  return errorMessage(error);
}
