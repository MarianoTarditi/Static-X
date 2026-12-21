import { useCallback, useEffect, useLayoutEffect, useRef, useState, type FormEvent, type KeyboardEvent, type PointerEvent } from 'react';
import { createPortal } from 'react-dom';
import { useSession } from '@/app/SessionProvider';
import { Button, Icon } from '@/components/ui';
import { useCurrentGymName } from '@/features/memberships/api';
import { useReceptionWindow, type WindowPosition } from './ReceptionWindowProvider';
import styles from './ReceptionWindow.module.css';

/** Reception DNI verdict: a machine reason code, a server Spanish message never shown verbatim, and the first name only on admission. */
interface DniVerdict { admitted: boolean; reason: string; firstName: string | null }
type Result = DniVerdict | 'unavailable';

/** Spanish desk copy per reason code; unknown codes fall back to a neutral message. */
const REASON_COPY: Record<string, string> = {
  PaidCoverage: 'Ingreso registrado',
  CoverageExpiringSoon: 'Cuota por vencer',
  DniNotFound: 'DNI no encontrado',
  InvalidDni: 'DNI inválido',
  InactiveStudent: 'Ficha inactiva',
  NoPayment: 'Sin pagos registrados',
  CoverageExpired: 'Cuota vencida',
  CoverageNotStarted: 'La cuota todavía no empezó',
};

/** Accepts only the documented verdict shape; anything else is treated as unavailable. */
function parseVerdict(value: unknown): DniVerdict | null {
  if (!value || typeof value !== 'object') return null;
  const v = value as Record<string, unknown>;
  if (typeof v.admitted !== 'boolean' || typeof v.reason !== 'string') return null;
  const firstName = v.admitted && typeof v.firstName === 'string' && v.firstName.trim() ? v.firstName.trim() : null;
  return { admitted: v.admitted, reason: v.reason, firstName };
}
const MARGIN = 8;
const KEY_STEP = 24;

/** Keeps the window inside the viewport. */
function clamp(position: WindowPosition, width: number, height: number): WindowPosition {
  const maxX = Math.max(MARGIN, window.innerWidth - width - MARGIN);
  const maxY = Math.max(MARGIN, window.innerHeight - height - MARGIN);
  return { x: Math.min(Math.max(MARGIN, position.x), maxX), y: Math.min(Math.max(MARGIN, position.y), maxY) };
}

/** DNI check-in form: the reception-mode surface inside the floating window. */
function DniForm() {
  const { session } = useSession();
  const input = useRef<HTMLInputElement>(null);
  const submitting = useRef(false);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<Result | null>(null);
  const verdict = result && result !== 'unavailable' ? result : null;

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const field = input.current;
    const dni = field?.value.trim();
    if (submitting.current || !field || !dni) return;
    submitting.current = true;
    field.value = '';
    setBusy(true);
    setResult(null);
    try {
      const response = await session.privatePost('/reception/dni/attempts', { dni });
      setResult(parseVerdict(response) ?? 'unavailable');
    } catch {
      setResult('unavailable');
    } finally {
      submitting.current = false;
      setBusy(false);
      field.focus();
    }
  }

  return (
    <div className={styles.body}>
      <h2>Ingreso al gimnasio</h2>
      <p className={styles.hint}>Ingresá tu DNI y presioná Enter.</p>
      <form className={styles.form} onSubmit={(event) => void submit(event)} aria-busy={busy}>
        <label htmlFor="reception-dni">DNI</label>
        <input ref={input} id="reception-dni" className="sx-input" type="password" inputMode="numeric" autoFocus
          autoComplete="off" spellCheck={false} required maxLength={24} readOnly={busy} onInput={() => setResult(null)} />
        <Button type="submit" variant="primary" loading={busy}>Registrar ingreso</Button>
      </form>
      <p role="status" className={`${styles.result} ${verdict ? (verdict.admitted ? styles.admitted : styles.denied) : ''}`}>
        {busy ? 'Verificando ingreso…' : verdict ? REASON_COPY[verdict.reason] ?? (verdict.admitted ? 'Ingreso registrado' : 'Consultá en recepción')
          : result ? 'Consultá en recepción' : ''}
      </p>
      {!busy && verdict?.admitted && verdict.firstName ? <p className={styles.welcome}>Bienvenido/a, {verdict.firstName}</p> : null}
      {!busy && verdict && !verdict.admitted ? <p className={styles.hint}>Consultá en recepción.</p> : null}
      {result === 'unavailable' ? <p className={styles.hint}>No pudimos confirmar el ingreso.</p> : null}
    </div>
  );
}

/**
 * Non-modal floating reception-mode window: draggable by its header (pointer or arrow keys),
 * minimizable and closable, rendered above the page without blocking it.
 */
export function ReceptionWindow() {
  const { minimized, position, toggleMinimized, closeWindow, moveTo } = useReceptionWindow();
  const gymName = useCurrentGymName();
  const panel = useRef<HTMLElement>(null);
  const drag = useRef<{ dx: number; dy: number; id: number } | null>(null);
  const [live, setLive] = useState<WindowPosition | null>(null);

  const size = useCallback(() => {
    const rect = panel.current?.getBoundingClientRect();
    return { width: rect?.width ?? 360, height: rect?.height ?? 320 };
  }, []);

  // Default to the bottom-right corner, and re-clamp stored positions to the current viewport.
  useLayoutEffect(() => {
    const { width, height } = size();
    const start = position ?? { x: window.innerWidth - width - 24, y: window.innerHeight - height - 24 };
    const next = clamp(start, width, height);
    if (!position || next.x !== position.x || next.y !== position.y) moveTo(next);
  }, [position, minimized, moveTo, size]);

  useEffect(() => {
    const onResize = () => { if (position) { const { width, height } = size(); moveTo(clamp(position, width, height)); } };
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
  }, [position, moveTo, size]);

  const onPointerDown = (event: PointerEvent<HTMLElement>) => {
    if (event.button !== 0 || (event.target as HTMLElement).closest('button')) return;
    const rect = panel.current?.getBoundingClientRect();
    if (!rect) return;
    drag.current = { dx: event.clientX - rect.left, dy: event.clientY - rect.top, id: event.pointerId };
    event.currentTarget.setPointerCapture?.(event.pointerId);
    event.preventDefault();
  };
  const onPointerMove = (event: PointerEvent<HTMLElement>) => {
    if (!drag.current || drag.current.id !== event.pointerId) return;
    const { width, height } = size();
    setLive(clamp({ x: event.clientX - drag.current.dx, y: event.clientY - drag.current.dy }, width, height));
  };
  const onPointerUp = (event: PointerEvent<HTMLElement>) => {
    if (!drag.current || drag.current.id !== event.pointerId) return;
    drag.current = null;
    event.currentTarget.releasePointerCapture?.(event.pointerId);
    if (live) moveTo(live);
    setLive(null);
  };
  const onHandleKey = (event: KeyboardEvent<HTMLElement>) => {
    const deltas: Record<string, [number, number]> = { ArrowLeft: [-KEY_STEP, 0], ArrowRight: [KEY_STEP, 0], ArrowUp: [0, -KEY_STEP], ArrowDown: [0, KEY_STEP] };
    const delta = deltas[event.key];
    if (!delta || !position) return;
    event.preventDefault();
    const { width, height } = size();
    moveTo(clamp({ x: position.x + delta[0], y: position.y + delta[1] }, width, height));
  };

  const at = live ?? position;
  return createPortal(
    <section ref={panel} className={`sx ${styles.window} ${minimized ? styles.min : ''}`} role="dialog" aria-modal="false"
      aria-labelledby="reception-window-title" style={at ? { left: at.x, top: at.y } : { visibility: 'hidden' }}>
      <header className={`${styles.head} ${live ? styles.dragging : ''}`} onPointerDown={onPointerDown} onPointerMove={onPointerMove}
        onPointerUp={onPointerUp} onPointerCancel={onPointerUp}>
        <span className={styles.handle} tabIndex={0} role="button" aria-label="Mover la ventana con las flechas del teclado" onKeyDown={onHandleKey}>
          <Icon name="grip" />
        </span>
        <span id="reception-window-title" className={styles.title}>Modo recepción{gymName ? <small> · {gymName}</small> : null}</span>
        <button type="button" className={styles.icon} onClick={toggleMinimized}
          aria-label={minimized ? 'Restaurar el modo recepción' : 'Minimizar el modo recepción'} aria-expanded={!minimized}>
          <Icon name={minimized ? 'chevronUp' : 'chevronDown'} />
        </button>
        <button type="button" className={styles.icon} onClick={closeWindow} aria-label="Cerrar el modo recepción">
          <Icon name="close" />
        </button>
      </header>
      {minimized ? null : <DniForm />}
    </section>,
    document.body,
  );
}
