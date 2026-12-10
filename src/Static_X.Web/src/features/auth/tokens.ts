/** In-memory stash so a token read from the fragment survives re-renders (and StrictMode) but never touches storage. */
const stash = new Map<string, string>();

/**
 * Reads a bearer token from `#<prefix>=<token>` and immediately removes the fragment from the address bar.
 * When the fragment is already gone, returns the token taken earlier in this page lifetime, if any.
 */
export function takeFragmentToken(prefix: string, isValid: (value: string) => boolean): string | null {
  const fragment = window.location.hash;
  try {
    if (fragment) window.history.replaceState(window.history.state, '', window.location.pathname);
    if (!fragment.startsWith(`#${prefix}=`)) return stash.get(prefix) ?? null;
    const value = decodeURIComponent(fragment.slice(prefix.length + 2));
    if (!isValid(value)) { stash.delete(prefix); return null; }
    stash.set(prefix, value);
    return value;
  } catch {
    // Never enable submission if the URL cannot be scrubbed or decoded.
    stash.delete(prefix);
    return null;
  }
}

/** Forgets a stashed token after it was used or rejected. */
export function forgetFragmentToken(prefix: string) {
  stash.delete(prefix);
}

export const ACTIVATION_PREFIX = 'activation';
export const RESET_PREFIX = 'reset-password';
export const isActivationToken = (value: string) => /^[a-f\d]{64}$/i.test(value);
export const isResetToken = (value: string) => value.length > 0 && value.length <= 4096 && !/\s/.test(value);
