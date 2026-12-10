import { createContext, useCallback, useContext, useMemo, useRef, useState, type ReactNode } from 'react';
import { Icon, type IconName } from './Icon';
import styles from './Toast.module.css';

export type ToastTone = 'success' | 'warning' | 'danger' | 'info';
export interface ToastInput {
  tone: ToastTone;
  title: string;
  description?: string;
  action?: { label: string; onAction: () => void };
  /** Milliseconds before closing; defaults to 6 s (10 s when there is an action). */
  duration?: number;
}
interface ToastItem extends ToastInput { id: number }

const ICON: Record<ToastTone, IconName> = { success: 'success', warning: 'warning', danger: 'danger', info: 'info' };
const ToastContext = createContext<((toast: ToastInput) => void) | null>(null);

/** Hosts the notification region (bottom right; full width at the top on phones). */
export function ToastProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<ToastItem[]>([]);
  const nextId = useRef(1);
  const dismiss = useCallback((id: number) => setItems((current) => current.filter((item) => item.id !== id)), []);
  const show = useCallback((toast: ToastInput) => {
    const id = nextId.current++;
    setItems((current) => [...current.slice(-2), { ...toast, id }]);
    window.setTimeout(() => dismiss(id), toast.duration ?? (toast.action ? 10_000 : 6_000));
  }, [dismiss]);
  const value = useMemo(() => show, [show]);
  return (
    <ToastContext.Provider value={value}>
      {children}
      <div className={`sx ${styles.region}`} aria-live="polite">
        {items.map((item) => (
          <div key={item.id} className={`sx-toast sx-toast--${item.tone}`} role={item.tone === 'danger' ? 'alert' : 'status'}>
            <Icon name={ICON[item.tone]} />
            <div className="sx-toast-body">
              <strong>{item.title}</strong>
              {item.description ? <p>{item.description}</p> : null}
              {item.action ? (
                <button type="button" className="sx-toast-action" onClick={() => { item.action?.onAction(); dismiss(item.id); }}>
                  {item.action.label}
                </button>
              ) : null}
            </div>
            <button type="button" className="sx-close" aria-label="Cerrar aviso" onClick={() => dismiss(item.id)}><Icon name="close" /></button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export function useToast() {
  const toast = useContext(ToastContext);
  if (!toast) throw new Error('ToastProvider is required');
  return toast;
}
