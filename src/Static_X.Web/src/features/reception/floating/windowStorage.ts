/** Legacy global key (pre person/gym scoping); ignored and removed on sight. */
export const RECEPTION_WINDOW_KEY = 'sx.receptionWindow';

/** Window state is scoped to the person and the selected gym so it never leaks across accounts or gyms. */
export const receptionWindowKey = (personId: string, gymId: number | null) => `${RECEPTION_WINDOW_KEY}:${personId}:${gymId ?? 'none'}`;

/** Removes every persisted reception window state (legacy and scoped); called on sign-out. */
export function clearReceptionWindowStates() {
  try {
    const keys: string[] = [];
    for (let index = 0; index < window.localStorage.length; index += 1) {
      const key = window.localStorage.key(index);
      if (key === RECEPTION_WINDOW_KEY || key?.startsWith(`${RECEPTION_WINDOW_KEY}:`)) keys.push(key);
    }
    keys.forEach((key) => window.localStorage.removeItem(key));
  } catch { /* storage unavailable */ }
}
