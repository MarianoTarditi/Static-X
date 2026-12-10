import { protectedPost } from '@/lib/http';

/** POST /api/account/forgot-password — always 202 for valid input; reveals nothing about the account. */
export async function requestPasswordReset(email: string) {
  await protectedPost('/account/forgot-password', { email });
}

/** POST /api/account/reset-password with the opaque envelope from `#reset-password=`. */
export async function resetPassword(token: string, newPassword: string) {
  await protectedPost('/account/reset-password', { token, newPassword });
}

/** POST /api/account/activation — anonymous activation that sets the first password; does not sign in. */
export async function activateAccount(token: string, password: string): Promise<number> {
  const response = await protectedPost('/account/activation', { token, password });
  const body: unknown = await response.json();
  const gymId = body && typeof body === 'object' ? (body as Record<string, unknown>).gymId : undefined;
  if (!Number.isSafeInteger(gymId) || (gymId as number) <= 0) throw new Error('Invalid activation response');
  return gymId as number;
}
