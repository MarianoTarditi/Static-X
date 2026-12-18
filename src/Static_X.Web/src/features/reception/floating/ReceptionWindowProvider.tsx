import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { ReceptionWindow } from './ReceptionWindow';

export const RECEPTION_WINDOW_KEY = 'sx.receptionWindow';

export interface WindowPosition { x: number; y: number }
export interface ReceptionWindowState { open: boolean; minimized: boolean; position: WindowPosition | null }

interface ReceptionWindowApi extends ReceptionWindowState {
  openWindow: () => void;
  closeWindow: () => void;
  toggleMinimized: () => void;
  moveTo: (position: WindowPosition) => void;
}

const CLOSED: ReceptionWindowState = { open: false, minimized: false, position: null };
const Context = createContext<ReceptionWindowApi | null>(null);

/** Reads the persisted window state, ignoring malformed or unavailable storage. */
export function readWindowState(): ReceptionWindowState {
  try {
    const raw = window.localStorage.getItem(RECEPTION_WINDOW_KEY);
    if (!raw) return CLOSED;
    const value = JSON.parse(raw) as Partial<ReceptionWindowState>;
    const position = value.position && Number.isFinite(value.position.x) && Number.isFinite(value.position.y)
      ? { x: value.position.x, y: value.position.y } : null;
    return { open: value.open === true, minimized: value.minimized === true, position };
  } catch {
    return CLOSED;
  }
}

function writeWindowState(state: ReceptionWindowState) {
  try { window.localStorage.setItem(RECEPTION_WINDOW_KEY, JSON.stringify(state)); } catch { /* storage unavailable */ }
}

/**
 * Owns the floating reception-mode window at the app-shell level so it survives route changes.
 * The window renders only for staff accounts, the same rule that guards reception mode.
 */
export function ReceptionWindowProvider({ children }: { children: ReactNode }) {
  const account = useAccount();
  const allowed = access.staff(account);
  const [state, setState] = useState<ReceptionWindowState>(readWindowState);

  useEffect(() => { writeWindowState(state); }, [state]);

  const openWindow = useCallback(() => setState((current) => ({ ...current, open: true, minimized: false })), []);
  const closeWindow = useCallback(() => setState((current) => ({ ...current, open: false, minimized: false })), []);
  const toggleMinimized = useCallback(() => setState((current) => ({ ...current, minimized: !current.minimized })), []);
  const moveTo = useCallback((position: WindowPosition) => setState((current) => ({ ...current, position })), []);

  const api = useMemo(() => ({ ...state, openWindow, closeWindow, toggleMinimized, moveTo }),
    [state, openWindow, closeWindow, toggleMinimized, moveTo]);

  return (
    <Context.Provider value={api}>
      {children}
      {allowed && state.open ? <ReceptionWindow /> : null}
    </Context.Provider>
  );
}

export function useReceptionWindow(): ReceptionWindowApi {
  const value = useContext(Context);
  if (!value) throw new Error('useReceptionWindow must be used inside ReceptionWindowProvider.');
  return value;
}
