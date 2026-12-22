import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { useAccount } from '@/app/SessionProvider';
import { Action, Module } from '@/features/access-control/api';
import { useCan } from '@/features/access-control/useCan';
import { ReceptionWindow } from './ReceptionWindow';
import { RECEPTION_WINDOW_KEY, receptionWindowKey } from './windowStorage';

export { RECEPTION_WINDOW_KEY, receptionWindowKey, clearReceptionWindowStates } from './windowStorage';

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
export function readWindowState(key: string): ReceptionWindowState {
  try {
    window.localStorage.removeItem(RECEPTION_WINDOW_KEY);
    const raw = window.localStorage.getItem(key);
    if (!raw) return CLOSED;
    const value = JSON.parse(raw) as Partial<ReceptionWindowState>;
    const position = value.position && Number.isFinite(value.position.x) && Number.isFinite(value.position.y)
      ? { x: value.position.x, y: value.position.y } : null;
    return { open: value.open === true, minimized: value.minimized === true, position };
  } catch {
    return CLOSED;
  }
}

function writeWindowState(key: string, state: ReceptionWindowState) {
  try { window.localStorage.setItem(key, JSON.stringify(state)); } catch { /* storage unavailable */ }
}

/**
 * Owns the floating reception-mode window at the app-shell level so it survives route changes.
 * The window renders only for staff who can record entries, the same rule that guards reception mode.
 */
export function ReceptionWindowProvider({ children }: { children: ReactNode }) {
  const account = useAccount();
  const allowed = useCan().can(Module.Reception, Action.Create);
  const key = receptionWindowKey(account.id, account.gymId);
  const [scoped, setScoped] = useState(() => ({ key, state: readWindowState(key) }));
  // Switching person or gym reloads that scope's own state instead of carrying the previous one over.
  const current = scoped.key === key ? scoped : { key, state: readWindowState(key) };
  if (current !== scoped) setScoped(current);
  const state = current.state;
  const setState = useCallback((update: (previous: ReceptionWindowState) => ReceptionWindowState) =>
    setScoped((previous) => ({ key: previous.key, state: update(previous.state) })), []);

  useEffect(() => { writeWindowState(scoped.key, scoped.state); }, [scoped]);

  const openWindow = useCallback(() => setState((current) => ({ ...current, open: true, minimized: false })), [setState]);
  const closeWindow = useCallback(() => setState((current) => ({ ...current, open: false, minimized: false })), [setState]);
  const toggleMinimized = useCallback(() => setState((current) => ({ ...current, minimized: !current.minimized })), [setState]);
  const moveTo = useCallback((position: WindowPosition) => setState((current) => ({ ...current, position })), [setState]);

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
