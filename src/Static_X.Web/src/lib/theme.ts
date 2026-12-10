import { useCallback, useSyncExternalStore } from 'react';

export type Theme = 'light' | 'dark';
export const THEME_STORAGE_KEY = 'static-x-theme';

const listeners = new Set<() => void>();

/** Reads the active theme from the root element; light is the default. */
export function getTheme(): Theme {
  return document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light';
}

/** Applies a theme immediately and persists it on this device when storage is available. */
export function setTheme(theme: Theme) {
  document.documentElement.dataset.theme = theme;
  try {
    window.localStorage.setItem(THEME_STORAGE_KEY, theme);
  } catch {
    // Storage may be unavailable; the choice still applies for this session.
  }
  listeners.forEach((notify) => notify());
}

/** Restores the stored theme (index.html already does this before paint). */
export function initTheme() {
  let stored: string | null = null;
  try { stored = window.localStorage.getItem(THEME_STORAGE_KEY); } catch { stored = null; }
  document.documentElement.dataset.theme = stored === 'dark' ? 'dark' : 'light';
}

function subscribe(notify: () => void) {
  listeners.add(notify);
  return () => { listeners.delete(notify); };
}

export function useTheme(): [Theme, (theme: Theme) => void] {
  const theme = useSyncExternalStore(subscribe, getTheme, () => 'light' as Theme);
  return [theme, useCallback((next: Theme) => setTheme(next), [])];
}
