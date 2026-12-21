import type { Account } from './session';
import { Role } from './roles';

/** Landing route after sign-in or when visiting "/" (see Docs/WebAccess.md). */
export function homePath(account: Account): string {
  if (account.isPlatformAdministrator) return '/gyms';
  if (account.gymId === null) return '/memberships';
  if (account.role === Role.Trainer) return '/dashboard';
  if (account.role === Role.GymAdmin) return '/students';
  return '/app';
}

/** Only same-app relative paths are honoured as post-login destinations. */
export function safeNext(value: unknown): string | null {
  if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//') || value.includes('\\')) return null;
  if (value === '/login' || value.startsWith('/login?')) return null;
  return value;
}
