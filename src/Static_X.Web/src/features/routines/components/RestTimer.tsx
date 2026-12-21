import { useEffect, useRef, useState } from 'react';
import { Icon } from '@/components/ui';
import styles from './RoutineView.module.css';

/** Formats seconds as m:ss. */
export const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

/** Per-exercise rest countdown with start/pause/reset; announces the end politely and vibrates briefly when supported. */
export function RestTimer({ seconds, position }: { seconds: number; position: number }) {
  const [remaining, setRemaining] = useState(seconds);
  const [running, setRunning] = useState(false);
  const [announcement, setAnnouncement] = useState('');
  const endsAt = useRef(0);

  useEffect(() => {
    if (!running) return;
    const timer = window.setInterval(() => {
      const left = Math.max(0, Math.ceil((endsAt.current - Date.now()) / 1000));
      setRemaining(left);
      if (left === 0) {
        setRunning(false);
        setAnnouncement(`Terminó el descanso del ejercicio ${position}.`);
        if (typeof navigator !== 'undefined' && typeof navigator.vibrate === 'function') navigator.vibrate(200);
      }
    }, 250);
    return () => window.clearInterval(timer);
  }, [running, position]);

  const start = () => {
    const from = remaining > 0 ? remaining : seconds;
    endsAt.current = Date.now() + from * 1000;
    setRemaining(from);
    setAnnouncement('');
    setRunning(true);
  };
  const reset = () => { setRunning(false); setRemaining(seconds); setAnnouncement(''); };
  const started = running || remaining !== seconds;

  return (
    <div className={styles.timer}>
      <span className={styles.clock} aria-label={`Descanso restante: ${clock(remaining)}`} role="timer">{clock(remaining)}</span>
      {running ? (
        <button type="button" className="sx-btn sx-btn--ghost sx-btn--sm" onClick={() => setRunning(false)} aria-label={`Pausar descanso del ejercicio ${position}`}>
          Pausar
        </button>
      ) : (
        <button type="button" className="sx-btn sx-btn--secondary sx-btn--sm" onClick={start}
          aria-label={`${started && remaining > 0 ? 'Reanudar' : 'Iniciar'} descanso del ejercicio ${position}`}>
          <Icon name="clock" />{started && remaining > 0 ? 'Reanudar' : 'Descanso'}
        </button>
      )}
      {started ? (
        <button type="button" className="sx-btn sx-btn--ghost sx-btn--sm" onClick={reset} aria-label={`Reiniciar descanso del ejercicio ${position}`}>
          <Icon name="refresh" />
        </button>
      ) : null}
      <span className="visually-hidden" aria-live="polite">{announcement}</span>
    </div>
  );
}
